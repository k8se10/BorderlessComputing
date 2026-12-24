// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

using MouseWithoutBorders.Core;

// Borderless Computing: new file. Layout by monitors, like Windows' Display settings but across PCs (issue #18).
//
// Every PC reports its monitors (PackageType.MonitorInfo). The layout is each PC's offset on one shared canvas
// (PackageType.LayoutOffset): a point (x, y) on PC P's own desktop sits at (x + offsetX, y + offsetY) on the canvas.
// One cursor position is tracked on that canvas. Mouse movement moves it, clamped to the monitors of every PC exactly
// as Windows clamps the cursor to its monitors, and whichever PC owns the monitor under it is the active PC. So screens
// can sit above, below, beside or half along each other, and only touching edges connect (plus the outermost ones, with
// "Wrap around" on: see ScreenWrap).
//
// Both are normal 32-byte packages on purpose: an older version reads an unknown type as 32 bytes, so a 64-byte
// package would leave half of itself in the stream and break the connection. Older versions just log and skip these.
// MonitorInfo: Md.X = left | top << 16, Md.Y = right | bottom << 16 (16-bit signed each),
// Md.WheelDelta = index | count << 8 | primary << 16.
// LayoutOffset: Md.X = machine ID of the PC placed, Md.Y/Md.WheelDelta = its offset, Md.dwFlags = layout revision.
// Without a saved layout, PCs sit side by side in the grid's order (what MWB did), so nothing changes until you
// arrange them. PCs on older versions never report monitors, and the grid's edge switching is used for them.
namespace MouseWithoutBorders.Class
{
    internal static class ScreenLayout
    {
        private const long BroadcastEveryMs = 5000;

        private static readonly ConcurrentDictionary<string, Monitor[]> Screens = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<uint, Monitor[]> Partial = new();
        private static readonly object Gate = new();

        private static volatile Layout current = Layout.Load();
        private static long lastBroadcast;
        private static string lastOwnSignature = string.Empty;

        // The cursor on the shared canvas while another PC is active.
        private static long gx;
        private static long gy;
        private static bool gValid;
        private static int lastLocalX;
        private static int lastLocalY;
        private static int headingX;
        private static int headingY;
        private static int pendingX;
        private static int pendingY;
        private static bool hasPending;

        // The controlled PC's own word on where its pointer is, used by the next movement (which runs in the mouse hook).
        private static PointerSync pendingSync;

        // After wrapping onto this PC its pointer takes a moment to arrive; until then its movement says nothing.
        private const long ArrivalMs = 150;
        private static long arrivingUntil;

        private sealed record PointerSync(string Name, int X, int Y);

        internal readonly record struct Monitor(int Left, int Top, int Right, int Bottom, int Dpi, bool Primary)
        {
            public int Width => Right - Left;

            public int Height => Bottom - Top;

            public bool Contains(long x, long y) => x >= Left && x < Right && y >= Top && y < Bottom;
        }

        /// <summary>For the layout editor: every known PC with its monitors and canvas offset.</summary>
        internal static IReadOnlyList<(string Name, Monitor[] Monitors, Point Offset, bool Self)> Snapshot()
        {
            RefreshOwn(false);
            var result = new List<(string, Monitor[], Point, bool)>();
            foreach (string name in Participants())
            {
                if (Screens.TryGetValue(name, out Monitor[] monitors) && TryOffset(name, out Point offset))
                {
                    result.Add((name, monitors, offset, string.Equals(name, Common.MachineName, StringComparison.OrdinalIgnoreCase)));
                }
            }

            return result;
        }

        /// <summary>The editor moved PCs: save a new layout revision and send it to every PC.</summary>
        internal static void SetOffsets(IReadOnlyDictionary<string, Point> offsets)
        {
            var layout = new Layout(NewRevision(), new Dictionary<string, Point>(offsets, StringComparer.OrdinalIgnoreCase));
            current = layout;
            layout.Save();
            Logger.Log($"Screen layout changed (revision {layout.Revision}, {layout.Offsets.Count} PCs).");
            BroadcastLayout();
        }

