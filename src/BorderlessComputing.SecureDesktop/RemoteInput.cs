// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using MouseWithoutBorders.Core;

namespace BorderlessComputing.SecureDesktop
{
    internal readonly record struct MonitorBounds(int Left, int Top, int Right, int Bottom, bool Primary);

    /// <summary>The Windows calls the agent makes, so the rest can be tested without a sign-in screen.</summary>
    internal interface IInputTarget
    {
        bool Key(ushort vk, uint flags);

        bool Mouse(int dx, int dy, int data, uint flags);

        (int X, int Y) Cursor { get; }

        IReadOnlyList<MonitorBounds> Monitors { get; }

        void RequestCtrlAltDel();
    }

    /// <summary>
    /// Turns the mouse and keyboard packages of the app's protocol into input on this PC, the way the app's
    /// InputSimulation does, and remembers what is held down so nothing stays stuck when a PC leaves.
    /// </summary>
    internal sealed class RemoteInput
    {
        // Distances at or above this mark relative movement (Event.MOVE_MOUSE_RELATIVE in the app).
        internal const int RelativeOffset = 100_000;

        private const uint KeyExtended = 0x1, KeyUp = 0x2;
        private const int HookExtended = 0x01, HookUp = 0x80;
        private const uint Move = 0x0001, VirtualDesk = 0x4000, Absolute = 0x8000;
        private const int WmMouseMove = 0x200;
        private const int VkEnd = 0x23;

        private readonly IInputTarget target;
        private readonly object gate = new();
        private readonly Dictionary<ushort, uint> keysDown = [];
        private readonly HashSet<(uint UpFlag, int Data)> buttonsDown = [];

        internal RemoteInput(IInputTarget target) => this.target = target;

        internal long Injected { get; private set; }

        internal void Key(KEYBDDATA key)
        {
            if (key.wVk is <= 0 or > 0xFE)
            {
                return;
            }

            ushort vk = (ushort)key.wVk;
            bool up = (key.dwFlags & HookUp) != 0;
            uint extended = (key.dwFlags & HookExtended) != 0 ? KeyExtended : 0;
            lock (gate)
            {
                if (!up && vk == VkEnd && Held(0x11, 0xA2, 0xA3) && Held(0x12, 0xA4, 0xA5))
                {
                    // Ctrl+Alt+End: Ctrl+Alt+Del can't be typed, so the service raises it. For PCs that require it to sign in.
                    ReleaseAllLocked();
                    target.RequestCtrlAltDel();
                    return;
                }

                if (up)
                {
                    keysDown.Remove(vk);
                }
                else
                {
                    keysDown[vk] = extended;
                }

                Count(target.Key(vk, extended | (up ? KeyUp : 0)));
            }
        }

        /// <summary>Injects one mouse package. Returns the movement when it was relative, for edge detection.</summary>
        internal (int Dx, int Dy)? Mouse(MOUSEDATA mouse)
        {
            lock (gate)
            {
                if (mouse.dwFlags == WmMouseMove)
                {
                    if (Math.Abs((long)mouse.X) >= RelativeOffset && Math.Abs((long)mouse.Y) >= RelativeOffset)
                    {
                        int dx = FromRelative(mouse.X), dy = FromRelative(mouse.Y);
                        Count(target.Mouse(dx, dy, 0, Move));
                        return (dx, dy);
                    }

                    // 0 to 65535 across all of this PC's monitors.
                    Count(target.Mouse(Math.Clamp(mouse.X, 0, 65535), Math.Clamp(mouse.Y, 0, 65535), 0, Move | Absolute | VirtualDesk));
                    return null;
                }

                (uint flag, uint upFlag, bool down) = mouse.dwFlags switch
                {
                    0x201 => (0x0002u, 0x0004u, true),
                    0x202 => (0x0004u, 0x0004u, false),
                    0x204 => (0x0008u, 0x0010u, true),
                    0x205 => (0x0010u, 0x0010u, false),
                    0x207 => (0x0020u, 0x0040u, true),
                    0x208 => (0x0040u, 0x0040u, false),
                    0x20B => (0x0080u, 0x0100u, true),
                    0x20C => (0x0100u, 0x0100u, false),
                    0x20A => (0x0800u, 0u, false),
                    0x20E => (0x1000u, 0u, false),
                    _ => (0u, 0u, false),
                };
                if (flag == 0)
                {
                    return null;
                }

                if (upFlag != 0)
                {
                    _ = down ? buttonsDown.Add((upFlag, mouse.WheelDelta)) : buttonsDown.Remove((upFlag, mouse.WheelDelta));
                }

                Count(target.Mouse(0, 0, mouse.WheelDelta, flag));
                return null;
            }
        }

        internal void ReleaseAll()
        {
            lock (gate)
            {
                ReleaseAllLocked();
            }
        }

        private void ReleaseAllLocked()
        {
            foreach ((ushort vk, uint extended) in keysDown)
            {
                target.Key(vk, extended | KeyUp);
            }

            foreach ((uint upFlag, int data) in buttonsDown)
            {
                target.Mouse(0, 0, data, upFlag);
            }

            keysDown.Clear();
            buttonsDown.Clear();
        }

        private bool Held(params ushort[] keys) => keys.Any(keysDown.ContainsKey);

        private void Count(bool ok)
        {
            if (ok)
            {
                Injected++;
            }
        }

        private static int FromRelative(int value) => value < 0 ? value + RelativeOffset : value - RelativeOffset;
    }
}
