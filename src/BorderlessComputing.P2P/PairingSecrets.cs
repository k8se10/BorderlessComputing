// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Security.Cryptography;
using System.Text;

namespace BorderlessComputing.P2P;

/// <summary>
/// Values derived from MWB's shared pairing key. The relay only ever sees <see cref="RoomId"/>, a one-way hash.
/// PBKDF2 makes guessing the key from the room ID expensive, matching MWB's own key stretching.
/// </summary>
public sealed class PairingSecrets
{
    private const int Iterations = 200_000;
    private static readonly byte[] Salt = Encoding.UTF8.GetBytes("borderless-computing/p2p/v1");

    private PairingSecrets(string roomId, byte[] signalKey)
    {
        RoomId = roomId;
        SignalKey = signalKey;
    }

    /// <summary>64 lowercase hex characters. Identifies the paired group to the relay.</summary>
    public string RoomId { get; }

    /// <summary>Authenticates signalling and hole-punch packets between peers.</summary>
    internal byte[] SignalKey { get; }

    public static PairingSecrets FromPairingKey(string pairingKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pairingKey);
        byte[] material = Rfc2898DeriveBytes.Pbkdf2(pairingKey, Salt, Iterations, HashAlgorithmName.SHA256, 64);
        try
        {
            string roomId = Convert.ToHexStringLower(SHA256.HashData(material.AsSpan(0, 32)));
            return new PairingSecrets(roomId, material[32..]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(material);
        }
    }
}