        /// <summary>The editor's Identify: show monitor numbers here and on every PC.</summary>
        internal static void Identify()
        {
            Common.DoSomethingInUIThread(IdentifyOverlay.ShowAll);
            Common.SkSend(new DATA { Type = PackageType.LayoutIdentify, Des = ID.ALL }, null);
        }

        /// <summary>Called about once a second from the UI timer: report our monitors and layout now and then.</summary>
        internal static void Tick()
        {
            long now = Common.GetTick();
            bool changed = RefreshOwn(true);
            if (changed || now - lastBroadcast > BroadcastEveryMs)
            {
                lastBroadcast = now;
                BroadcastMonitors();
                if (current.Revision > 0)
                {
                    BroadcastLayout();
                }
            }
        }

        internal static void OnMonitorInfo(DATA p)
        {
            int index = p.Md.WheelDelta & 0xFF, count = (p.Md.WheelDelta >> 8) & 0xFF;
            if (count is < 1 or > 16 || index >= count)
            {
                return;
            }

            var monitor = new Monitor((short)(p.Md.X & 0xFFFF), (short)(p.Md.X >> 16), (short)(p.Md.Y & 0xFFFF), (short)(p.Md.Y >> 16), 96, ((p.Md.WheelDelta >> 16) & 1) == 1);
            if (monitor.Width is <= 0 or > 100000 || monitor.Height is <= 0 or > 100000)
            {
                return;
            }

            Monitor[] parts = Partial.AddOrUpdate((uint)p.Src, _ => new Monitor[count], (_, old) => old.Length == count ? old : new Monitor[count]);
            parts[index] = monitor;
            if (parts.All(m => m.Width > 0))
            {
                string name = MachineStuff.NameFromID(p.Src);
                if (!string.IsNullOrEmpty(name))
                {
                    Screens[name] = parts.ToArray();
                }

                Partial.TryRemove((uint)p.Src, out _);
            }
        }

