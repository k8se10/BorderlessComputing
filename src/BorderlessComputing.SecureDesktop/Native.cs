// Copyright (c) Microsoft Corporation and Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace BorderlessComputing.SecureDesktop
{
    internal static class Native
    {
        private const uint MaximumAllowed = 0x02000000;
        private const uint TokenAllAccessNeeded = 0x0020 | 0x0008 | 0x0002 | 0x0001 | 0x0100 | 0x00020000 | 0x00020000 | 0x0080;
        private const uint CreateUnicodeEnvironment = 0x00000400;
        private const uint CreateNoWindow = 0x08000000;
        private const uint GenericAll = 0x10000000;
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const uint TokenQuery = 0x0008;
        private const int UoiName = 2;

        /// <summary>
        /// Starts a process as SYSTEM on a desktop of a session, using a copy of that session's winlogon token.
        /// Adapted from Mouse Without Borders' service (NativeMethods.CreateProcessAsSystemAccountOnSpecificDesktop, MIT).
        /// </summary>
        internal static bool StartAsSystemOnDesktop(string commandLine, string desktop, int sessionId, out int processId)
        {
            processId = 0;
            Process winlogon = Process.GetProcessesByName("winlogon").FirstOrDefault(p => p.SessionId == sessionId);
            if (winlogon == null)
            {
                Log.Write($"No winlogon in session {sessionId}.");
                return false;
            }

            IntPtr hProcess = IntPtr.Zero, hToken = IntPtr.Zero, hDup = IntPtr.Zero, env = IntPtr.Zero;
            try
            {
                hProcess = OpenProcess(MaximumAllowed, false, (uint)winlogon.Id);
                if (hProcess == IntPtr.Zero || !OpenProcessToken(hProcess, TokenAllAccessNeeded, out hToken))
                {
                    Log.Write($"OpenProcessToken failed: {Marshal.GetLastWin32Error()}.");
                    return false;
                }

                var sa = new SECURITY_ATTRIBUTES { Length = Marshal.SizeOf<SECURITY_ATTRIBUTES>() };
                if (!DuplicateTokenEx(hToken, MaximumAllowed, ref sa, 1 /* SecurityIdentification */, 1 /* TokenPrimary */, out hDup))
                {
                    Log.Write($"DuplicateTokenEx failed: {Marshal.GetLastWin32Error()}.");
                    return false;
                }

                uint flags = CreateNoWindow;
                if (CreateEnvironmentBlock(out env, hDup, false))
                {
                    flags |= CreateUnicodeEnvironment;
                }

                var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = "winsta0\\" + desktop };
                if (!CreateProcessAsUser(hDup, null, commandLine, ref sa, ref sa, false, flags, env, AppContext.BaseDirectory, ref si, out PROCESS_INFORMATION pi))
                {
                    Log.Write($"CreateProcessAsUser failed: {Marshal.GetLastWin32Error()}.");
                    return false;
                }

                processId = (int)pi.dwProcessId;
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
                return true;
            }
            finally
            {
                if (env != IntPtr.Zero)
                {
                    DestroyEnvironmentBlock(env);
                }

                foreach (IntPtr h in new[] { hDup, hToken, hProcess })
                {
                    if (h != IntPtr.Zero)
                    {
                        CloseHandle(h);
                    }
                }
            }
        }

        /// <summary>The SID of the user signed in to a session, or null.</summary>
        internal static string SessionUserSid(int sessionId)
        {
            if (!WTSQueryUserToken((uint)sessionId, out IntPtr token))
            {
                return null;
            }

            try
            {
                using var identity = new WindowsIdentity(token);
                return identity.User?.Value;
            }
            finally
            {
                CloseHandle(token);
            }
        }

        /// <summary>True only when Windows says the session has no user: the sign-in screen, not a locked session.</summary>
        internal static bool NobodySignedIn(int sessionId)
        {
            const int ErrorNoToken = 1008;
            if (WTSQueryUserToken((uint)sessionId, out IntPtr token))
            {
                CloseHandle(token);
                return false;
            }

            return Marshal.GetLastWin32Error() == ErrorNoToken;
        }

        internal static ushort ScanCode(ushort vk) => (ushort)MapVirtualKey(vk, 0 /* MAPVK_VK_TO_VSC */);

        internal static (int X, int Y) Cursor => GetCursorPos(out POINT p) ? (p.X, p.Y) : (0, 0);

        /// <summary>Work in real pixels, like the app, so the monitors match its layout.</summary>
        internal static void UsePhysicalPixels()
        {
            if (!SetProcessDpiAwarenessContext(-4 /* PER_MONITOR_AWARE_V2 */))
            {
                Log.Write($"SetProcessDpiAwarenessContext failed: {Marshal.GetLastWin32Error()}.");
            }
        }

        internal static List<MonitorBounds> Monitors()
        {
            var result = new List<MonitorBounds>();
            EnumDisplayMonitors(
                IntPtr.Zero,
                IntPtr.Zero,
                (IntPtr monitor, IntPtr dc, ref RECT area, IntPtr data) =>
                {
                    var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (GetMonitorInfo(monitor, ref info))
                    {
                        result.Add(new MonitorBounds(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom, (info.dwFlags & 1) != 0));
                    }

                    return true;
                },
                IntPtr.Zero);
            return result;
        }

        internal static int ActiveConsoleSession => (int)WTSGetActiveConsoleSessionId();

        internal static int SessionOfPipeClient(SafeHandle pipe)
        {
            if (!GetNamedPipeClientProcessId(pipe, out uint pid) || !ProcessIdToSessionId(pid, out uint session))
            {
                return -1;
            }

            return (int)session;
        }

        /// <summary>The process at the other end of a pipe this process created, or 0.</summary>
        internal static int PidOfPipeClient(SafeHandle pipe) => GetNamedPipeClientProcessId(pipe, out uint pid) ? (int)pid : 0;

        /// <summary>A process's program file and the user it runs as. False if it's gone or can't be read.</summary>
        internal static bool TryDescribeProcess(int pid, out string path, out string userSid)
        {
            path = userSid = null;
            IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
            if (process == IntPtr.Zero)
            {
                return false;
            }

            IntPtr token = IntPtr.Zero;
            try
            {
                var buffer = new StringBuilder(1024);
                int length = buffer.Capacity;
                if (!QueryFullProcessImageName(process, 0, buffer, ref length) || !OpenProcessToken(process, TokenQuery, out token))
                {
                    return false;
                }

                path = buffer.ToString();
                using var identity = new WindowsIdentity(token);
                userSid = identity.User?.Value;
                return userSid != null;
            }
            finally
            {
                if (token != IntPtr.Zero)
                {
                    CloseHandle(token);
                }

                CloseHandle(process);
            }
        }

        private static IntPtr attachedDesktop;
        private static string attachedName;

        /// <summary>
        /// Moves this thread to the desktop that has input now (normal, UAC and lock screen, screen saver), since Windows only
        /// takes injected input from there. Returns its name, or "" when there is none. The thread must own no windows.
        /// </summary>
        internal static string FollowInputDesktop()
        {
            IntPtr desk = OpenInputDesktop(0, false, GenericAll);
            if (desk == IntPtr.Zero)
            {
                return string.Empty;
            }

            string name = DesktopName(desk);
            if (attachedDesktop != IntPtr.Zero && name.Equals(attachedName, StringComparison.OrdinalIgnoreCase))
            {
                CloseDesktop(desk);
                return name;
            }

            if (!SetThreadDesktop(desk))
            {
                Log.Write($"SetThreadDesktop({name}) failed: {Marshal.GetLastWin32Error()}.");
                CloseDesktop(desk);
                return string.Empty;
            }

            if (attachedDesktop != IntPtr.Zero)
            {
                CloseDesktop(attachedDesktop);
            }

            attachedDesktop = desk;
            attachedName = name;
            return name;
        }

        private static string DesktopName(IntPtr desk)
        {
            var buffer = new byte[256];
            return GetUserObjectInformation(desk, UoiName, buffer, buffer.Length, out uint needed)
                ? Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(needed, (uint)buffer.Length)).TrimEnd('\0')
                : string.Empty;
        }

        internal static bool SendKey(ushort vk, ushort scan, uint flags)
        {
            var input = new INPUT { type = 1 };
            input.u.ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags };
            return SendInput(1, [input], Marshal.SizeOf<INPUT>()) == 1;
        }

        internal static bool SendMouse(int dx, int dy, int data, uint flags)
        {
            var input = new INPUT { type = 0 };
            input.u.mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags };
            return SendInput(1, [input], Marshal.SizeOf<INPUT>()) == 1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_ATTRIBUTES
        {
            public int Length;
            public IntPtr lpSecurityDescriptor;
            public bool bInheritHandle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess, hThread;
            public uint dwProcessId, dwThreadId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx, dy, mouseData;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor, rcWork;
            public uint dwFlags;
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref RECT area, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(nint context);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(IntPtr token, uint access, ref SECURITY_ATTRIBUTES sa, int impersonation, int tokenType, out IntPtr newToken);

        [DllImport("userenv.dll", SetLastError = true)]
        private static extern bool CreateEnvironmentBlock(out IntPtr env, IntPtr token, bool inherit);

        [DllImport("userenv.dll", SetLastError = true)]
        private static extern bool DestroyEnvironmentBlock(IntPtr env);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessAsUser(IntPtr token, string app, string cmd, ref SECURITY_ATTRIBUTES pa, ref SECURITY_ATTRIBUTES ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern uint WTSGetActiveConsoleSessionId();

        [DllImport("wtsapi32.dll", SetLastError = true)]
        private static extern bool WTSQueryUserToken(uint session, out IntPtr token);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(SafeHandle pipe, out uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ProcessIdToSessionId(uint pid, out uint session);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseDesktop(IntPtr desktop);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetThreadDesktop(IntPtr desktop);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int length);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetUserObjectInformation(IntPtr obj, int index, byte[] info, int length, out uint needed);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, INPUT[] inputs, int size);

        /// <summary>Raises Ctrl+Alt+Del. Works from a LocalSystem service when the SoftwareSASGeneration policy allows services.</summary>
        [DllImport("sas.dll")]
        internal static extern void SendSAS(bool asUser);
    }
}
