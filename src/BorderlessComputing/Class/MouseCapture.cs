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
        private const int HasPosition = 1; // CaptureState's Md.dwFlags: Md.Y and Md.WheelDelta are the pointer's x and y.
        // Normal rates. Gaming mode checks 3x as often (see the properties below).
        private const long CheckEveryMs = 120;
        private const long ReportEveryMs = 1000;
        private const long HiddenForMs = 300;

        private static readonly ConcurrentDictionary<ID, bool> RemoteHeld = new();
        private static long lastCheck;
        private static bool lastResult;
        private static readonly HoldState Hold = new();
        private static readonly RecentreDetector Recentre = new();
        private static readonly object RecentreGate = new();
        private static IntPtr recentreWindow;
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
            bool sample = Detect(out IntPtr foreground);
            lastResult = Hold.Update(now, foreground, sample);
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

        /// <summary>This PC has a mouse of its own, so Windows shows its pointer unless an app hides it.</summary>
        internal static bool MousePresent => GetSystemMetrics(SmMousePresent) != 0;

        /// <summary>Controlled side, before moving the pointer: where it is now shows whether a game put it back.</summary>
        internal static void BeforeRemoteMove()
        {
            if (!Setting.Values.RespectMouseCapture || !GetCursorPos(out POINT p))
            {
                return;
            }

            IntPtr foreground = GetForegroundWindow();
            lock (RecentreGate)
            {
                if (foreground != recentreWindow)
                {
                    recentreWindow = foreground;
                    Recentre.Reset();
                }

                Recentre.Sample(p.X, p.Y, Common.GetTick());
            }
        }

        /// <summary>Controlled side, after moving the pointer by an amount.</summary>
        internal static void AfterRemoteMoveBy(int dx, int dy)
        {
            lock (RecentreGate)
            {
                Recentre.SentRelative(dx, dy);
            }
        }

        /// <summary>Controlled side, after moving the pointer to a position (0-65535 across this PC's desktop).</summary>
        internal static void AfterRemoteMoveTo(int x, int y)
        {
            MyRectangle desktop = MachineStuff.DesktopBounds;
            var at = new System.Drawing.Point(
                desktop.Left + (int)((long)x * (desktop.Right - desktop.Left) / 65535),
                desktop.Top + (int)((long)y * (desktop.Bottom - desktop.Top) / 65535));

            // Between screens of different sizes Windows stops the pointer at an edge: not a game's doing.
            foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
            {
                if (screen.Bounds.Contains(at))
                {
                    lock (RecentreGate)
                    {
                        Recentre.Sent(at.X, at.Y);
                    }

                    return;
                }
            }
        }

        /// <summary>Controller side: a controlled PC reported its capture state, and (newer versions) where its pointer is.</summary>
        internal static void OnRemoteState(ID machine, DATA package)
        {
            bool held = package.Md.X == 1;
            bool previous = IsHeldRemotely(machine);
            RemoteHeld[machine] = held;
            if (previous && !held && package.Md.dwFlags == HasPosition)
            {
                // The game moved the pointer while we sent movement only. Carry on from where it really is, instead of
                // jumping back to where we last had it.
                ScreenLayout.SyncPosition(machine, package.Md.Y, package.Md.WheelDelta);
            }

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
            if (GetCursorPos(out POINT p))
            {
                package.Md.Y = p.X;
                package.Md.WheelDelta = p.Y;
                package.Md.dwFlags = HasPosition;
            }

            Common.SkSend(package, null);
        }

        private static bool Detect(out IntPtr foreground)
        {
            foreground = IntPtr.Zero;
            try
            {
                foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || foreground == GetShellWindow() || foreground == GetDesktopWindow())
                {
                    return false;
                }

                _ = GetWindowThreadProcessId(foreground, out uint pid);
                if (pid == (uint)Environment.ProcessId)
                {
                    return false;
                }

                // 0. The app keeps putting the pointer back to one spot as we move it (games' mouse-look). The only sign
                //    on a PC with no mouse of its own, where the pointer is always hidden (see 2).
                lock (RecentreGate)
                {
                    if (Recentre.Held && recentreWindow == foreground)
                    {
                        return true;
                    }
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
                bool hidden = MousePresent && GetCursorInfo(ref info) && (info.Flags & (CursorShowing | CursorSuppressed)) == 0;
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
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT point);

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
