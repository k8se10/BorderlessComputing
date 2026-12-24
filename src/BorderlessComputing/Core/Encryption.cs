// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;

// <summary>
//     Encrypt/decrypt implementation.
// </summary>
// <history>
//     2008 created by Truong Do (ductdo).
//     2009-... modified by Truong Do (TruongDo).
//     2023- Included in PowerToys.
// </history>
namespace MouseWithoutBorders.Core;

internal static class Encryption
{
#pragma warning disable SA1307 // Accessible fields should begin with upper-case letter
    internal static string myKey;
#pragma warning restore SA1307
    private static uint magicNumber;
    private static Random ran = new(); // Used for non encryption related functionality.

    internal static Random Ran
    {
        get => Encryption.ran ??= new Random();
        set => Encryption.ran = value;
    }

    internal static uint MagicNumber
    {
        get => Encryption.magicNumber;
        set => Encryption.magicNumber = value;
    }

    internal static string MyKey
    {
        get => Encryption.myKey;
        set => Encryption.myKey = value;
    }

    private static string KeyDisplayedText(string key)
    {
        string displayedValue = string.Empty;
        int i = 0;

        do
        {
            int length = Math.Min(4, key.Length - i);
            displayedValue += string.Concat(key.AsSpan(i, length), "  ");
            i += 4;
        }
        while (i < key.Length - 1);

        return displayedValue.Trim();
    }

    internal static bool GeneratedKey { get; set; }

    internal static bool KeyCorrupted { get; set; }

    internal static uint Get24BitHash(string st)
    {
        if (string.IsNullOrEmpty(st))
        {
            return 0;
        }

        byte[] bytes = new byte[Package.PACKAGE_SIZE];
        for (int i = 0; i < Package.PACKAGE_SIZE; i++)
        {
            if (i < st.Length)
            {
                bytes[i] = (byte)st[i];
            }
        }

        var hash = SHA512.Create();
        byte[] hashValue = hash.ComputeHash(bytes);

        for (int i = 0; i < 50000; i++)
        {
            hashValue = hash.ComputeHash(hashValue);
        }

        Logger.LogDebug(string.Format(CultureInfo.CurrentCulture, "magic: {0},{1},{2}", hashValue[0], hashValue[1], hashValue[^1]));
        hash.Clear();
        return (uint)((hashValue[0] << 23) + (hashValue[1] << 16) + (hashValue[^1] << 8) + hashValue[2]);
    }

    internal static string CreateDefaultKey()
    {
        return CreateRandomKey();
    }

    private const int PW_LENGTH = Class.PairingCode.Length;

    // Borderless Computing: codes are typed on another PC by hand, so they use only upper-case letters and digits,
    // without look-alikes (0/O, 1/I/L) or symbols. 16 characters from 31 gives about 79 bits. Older keys still work.
    private const string CodeAlphabet = Class.PairingCode.Alphabet;

    internal static string CreateRandomKey()
    {
        var key = new char[PW_LENGTH];
        for (int i = 0; i < key.Length; i++)
        {
            key[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return new string(key);
    }

    internal static bool IsKeyValid(string key, out string error)
    {
        error = string.IsNullOrEmpty(key) || key.Length < 16 || Class.PairingKeyCodec.IsEncryptedValue(key)
            ? "Key must have at least 16 characters in length (spaces are discarded). Key must be auto generated in one of the machines."
            : null;

        return error == null;
    }
}
