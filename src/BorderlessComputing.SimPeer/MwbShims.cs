// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Security.Cryptography;
using System.Text;

namespace MouseWithoutBorders.Core;

// Minimal stand-ins for the parts of MWB's Common/Encryption that the linked packet sources use.
internal static class Common
{
    internal static byte[] GetBytes(string st) => Encoding.ASCII.GetBytes(st);

    internal static string GetString(byte[] bytes) => Encoding.ASCII.GetString(bytes);
}

internal static class Encryption
{
    internal static string MyKey { get; set; } = string.Empty;

    internal static uint MagicNumber { get; set; }

    // Same derivation as MWB's Encryption.Get24BitHash, so frame headers match the real app.
    internal static uint Get24BitHash(string st)
    {
        byte[] bytes = new byte[Package.PACKAGE_SIZE];
        for (int i = 0; i < Package.PACKAGE_SIZE && i < st.Length; i++)
        {
            bytes[i] = (byte)st[i];
        }

        byte[] hashValue = SHA512.HashData(bytes);
        for (int i = 0; i < 50000; i++)
        {
            hashValue = SHA512.HashData(hashValue);
        }

        return (uint)((hashValue[0] << 23) + (hashValue[1] << 16) + (hashValue[^1] << 8) + hashValue[2]);
    }
}
