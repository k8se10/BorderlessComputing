// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Linq;

// Borderless Computing: new file. "Wrap around" for the screen arrangement (see ScreenLayout), as plain geometry so it can
// be tested. Past the outermost screen in a row or column, the pointer comes back in at the screen on the far side.
namespace MouseWithoutBorders.Class
{
    internal static class ScreenWrap
    {
        /// <summary>One monitor on the shared canvas. Right and Bottom are just outside it.</summary>
        internal readonly record struct Area(string Pc, long Left, long Top, long Right, long Bottom);

        /// <summary>
        /// Where the pointer goes when it leaves <paramref name="from"/> at (x, y) heading (sx, sy), one of which is 0.
        /// False when there's nowhere to wrap to: another screen lies further that way (even if it doesn't touch), or the
        /// far side belongs to the same PC, whose own edges Windows handles.
        /// </summary>
        internal static bool TryWrap(IReadOnlyList<Area> screens, string from, long x, long y, int sx, int sy, out Area target, out long toX, out long toY)
        {
            // Work left to right; a vertical wrap is the same thing turned on its side.
            bool vertical = sy != 0;
            int heading = vertical ? sy : sx;
            List<Area> all = vertical ? screens.Select(Turn).ToList() : screens.ToList();
            (long along, long across) = vertical ? (y, x) : (x, y);
            target = default;
            toX = x;
            toY = y;
            if (heading == 0 || (sx != 0 && sy != 0) || !TryFindHere(all, from, along, across, out Area here))
            {
                return false;
            }

            across = Math.Clamp(across, here.Top, here.Bottom - 1);
            List<Area> row = all.Where(a => a.Top < here.Bottom && a.Bottom > here.Top).ToList();
            if (row.Any(a => heading > 0 ? a.Left >= here.Right : a.Right <= here.Left))
            {
                return false;
            }

            List<Area> behind = row.Where(a => heading > 0 ? a.Right <= here.Left : a.Left >= here.Right).ToList();

            // A screen level with the pointer first, then any that shares part of this screen's side.
            if (!TryFarthest(behind.Where(a => across >= a.Top && across < a.Bottom), heading, across, from, out Area found)
                && !TryFarthest(behind, heading, across, from, out found))
            {
                return false;
            }

            long landAlong = heading > 0 ? found.Left : found.Right - 1, landAcross = Math.Clamp(across, found.Top, found.Bottom - 1);
            target = vertical ? Turn(found) : found;
            (toX, toY) = vertical ? (landAcross, landAlong) : (landAlong, landAcross);
            return true;
        }

        private static Area Turn(Area a) => new(a.Pc, a.Top, a.Left, a.Bottom, a.Right);

        private static bool SamePc(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>The screen of this PC the pointer is on, or the nearest (a hook can report a point just past the edge).</summary>
        private static bool TryFindHere(List<Area> all, string from, long x, long y, out Area here)
        {
            List<Area> own = all.Where(a => SamePc(a.Pc, from)).OrderBy(a => Gap(x, a.Left, a.Right) + Gap(y, a.Top, a.Bottom)).ToList();
            here = own.FirstOrDefault();
            return own.Count > 0;
        }

        private static long Gap(long v, long low, long high) => v < low ? low - v : v >= high ? v - high + 1 : 0;

        private static bool TryFarthest(IEnumerable<Area> candidates, int heading, long across, string from, out Area found)
        {
            List<Area> order = (heading > 0 ? candidates.OrderBy(a => a.Left) : candidates.OrderByDescending(a => a.Right))
                .ThenBy(a => Gap(across, a.Top, a.Bottom)).ToList();
            found = order.FirstOrDefault();
            return order.Count > 0 && !SamePc(found.Pc, from);
        }
    }
}