        internal static void OnLayoutOffset(DATA p)
        {
            string name = MachineStuff.NameFromID((ID)p.Md.X);
            int revision = p.Md.dwFlags, count = 1;
            if (string.IsNullOrEmpty(name) || revision <= 0)
            {
                return;
            }

            lock (Gate)
            {
                Layout layout = current;
                if (revision < layout.Revision)
                {
                    return;
                }

                var offsets = revision == layout.Revision ? new Dictionary<string, Point>(layout.Offsets, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
                offsets[name] = new Point(p.Md.Y, p.Md.WheelDelta);
                var updated = new Layout(revision, offsets);
                current = updated;
                if (offsets.Count >= count)
                {
                    updated.Save();
                }
            }
        }

        /// <summary>A controlled PC let go of the mouse and says where its pointer is, in its own desktop pixels.</summary>
        internal static void SyncPosition(ID machine, int x, int y)
        {
            string name = MachineStuff.NameFromID(machine);
            if (!string.IsNullOrEmpty(name))
            {
                System.Threading.Volatile.Write(ref pendingSync, new PointerSync(name, x, y));
            }
        }

        /// <summary>
        /// Mouse movement from the hook (controller side). Returns false when the layout can't be used (older PCs,
        /// relative mode, all-PCs mode): upstream's grid switching runs then. When true, switching is handled here and
        /// <see cref="TakePendingPosition"/> gives the position to send to the active PC.
        /// </summary>
        internal static bool TryMove(MOUSEDATA e, int dx, int dy)
        {
            hasPending = false;
            ID des = MachineStuff.desMachineID;
            if (des == ID.ALL || des == ID.NONE)
            {
                return false;
            }

            string self = Common.MachineName;
            string active = des == Common.MachineID ? self : MachineStuff.NameFromID(des);
            if (string.IsNullOrEmpty(active) || !Ready() || !Screens.TryGetValue(active, out Monitor[] activeScreens) || !TryOffset(active, out Point activeOffset))
            {
                return false;
            }

            if (des == Common.MachineID)
            {
                // Our own cursor is real. Switch when it's at an edge with another PC's monitor on the other side.
                long cx = e.X + (long)activeOffset.X, cy = e.Y + (long)activeOffset.Y;
                gx = cx;
                gy = cy;
                gValid = true;
                if (Common.GetTick() < arrivingUntil)
                {
                    lastLocalX = e.X;
                    lastLocalY = e.Y;
                    headingX = headingY = 0;
                    return true;
                }

                // Like Windows, only cross an edge the cursor is heading into (the hook clamps the position at the
                // edge, so remember the last direction of travel on each axis).
                if (e.X != lastLocalX)
                {
                    headingX = Math.Sign(e.X - lastLocalX);
                }

                if (e.Y != lastLocalY)
                {
                    headingY = Math.Sign(e.Y - lastLocalY);
                }

                lastLocalX = e.X;
                lastLocalY = e.Y;
                foreach ((int sx, int sy) in Directions(headingX, headingY))
                {
                    bool heading = (sx != 0 && sx == headingX) || (sy != 0 && sy == headingY);
                    if (!heading || activeScreens.Any(m => m.Contains(e.X + sx, e.Y + sy)))
                    {
                        continue;
                    }

                    if (Setting.Values.BlockMouseAtCorners && NearCorner(activeScreens, e.X, e.Y))
                    {
                        continue;
                    }

                    if (FindOwner(cx + sx, cy + sy, self, out string target))
                    {
                        _ = Switch(target, cx + sx, cy + sy);
                        return true;
                    }

                    if (TryWrap(self, cx, cy, sx, sy, out string across, out long wrapX, out long wrapY))
                    {
                        _ = Switch(across, wrapX, wrapY);
                        return true;
                    }
                }

                return true;
            }

            // Another PC is active: move the canvas cursor by the raw movement, clamped like Windows does.
            int mx = Decode(dx), my = Decode(dy);
            PointerSync sync = System.Threading.Interlocked.Exchange(ref pendingSync, null);
            if (sync != null && string.Equals(sync.Name, active, StringComparison.OrdinalIgnoreCase))
            {
                gx = sync.X + (long)activeOffset.X;
                gy = sync.Y + (long)activeOffset.Y;
                gValid = true;
            }

            long beforeX = gx, beforeY = gy;
            if (!gValid || !Owns(active, gx, gy))
            {
                Monitor primary = activeScreens.FirstOrDefault(m => m.Primary);
                primary = primary.Width > 0 ? primary : activeScreens[0];
                gx = activeOffset.X + primary.Left + (primary.Width / 2);
                gy = activeOffset.Y + primary.Top + (primary.Height / 2);
                gValid = true;
            }

            if (mx != 0 || my != 0)
            {
                if (OnAnyMonitor(gx + mx, gy + my))
                {
                    gx += mx;
                    gy += my;
                }
                else if (mx != 0 && OnAnyMonitor(gx + mx, gy))
                {
                    gx += mx;
                }
                else if (my != 0 && OnAnyMonitor(gx, gy + my))
                {
                    gy += my;
                }
            }

            // Stopped at an outer edge the pointer is mostly heading into: wrap around, if that's on.
            bool wrapped = false;
            if (gx == beforeX && mx != 0 && Math.Abs(mx) >= Math.Abs(my) && !OnAnyMonitor(gx + mx, gy))
            {
                wrapped = TryWrap(active, gx, gy, Math.Sign(mx), 0, out _, out gx, out gy);
            }
            else if (gy == beforeY && my != 0 && Math.Abs(my) > Math.Abs(mx) && !OnAnyMonitor(gx, gy + my))
            {
                wrapped = TryWrap(active, gx, gy, 0, Math.Sign(my), out _, out gx, out gy);
            }

            if (FindOwner(gx, gy, null, out string owner) && !string.Equals(owner, active, StringComparison.OrdinalIgnoreCase))
            {
                // "Don't switch at corners": stay on the active PC when leaving it from near a monitor corner.
                if (Setting.Values.BlockMouseAtCorners && NearCorner(activeScreens, beforeX - activeOffset.X, beforeY - activeOffset.Y))
                {
                    gx = beforeX;
                    gy = beforeY;
                }
                else if (Switch(owner, gx, gy))
                {
                    if (wrapped && string.Equals(owner, self, StringComparison.OrdinalIgnoreCase))
                    {
                        arrivingUntil = Common.GetTick() + ArrivalMs;
                    }

                    return true;
                }
                else
                {
                    // Not switching (too soon after the last switch, say): stay put. Keeping a position on the other PC
                    // would throw the pointer to the middle of this one on the next movement.
                    gx = beforeX;
                    gy = beforeY;
                }
            }

            Point u = Universal(active, activeScreens, activeOffset, gx, gy);
            pendingX = u.X;
            pendingY = u.Y;
            hasPending = true;
            return true;
        }

        /// <summary>The 0-65535 position to send to the active PC for the move just handled by <see cref="TryMove"/>.</summary>
        internal static bool TakePendingPosition(out int x, out int y)
        {
            x = pendingX;
            y = pendingY;
            bool had = hasPending;
            hasPending = false;
            return had;
        }

        /// <summary>False if nothing was switched. The 100 ms matches Event.PrepareToSwitchToMachine, which ignores a second switch.</summary>
        private static bool Switch(string target, long x, long y)
        {
            ID id = MachineStuff.IdFromName(target);
            long sinceLast = Common.GetTick() - MachineStuff.lastJump;
            if (id == ID.NONE || sinceLast is > 0 and < 100 || !Common.IsEasyMouseSwitchAllowed())
            {
                return false;
            }

            Point p;
            if (string.Equals(target, Common.MachineName, StringComparison.OrdinalIgnoreCase))
            {
                TryOffset(target, out Point o);
                p = new Point(Event.XY_BY_PIXEL + (int)(x - o.X), Event.XY_BY_PIXEL + (int)(y - o.Y));
            }
            else
            {
                if (!Screens.TryGetValue(target, out Monitor[] screens) || !TryOffset(target, out Point o))
                {
                    return false;
                }

                p = Universal(target, screens, o, x, y);
            }

            gx = x;
            gy = y;
            gValid = true;
            Core.Clipboard.HasSwitchedMachineSinceLastCopy = true;
            Event.PrepareToSwitchToMachine(id, p);
            return true;
        }

        /// <summary>"Wrap around": past the outermost screen, on to the screen at the far side of the arrangement.</summary>
        private static bool TryWrap(string from, long x, long y, int sx, int sy, out string target, out long toX, out long toY)
        {
            target = null;
            toX = x;
            toY = y;
            if (!Setting.Values.MatrixCircle)
            {
                return false;
            }

            var areas = new List<ScreenWrap.Area>();
            foreach (string name in Participants())
            {
                bool self = string.Equals(name, Common.MachineName, StringComparison.OrdinalIgnoreCase);
                if (Screens.TryGetValue(name, out Monitor[] screens) && TryOffset(name, out Point o) && (self || Common.IsConnectedTo(MachineStuff.IdFromName(name))))
                {
                    areas.AddRange(screens.Select(m => new ScreenWrap.Area(name, m.Left + (long)o.X, m.Top + (long)o.Y, m.Right + (long)o.X, m.Bottom + (long)o.Y)));
                }
            }

            if (!ScreenWrap.TryWrap(areas, from, x, y, sx, sy, out ScreenWrap.Area found, out toX, out toY))
            {
                return false;
            }

            target = found.Pc;
            return true;
        }

        private static Point Universal(string name, Monitor[] screens, Point offset, long x, long y)
        {
            int left = screens.Min(m => m.Left), top = screens.Min(m => m.Top), right = screens.Max(m => m.Right), bottom = screens.Max(m => m.Bottom);
            long lx = x - offset.X, ly = y - offset.Y;
            int ux = (int)Math.Clamp((lx - left) * 65535 / Math.Max(1, right - left), 0, 65535);
            int uy = (int)Math.Clamp((ly - top) * 65535 / Math.Max(1, bottom - top), 0, 65535);
            return new Point(ux, uy);
        }

        private static int Decode(int d) => d == 0 ? 0 : d > 0 ? d - Event.MOVE_MOUSE_RELATIVE : d + Event.MOVE_MOUSE_RELATIVE;

        private static IEnumerable<(int, int)> Directions(int dx, int dy)
        {
            // Try the direction of travel first, so a corner goes where the mouse is heading.
            var all = new List<(int, int)> { (-1, 0), (1, 0), (0, -1), (0, 1) };
            return all.OrderByDescending(d => (d.Item1 * Math.Sign(dx)) + (d.Item2 * Math.Sign(dy)));
        }

        /// <summary>Within 20 pixels of a corner of the monitor containing the point (for "Don't switch at corners").</summary>
        private static bool NearCorner(Monitor[] screens, long x, long y)
        {
            const int Zone = 20;
            foreach (Monitor m in screens)
            {
                if (x >= m.Left - 1 && x <= m.Right && y >= m.Top - 1 && y <= m.Bottom)
                {
                    bool nearX = x - m.Left < Zone || m.Right - 1 - x < Zone;
                    bool nearY = y - m.Top < Zone || m.Bottom - 1 - y < Zone;
                    return nearX && nearY;
                }
            }

            return false;
        }

        /// <summary>Every connected PC in the layout has reported its monitors (older versions never do).</summary>
        private static bool Ready()
        {
            int known = 0;
            foreach (string name in Participants())
            {
                bool self = string.Equals(name, Common.MachineName, StringComparison.OrdinalIgnoreCase);
                if (!self && !Common.IsConnectedTo(MachineStuff.IdFromName(name)))
                {
                    continue;
                }

                if (!Screens.ContainsKey(name))
                {
                    return false;
                }

                known++;
            }

            return known >= 2;
        }

        private static bool OnAnyMonitor(long x, long y) => FindOwner(x, y, null, out _);

        private static bool Owns(string name, long x, long y) => FindOwner(x, y, null, out string owner) && string.Equals(owner, name, StringComparison.OrdinalIgnoreCase);

        private static bool FindOwner(long x, long y, string exclude, out string owner)
        {
            foreach (string name in Participants())
            {
                if ((exclude != null && string.Equals(name, exclude, StringComparison.OrdinalIgnoreCase))
                    || !Screens.TryGetValue(name, out Monitor[] screens) || !TryOffset(name, out Point o))
                {
                    continue;
                }

                if (screens.Any(m => m.Contains(x - o.X, y - o.Y)) && (string.Equals(name, Common.MachineName, StringComparison.OrdinalIgnoreCase) || Common.IsConnectedTo(MachineStuff.IdFromName(name))))
                {
                    owner = name;
                    return true;
                }
            }

            owner = null;
            return false;
        }

        /// <summary>PCs in the layout grid (MWB's limit of 4), in grid order.</summary>
        private static IEnumerable<string> Participants() => MachineStuff.MachineMatrix.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim());

