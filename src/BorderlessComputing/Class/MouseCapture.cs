// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Borderless Computing: game-friendly mouse handling (issues #7 and #8).
    /// While the foreground app "holds" the mouse (a game confining the cursor or hiding it for mouse-look), screen
    /// edges don't switch PCs, just like a normal mouse. Leave the game the usual way (Alt+Tab, Win key) and switching
    /// works again. Holding the edge-switch key (Ctrl/Shift mode) still forces a switch.
    /// When you control another PC whose game holds the mouse, that PC says so, and this PC sends raw relative
    /// movement (what games read) instead of screen positions, until the game lets go.
    /// Gaming mode runs every check here 3x as often, so these changes take effect 3x faster.
    /// </summary>
    internal static class MouseCapture
    {
        private const int CursorShowing = 0x1;
        private const int CursorSuppressed = 0x2;
        private const int SmMousePresent = 19;
        // Normal rates. Gaming mode checks 3x as often (see the properties below).
        private const long CheckEveryMs = 120;
        private const long ReportEveryMs = 1000;
        private const long HiddenForMs = 300;

        private static readonly ConcurrentDictionary<ID, bool> RemoteHeld = new();
        private static long lastCheck;
        private static bool lastResult;
        private static bool lastLogged;
        private static long lastReport;
        private static bool lastReported;
        private static long hiddenSince;

        private static int Speed => Setting.Values.GamingMode ? 3 : 1;

        private static long CheckInterval => CheckEveryMs / Speed;

        private static long ReportInterval => ReportEveryMs / Speed;

        /// <summary>
        /// A hidden cursor only counts after it has stayed hidden this long. Windows also hides the pointer briefly
        /// while you type, which must not block switching. Games keep it hidden the whole time.
        /// </summary>
        private static long HiddenInterval => HiddenForMs / Speed;

        /// <summary>True when this PC's foreground app currently holds the mouse. Cheap: cached briefly.</summary>
        internal static bool IsHeldLocally()
        {
            if (!Setting.Values.RespectMouseCapture)
            {
                return false;
            }

            long now = Common.GetTick();
            if (now - lastCheck < CheckInterval)
            {
                return lastResult;
            }

            lastCheck = now;
            lastResult = Detect();
            if (lastResult != lastLogged)
            {
                lastLogged = lastResult;
                Logger.Log(lastResult ? "Foreground app holds the mouse: edge switching paused." : "Foreground app released the mouse: edge switching back on.");
            }

            return lastResult;
        }

        /// <summary>Edge switching out of this PC is blocked (unless the user holds the edge-switch key).</summary>
        internal static bool BlocksEdgeSwitch() => !InputHook.EasyMouseKeyDown && IsHeldLocally();

        /// <summary>Controller side: whether the controlled PC told us its game holds the mouse.</summary>
        internal static bool IsHeldRemotely(ID machine) => RemoteHeld.TryGetValue(machine, out bool held) && held;

        /// <summary>Controller side: a controlled PC reported its capture state.</summary>
        internal static void OnRemoteState(ID machine, bool held)
        {
            bool previous = IsHeldRemotely(machine);
            RemoteHeld[machine] = held;
            if (previous != held)
            {
                Logger.Log($"Controlled PC {(uint)machine}: {(held ? "a game holds the mouse, sending relative movement" : "mouse released, back to normal")}.");
            }
        }

        /// <summary>Controlled side: tell the controlling PC when our capture state changes (and refresh it now and then).</summary>
        internal static void ReportTo(ID controller)
        {
            if (controller is ID.NONE or ID.ALL || controller == Common.MachineID)
            {
                return;
            }

            bool held = IsHeldLocally();
            long now = Common.GetTick();
            if (held == lastReported && now - lastReport < ReportInterval)
            {
                return;
            }

            lastReported = held;
            lastReport = now;
            var package = new DATA
            {
                Type = PackageType.CaptureState,
                Des = controller,
                MachineName = Common.MachineName,
            };
            package.Md.X = held ? 1 : 0;
            Common.SkSend(package, null);
        }

        private static bool Detect()
        {
            try
            {
                IntPtr foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || foreground == GetShellWindow() || foreground == GetDesktopWindow())
                {
                    return false;
                }

                _ = GetWindowThreadProcessId(foreground, out uint pid);
                if (pid == (uint)Environment.ProcessId)
                {
                    return false;
                }

                // 1. The cursor is confined to part of the screen (games and some apps clip it to their window).
                if (GetClipCursor(out RECT clip))
                {
                    var screen = System.Windows.Forms.SystemInformation.VirtualScreen;
                    if (clip.Left > screen.Left + 1 || clip.Top > screen.Top + 1 || clip.Right < screen.Right - 1 || clip.Bottom < screen.Bottom - 1)
                    {
                        return true;
                    }
                }

                // 2. The cursor is hidden by the foreground app (mouse-look in games). "Suppressed" (touch/pen) doesn't count.
                //    Only when a mouse is present: PCs with no mouse always have a hidden cursor (MWB draws a fake
                //    one there), and treating that as "held" would trap the user on that PC.
                var info = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() };
                bool hidden = GetSystemMetrics(SmMousePresent) != 0 && GetCursorInfo(ref info) && (info.Flags & (CursorShowing | CursorSuppressed)) == 0;
                long now = Common.GetTick();
                if (!hidden)
                {
                    hiddenSince = 0;
                }
                else if (hiddenSince == 0)
                {
                    hiddenSince = now;
                }
                else if (now - hiddenSince >= HiddenInterval)
                {
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.WriteLine(e);
            }

            return false;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CURSORINFO
        {
            public int Size;
            public int Flags;
            public IntPtr Cursor;
            public POINT Position;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetClipCursor(out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorInfo(ref CURSORINFO info);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);
    }
}
