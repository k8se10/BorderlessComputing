// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;

using MouseWithoutBorders.Core;

// Borderless Computing: new file. Settings sync across your PCs: a change on any PC applies to every PC.
// Synced: edge switching, wrap, corners, parking the pointer, relative movement, games keep the mouse, Gaming mode,
// clipboard and files, the pointer on mouseless PCs, blocking the screen saver, controller sharing.
// Per PC on purpose: control of UAC prompts and the lock screen, the network checks, keyboard shortcuts.
//
// SettingsSync (32-byte package, so older versions just skip it): Md.X = flags (bits below), Md.Y = edge switching
// mode, Md.WheelDelta = revision, Md.dwFlags = format (1). Every PC keeps the newest revision. Changes are found by
// comparing once a second, so the Settings page, hotkeys and the old screens all count; values applied from another PC
// don't count as a new change, so there's no echo.
namespace MouseWithoutBorders.Class
{
    internal static class SettingsSync
    {
        private const int Format = 1;
        private const long BroadcastEveryMs = 10_000;

        private static int known = -1;
        private static int knownMode = -1;
        private static long lastBroadcast;

        /// <summary>Called about once a second from the UI timer.</summary>
        internal static void Tick()
        {
            (int flags, int mode) = Read();
            long now = Common.GetTick();
            if (known == -1)
            {
                // First look after starting: what we have is what we had, not a new change.
                known = flags;
                knownMode = mode;
            }
            else if (flags != known || mode != knownMode)
            {
                known = flags;
                knownMode = mode;
                Setting.Values.SettingsRevision = NewRevision();
                Logger.Log($"Settings changed here (revision {Setting.Values.SettingsRevision}); sending to every PC.");
                lastBroadcast = 0;
            }

            if (now - lastBroadcast > BroadcastEveryMs && Setting.Values.SettingsRevision > 0)
            {
                lastBroadcast = now;
                var p = new DATA { Type = PackageType.SettingsSync, Des = ID.ALL };
                p.Md.X = flags;
                p.Md.Y = mode;
                p.Md.WheelDelta = Setting.Values.SettingsRevision;
                p.Md.dwFlags = Format;
                Common.SkSend(p, null);
            }
        }

        internal static void OnReceived(DATA p)
        {
            int revision = p.Md.WheelDelta;
            if (p.Md.dwFlags != Format || revision <= Setting.Values.SettingsRevision || p.Md.Y is < 0 or > 3)
            {
                return;
            }

            (int before, _) = Read();
            int flags = p.Md.X;
            Common.DoSomethingInUIThread(() =>
            {
                Settings s = Setting.Values;
                s.PauseInstantSaving = true;
                try
                {
                    s.MatrixCircle = Bit(flags, 0);
                    s.HideMouse = Bit(flags, 1);
                    s.BlockMouseAtCorners = Bit(flags, 2);
                    s.MoveMouseRelatively = Bit(flags, 3);
                    s.RespectMouseCapture = Bit(flags, 4);
                    s.GamingMode = Bit(flags, 5);
                    s.ShareClipboard = Bit(flags, 6);
                    s.TransferFile = Bit(flags, 7) && Bit(flags, 6);
                    s.DrawMouse = Bit(flags, 8);
                    s.BlockScreenSaver = Bit(flags, 9);
                    s.ShareControllers = Bit(flags, 10);
                    s.EasyMouse = p.Md.Y;
                    s.SettingsRevision = revision;
                }
                finally
                {
                    s.PauseInstantSaving = false;
                }

                s.SaveSettings();
                (known, knownMode) = Read();
                if (!s.DrawMouse)
                {
                    CustomCursor.ShowFakeMouseCursor(int.MinValue, int.MinValue);
                }

                if (Bit(before, 10) != Bit(flags, 10))
                {
                    GamepadShare.Restart();
                }

                Logger.Log($"Settings updated from PC {(uint)p.Src} (revision {revision}).");
            });
        }

        private static (int Flags, int Mode) Read()
        {
            Settings s = Setting.Values;
            int f = 0;
            f |= s.MatrixCircle ? 1 << 0 : 0;
            f |= s.HideMouse ? 1 << 1 : 0;
            f |= s.BlockMouseAtCorners ? 1 << 2 : 0;
            f |= s.MoveMouseRelatively ? 1 << 3 : 0;
            f |= s.RespectMouseCapture ? 1 << 4 : 0;
            f |= s.GamingMode ? 1 << 5 : 0;
            f |= s.ShareClipboard ? 1 << 6 : 0;
            f |= s.TransferFile ? 1 << 7 : 0;
            f |= s.DrawMouse ? 1 << 8 : 0;
            f |= s.BlockScreenSaver ? 1 << 9 : 0;
            f |= s.ShareControllers ? 1 << 10 : 0;
            return (f, s.EasyMouse);
        }

        private static bool Bit(int flags, int bit) => (flags & (1 << bit)) != 0;

        private static int NewRevision() => (int)Math.Max(Setting.Values.SettingsRevision + 1L, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_790_000_000L);
    }
}
