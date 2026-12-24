// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

// Borderless Computing: new file. Windows silently drops input that a normal program sends to a window of a program with
// more rights (Task Manager, installers, driver prompts, UAC prompts without the dimmed desktop). Upstream's service mode
// got around that by running all of MWB as SYSTEM. Here only that input goes to the Secure Desktop helper; this finds out
// when it's needed.
namespace MouseWithoutBorders.Class
{
    internal static class ElevatedWindow
    {
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const uint TokenQuery = 0x0008;
        private const int TokenIntegrityLevel = 25;
        private const int ErrorAccessDenied = 5;
        private const long RememberMs = 2000;

        private static readonly ConcurrentDictionary<uint, (bool Higher, long At)> Known = new();
        private static readonly int OwnLevel = LevelOf(GetCurrentProcess(), out _) ?? 0x2000;

        /// <summary>
        /// True if the window in front, or (for the mouse) the one under the pointer, belongs to a program with more
        /// rights than this one.
        /// </summary>
        internal static bool IsInTheWay(bool mouse)
        {
            if (HasMoreRights(GetForegroundWindow()))
            {
                return true;
            }

            return mouse && GetCursorPos(out POINT p) && HasMoreRights(WindowFromPoint(p));
        }

        private static bool HasMoreRights(IntPtr window)
        {
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint pid) == 0 || pid == 0)
            {
                return false;
            }

            long now = Environment.TickCount64;
            if (Known.TryGetValue(pid, out (bool Higher, long At) known) && now - known.At < RememberMs)
            {
                return known.Higher;
            }

            if (Known.Count > 200)
            {
                Known.Clear();
            }

            bool higher = Check(pid);
            Known[pid] = (higher, now);
            return higher;
        }

        internal static bool Check(uint pid)
        {
            IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero)
            {
                // Not allowed to look at it at all: it has more rights. Any other error: it's gone.
                return Marshal.GetLastWin32Error() == ErrorAccessDenied;
            }

            try
            {
                int? level = LevelOf(process, out int error);
                return level.HasValue ? level.Value > OwnLevel : error == ErrorAccessDenied;
            }
            finally
            {
                _ = CloseHandle(process);
            }
        }

        /// <summary>A process's integrity level: 0x2000 for normal programs, 0x3000 for administrator, 0x4000 for SYSTEM.</summary>
        private static int? LevelOf(IntPtr process, out int error)
        {
            error = 0;
            if (!OpenProcessToken(process, TokenQuery, out IntPtr token))
            {
                error = Marshal.GetLastWin32Error();
                return null;
            }

            IntPtr buffer = IntPtr.Zero;
            try
            {
                _ = GetTokenInformation(token, TokenIntegrityLevel, IntPtr.Zero, 0, out int size);
                if (size <= 0)
                {
                    error = Marshal.GetLastWin32Error();
                    return null;
                }

                buffer = Marshal.AllocHGlobal(size);
                if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, size, out _))
                {
                    error = Marshal.GetLastWin32Error();
                    return null;
                }

                IntPtr sid = Marshal.ReadIntPtr(buffer);
                int count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                return Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                _ = CloseHandle(token);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr buffer, int length, out int needed);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);
    }
}