        private static bool TryOffset(string name, out Point offset)
        {
            if (current.Revision > 0 && current.Offsets.TryGetValue(name, out offset))
            {
                return true;
            }

            // No saved layout (or this PC isn't in it): follow the grid, in one row or two like MWB.
            string[] grid = MachineStuff.MachineMatrix;
            var boxes = new Rectangle?[grid.Length];
            int wanted = -1;
            for (int i = 0; i < grid.Length; i++)
            {
                string n = grid[i]?.Trim();
                if (!string.IsNullOrEmpty(n) && Screens.TryGetValue(n, out Monitor[] screens) && screens.Length > 0)
                {
                    boxes[i] = Rectangle.FromLTRB(screens.Min(m => m.Left), screens.Min(m => m.Top), screens.Max(m => m.Right), screens.Max(m => m.Bottom));
                    wanted = string.Equals(n, name, StringComparison.OrdinalIgnoreCase) ? i : wanted;
                }
            }

            if (wanted >= 0 && GridPlacement.Offsets(boxes, Setting.Values.MatrixOneRow)[wanted] is Point placed)
            {
                offset = placed;
                return true;
            }

            offset = Point.Empty;
            return false;
        }

        private static bool RefreshOwn(bool notify)
        {
            Monitor[] own = Screen.AllScreens.Select(s => new Monitor(s.Bounds.Left, s.Bounds.Top, s.Bounds.Right, s.Bounds.Bottom, 96, s.Primary)).ToArray();
            string signature = string.Join(";", own.Select(m => $"{m.Left},{m.Top},{m.Right},{m.Bottom},{m.Primary}"));
            Screens[Common.MachineName] = own;
            if (signature == lastOwnSignature)
            {
                return false;
            }

            lastOwnSignature = signature;
            if (notify)
            {
                Logger.Log($"Monitors on this PC: {own.Length} ({signature}).");
            }

            return true;
        }

