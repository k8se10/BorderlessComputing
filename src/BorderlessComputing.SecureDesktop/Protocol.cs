// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

// Shared by the secure-desktop service/helper and the app (linked into BorderlessComputing.csproj).
using System;

namespace BorderlessComputing.SecureDesktop
{
    internal static class SecureDesktopProtocol
    {
        internal const string ServiceName = "BorderlessComputingSecureDesktop";

        /// <summary>Control pipe: the app sends <see cref="StartHelper"/>; the service answers 1 (helper running) or 0.</summary>
        internal const string ControlPipe = "BorderlessComputing.SecureDesktop.Control";

        internal const byte StartHelper = (byte)'S';

        /// <summary>Control pipe: raise Ctrl+Alt+Del on this PC (Windows' SendSAS; needs the SoftwareSASGeneration policy).</summary>
        internal const byte SendSas = (byte)'A';

        /// <summary>Message size: 1 type byte + 16 bytes of payload. Fixed, so nothing variable is ever parsed.</summary>
        internal const int MessageSize = 17;

        internal const byte Keyboard = 1;
        internal const byte Mouse = 2;

        // KEYEVENTF_EXTENDEDKEY | KEYUP | UNICODE | SCANCODE
        internal const uint KeyFlagsAllowed = 0x1 | 0x2 | 0x4 | 0x8;

        // MOUSEEVENTF_MOVE, LEFT/RIGHT/MIDDLE/X DOWN/UP, WHEEL, HWHEEL, VIRTUALDESK, ABSOLUTE
        internal const uint MouseFlagsAllowed = 0x0001 | 0x0002 | 0x0004 | 0x0008 | 0x0010 | 0x0020 | 0x0040 | 0x0080 | 0x0100 | 0x0800 | 0x1000 | 0x4000 | 0x8000;

        /// <summary>Input pipe of the helper in one session.</summary>
        internal static string InputPipe(int session) => $"BorderlessComputing.SecureDesktop.Input.{session}";

        internal static byte[] EncodeKey(ushort vk, ushort scan, uint flags)
        {
            var m = new byte[MessageSize];
            m[0] = Keyboard;
            BitConverter.TryWriteBytes(m.AsSpan(1), vk);
            BitConverter.TryWriteBytes(m.AsSpan(3), scan);
            BitConverter.TryWriteBytes(m.AsSpan(5), flags);
            return m;
        }

        internal static byte[] EncodeMouse(int dx, int dy, int data, uint flags)
        {
            var m = new byte[MessageSize];
            m[0] = Mouse;
            BitConverter.TryWriteBytes(m.AsSpan(1), dx);
            BitConverter.TryWriteBytes(m.AsSpan(5), dy);
            BitConverter.TryWriteBytes(m.AsSpan(9), data);
            BitConverter.TryWriteBytes(m.AsSpan(13), flags);
            return m;
        }
    }
}
