// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using MouseWithoutBorders.Core;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Reads and writes the app's message frames on an authenticated connection: the pairing hash in bytes 2-3 and a
    /// checksum in byte 1, as SocketStuff.TcpSendData and ReadMessageFrame do.
    /// </summary>
    internal static class MessageFrames
    {
        internal static byte[] Encode(DATA package, uint magic)
        {
            byte[] bytes = package.Bytes;
            bytes[3] = (byte)(magic >> 24);
            bytes[2] = (byte)(magic >> 16);
            bytes[1] = Checksum(bytes);
            return bytes;
        }

        internal static DATA Read(Stream stream, uint magic)
        {
            var buffer = new byte[Package.PACKAGE_SIZE_EX];
            stream.ReadExactly(buffer, 0, Package.PACKAGE_SIZE);
            if (buffer[3] != (byte)(magic >> 24) || buffer[2] != (byte)(magic >> 16) || buffer[1] != Checksum(buffer) || buffer[0] == 0)
            {
                throw new InvalidDataException("Invalid message frame.");
            }

            buffer[3] = buffer[2] = buffer[1] = 0;
            var package = new DATA(buffer);
            if (package.IsBigPackage)
            {
                stream.ReadExactly(buffer, Package.PACKAGE_SIZE, Package.PACKAGE_SIZE_EX - Package.PACKAGE_SIZE);
                package = new DATA(buffer);
            }

            return package;
        }

        private static byte Checksum(byte[] frame)
        {
            byte sum = 0;
            for (int i = 2; i < Package.PACKAGE_SIZE; i++)
            {
                sum = (byte)(sum + frame[i]);
            }

            return sum;
        }
    }
}