        private static void BroadcastMonitors()
        {
            if (!Screens.TryGetValue(Common.MachineName, out Monitor[] own))
            {
                return;
            }

            for (int i = 0; i < Math.Min(own.Length, 16); i++)
            {
                var p = new DATA { Type = PackageType.MonitorInfo, Des = ID.ALL };
                p.Md.X = (own[i].Left & 0xFFFF) | (own[i].Top << 16);
                p.Md.Y = (own[i].Right & 0xFFFF) | (own[i].Bottom << 16);
                p.Md.WheelDelta = i | (Math.Min(own.Length, 16) << 8) | ((own[i].Primary ? 1 : 0) << 16);
                Common.SkSend(p, null);
            }
        }

        private static void BroadcastLayout()
        {
            Layout layout = current;
            foreach (KeyValuePair<string, Point> entry in layout.Offsets)
            {
                ID id = MachineStuff.IdFromName(entry.Key);
                if (id == ID.NONE)
                {
                    continue;
                }

                var p = new DATA { Type = PackageType.LayoutOffset, Des = ID.ALL };
                p.Md.X = (int)id;
                p.Md.Y = entry.Value.X;
                p.Md.WheelDelta = entry.Value.Y;
                p.Md.dwFlags = layout.Revision;
                Common.SkSend(p, null);
            }
        }

        private static int NewRevision() => (int)Math.Max(current.Revision + 1, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_790_000_000L));

        private sealed record Layout(int Revision, Dictionary<string, Point> Offsets)
        {
            internal static Layout Load()
            {
                var offsets = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
                string text = Setting.Values.ScreenLayout ?? string.Empty;
                string[] parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries);
                int revision = parts.Length > 0 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : 0;
                foreach (string entry in parts.Skip(1))
                {
                    string[] f = entry.Split('|');
                    if (f.Length == 3 && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) && int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                    {
                        offsets[f[0]] = new Point(x, y);
                    }
                }

                return new Layout(offsets.Count > 0 ? revision : 0, offsets);
            }

            internal void Save()
            {
                Setting.Values.ScreenLayout = Revision.ToString(CultureInfo.InvariantCulture) + ";" + string.Join(";", Offsets.Select(o => $"{o.Key}|{o.Value.X.ToString(CultureInfo.InvariantCulture)}|{o.Value.Y.ToString(CultureInfo.InvariantCulture)}"));
            }
        }
    }
}
