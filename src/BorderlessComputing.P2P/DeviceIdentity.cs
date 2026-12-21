// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Security.Cryptography;

namespace BorderlessComputing.P2P;

/// <summary>A random, persistent ID for this device. It identifies the device to its peers, never its IP.</summary>
public static class DeviceIdentity
{
    public static string LoadOrCreate(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                string existing = File.ReadAllText(path).Trim();
                if (IsValid(existing))
                {
                    return existing;
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        string id = Base64Url(RandomNumberGenerator.GetBytes(18));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, id);
        return id;
    }

    internal static bool IsValid(string id) =>
        id.Length is >= 16 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    internal static string Base64Url(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
