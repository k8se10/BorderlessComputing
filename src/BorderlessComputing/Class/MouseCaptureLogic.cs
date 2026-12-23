// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;

// Borderless Computing: new file. The decisions behind MouseCapture, without any Windows calls so they can be tested.
namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Turns "does the app hold the mouse right now?" samples into a steady answer. A hold starts at once. It ends at
    /// once when another window comes to the front, and otherwise only after the app has let go for a moment: a single
    /// wrong sample used to flip the controlling PC to absolute positions and back, which threw a game's view around.
    /// </summary>
    internal sealed class HoldState
    {
        internal const long ReleaseAfterMs = 250;

        private nint window;
        private long clearSince = -1;

        internal bool Held { get; private set; }

        internal bool Update(long now, nint foreground, bool sample)
        {
            if (sample)
            {
                Held = true;
                window = foreground;
                clearSince = -1;
            }
            else if (Held)
            {
                clearSince = clearSince < 0 ? now : clearSince;
                if (foreground != window || now - clearSince >= ReleaseAfterMs)
                {
                    Held = false;
                    clearSince = -1;
                }
            }

            return Held;
        }
    }

    /// <summary>
    /// Notices a game that puts the pointer back to one spot after every movement (mouse-look). This works without
    /// asking whether the pointer is hidden, which means nothing on a PC with no mouse of its own.
    /// Call <see cref="Sample"/> with the pointer's position before each movement, and <see cref="Sent"/> with the
    /// position a movement asked for (or <see cref="SentRelative"/>).
    /// </summary>
    internal sealed class RecentreDetector
    {
        internal const int SightingsToHold = 3;
        internal const int QuietMovesToRelease = 40;
        private const int Near = 3;
        private const long WindowMs = 500;

        // Injection isn't instant, so the pointer may still be at one of the last few places it was sent to.
        private readonly (int X, int Y)[] targets = new (int, int)[8];
        private int targetCount;
        private int nextTarget;
        private bool moved;
        private bool hasAnchor;
        private (int X, int Y) anchor;
        private int sightings;
        private long lastSighting;
        private int quiet;

        internal bool Held { get; private set; }

        internal void Reset()
        {
            targetCount = nextTarget = sightings = quiet = 0;
            moved = hasAnchor = Held = false;
        }

        internal void Sent(int x, int y)
        {
            Remember(x, y);
            moved = true;
        }

        internal void SentRelative(int dx, int dy)
        {
            targetCount = nextTarget = 0;
            moved = Math.Abs(dx) + Math.Abs(dy) > Near;
        }

        internal void Sample(int x, int y, long now)
        {
            if (targetCount == 0 && !Held)
            {
                Remember(x, y); // Where it was before we moved it: on a slow start it's still there for a few packets.
            }

            if (!moved)
            {
                return;
            }

            moved = false;
            bool atAnchor = hasAnchor && IsNear((x, y), anchor);
            if (atAnchor && !IsRecentTarget((x, y)))
            {
                sightings = now - lastSighting > WindowMs && !Held ? 1 : sightings + 1;
                lastSighting = now;
                quiet = 0;
                Held |= sightings >= SightingsToHold;
                return;
            }

            if (Held)
            {
                if (++quiet >= QuietMovesToRelease)
                {
                    Reset();
                }
            }
            else if (targetCount > 0 && !IsRecentTarget((x, y)))
            {
                // Somewhere we never sent it: possibly the spot the game keeps returning to.
                anchor = (x, y);
                hasAnchor = true;
                sightings = 1;
                lastSighting = now;
            }
        }

        private void Remember(int x, int y)
        {
            targets[nextTarget] = (x, y);
            nextTarget = (nextTarget + 1) % targets.Length;
            targetCount = Math.Min(targetCount + 1, targets.Length);
        }

        private bool IsRecentTarget((int X, int Y) p)
        {
            for (int i = 0; i < targetCount; i++)
            {
                if (IsNear(p, targets[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsNear((int X, int Y) a, (int X, int Y) b) => Math.Abs(a.X - b.X) <= Near && Math.Abs(a.Y - b.Y) <= Near;
    }

    /// <summary>
    /// Adds up mouse movement waiting to be sent, so a slow moment on the link sends one packet with the whole movement
    /// instead of a queue of old ones. Relative movement is summed (nothing is lost); of positions, the newest wins.
    /// </summary>
    internal static class MoveMerge
    {
        internal const int Relative = 100000; // Event.MOVE_MOUSE_RELATIVE

        internal static bool IsRelative(int x, int y) => Math.Abs(x) >= Relative && Math.Abs(y) >= Relative;

        internal static int Decode(int value) => value < 0 ? value + Relative : value - Relative;

        internal static int Encode(int delta) => delta < 0 ? delta - Relative : delta + Relative;

        internal static bool TryMerge(ref int x, ref int y, int nextX, int nextY)
        {
            bool relative = IsRelative(x, y);
            if (relative != IsRelative(nextX, nextY))
            {
                return false;
            }

            x = relative ? Encode(Decode(x) + Decode(nextX)) : nextX;
            y = relative ? Encode(Decode(y) + Decode(nextY)) : nextY;
            return true;
        }
    }
}
