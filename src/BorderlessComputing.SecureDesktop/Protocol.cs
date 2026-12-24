// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

// Shared by the secure-desktop service/helper and the app (linked into BorderlessComputing.csproj).
using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;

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

        /// <summary>
        /// Control pipe: store a new <see cref="SignInProfile"/>. Followed by its length (4 bytes) and its JSON. The
        /// service answers 1 when it's stored (or, when turned off, deleted).
        /// </summary>
        internal const byte SetProfile = (byte)'P';

        /// <summary>Message size: 1 type byte + 16 bytes of payload. Fixed, so nothing variable is ever parsed.</summary>
        internal const int MessageSize = 17;

        internal const byte Keyboard = 1;
        internal const byte Mouse = 2;

        // KEYEVENTF_EXTENDEDKEY | KEYUP | UNICODE | SCANCODE
        internal const uint KeyFlagsAllowed = 0x1 | 0x2 | 0x4 | 0x8;

        // MOUSEEVENTF_MOVE, LEFT/RIGHT/MIDDLE/X DOWN/UP, WHEEL, HWHEEL, VIRTUALDESK, ABSOLUTE
        internal const uint MouseFlagsAllowed = 0x0001 | 0x0002 | 0x0004 | 0x0008 | 0x0010 | 0x0020 | 0x0040 | 0x0080 | 0x0100 | 0x0800 | 0x1000 | 0x4000 | 0x8000;

        /// <summary>
        /// True if the pipe was created by Windows' SYSTEM account in the given session. Only SYSTEM and elevated programs
        /// can make a pipe with these owners, so another program that took the name first can't pass and read the input.
        /// </summary>
        internal static bool IsSystemPipe(PipeStream pipe, int session)
        {
            if (!GetNamedPipeServerSessionId(pipe.SafePipeHandle, out uint actual) || actual != (uint)session)
            {
                return false;
            }

            try
            {
                return pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner
                    && (owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
            }
            catch (Exception e) when (e is UnauthorizedAccessException or InvalidOperationException or System.IO.IOException)
            {
                return false;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeServerSessionId(SafeHandle pipe, out uint session);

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

    /// <summary>
    /// The keys and mouse buttons pressed through the helper and not released yet. The app sends their release the same
    /// way, and the helper releases them itself if the app goes away, so nothing stays held.
    /// </summary>
    internal sealed class HeldInput
    {
        private const uint KeyUp = 0x2;
        private const uint AllButtonsDown = 0x0002 | 0x0008 | 0x0020 | 0x0080;

        private readonly Dictionary<(byte Kind, int Id), byte[]> releases = [];

        internal int Count => releases.Count;

        /// <summary>Records one message. True if it releases something that was pressed here.</summary>
        internal bool Track(byte[] m)
        {
            if (m[0] == SecureDesktopProtocol.Keyboard)
            {
                ushort vk = BitConverter.ToUInt16(m, 1), scan = BitConverter.ToUInt16(m, 3);
                uint flags = BitConverter.ToUInt32(m, 5);
                var key = (SecureDesktopProtocol.Keyboard, (vk << 16) | scan);
                if ((flags & KeyUp) != 0)
                {
                    return releases.Remove(key);
                }

                releases[key] = SecureDesktopProtocol.EncodeKey(vk, scan, flags | KeyUp);
                return false;
            }

            uint mouse = BitConverter.ToUInt32(m, 13);
            int data = BitConverter.ToInt32(m, 9);
            bool released = false;
            for (uint down = 0x0002; down <= 0x0080; down <<= 2)
            {
                uint up = down << 1;
                var button = (SecureDesktopProtocol.Mouse, (int)down | (down == 0x0080 ? data << 16 : 0));
                if ((mouse & up) != 0)
                {
                    released |= releases.Remove(button);
                }
                else if ((mouse & down & AllButtonsDown) != 0)
                {
                    releases[button] = SecureDesktopProtocol.EncodeMouse(0, 0, down == 0x0080 ? data : 0, up);
                }
            }

            return released;
        }

        /// <summary>True if this message releases something that was pressed here. Changes nothing.</summary>
        internal bool Releases(byte[] m)
        {
            if (m[0] == SecureDesktopProtocol.Keyboard)
            {
                return (BitConverter.ToUInt32(m, 5) & KeyUp) != 0 && releases.ContainsKey((SecureDesktopProtocol.Keyboard, (BitConverter.ToUInt16(m, 1) << 16) | BitConverter.ToUInt16(m, 3)));
            }

            uint mouse = BitConverter.ToUInt32(m, 13);
            for (uint down = 0x0002; down <= 0x0080; down <<= 2)
            {
                if ((mouse & (down << 1)) != 0 && releases.ContainsKey((SecureDesktopProtocol.Mouse, (int)down | (down == 0x0080 ? BitConverter.ToInt32(m, 9) << 16 : 0))))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The messages that release everything still held. Forgets them.</summary>
        internal List<byte[]> TakeReleases()
        {
            var all = new List<byte[]>(releases.Values);
            releases.Clear();
            return all;
        }
    }
}
