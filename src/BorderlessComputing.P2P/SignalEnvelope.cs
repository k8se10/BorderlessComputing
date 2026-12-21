// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BorderlessComputing.P2P;

/// <summary>
/// A signalling message between two peers, carried opaquely by the relay. The MAC (keyed by the pairing key)
/// stops the relay, or anyone who learns the room ID, from forging or replaying connection setup.
/// MWB's own AuthenticatedStream still authenticates the actual data channel end-to-end on top of this.
/// </summary>
internal sealed class SignalEnvelope
{
    private static readonly TimeSpan MaxSkew = TimeSpan.FromMinutes(2);

    [JsonPropertyName("k")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("s")]
    public string Session { get; set; } = string.Empty;

    [JsonPropertyName("ts")]
    public long Timestamp { get; set; }

    [JsonPropertyName("n")]
    public string Nonce { get; set; } = string.Empty;

    /// <summary>The body as a JSON string, so the MAC covers exact bytes with no canonicalisation step.</summary>
    [JsonPropertyName("b")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("m")]
    public string Mac { get; set; } = string.Empty;

    public static SignalEnvelope Create<T>(byte[] key, string from, string to, string kind, string session, T body, JsonSerializerOptions? options = null)
    {
        var envelope = new SignalEnvelope
        {
            Kind = kind,
            Session = session,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Nonce = DeviceIdentity.Base64Url(RandomNumberGenerator.GetBytes(12)),
            Body = JsonSerializer.Serialize(body, options ?? P2PJson.Options),
        };
        envelope.Mac = Convert.ToBase64String(envelope.ComputeMac(key, from, to));
        return envelope;
    }

    public bool Verify(byte[] key, string from, string to, ReplayGuard replay, DateTimeOffset now)
    {
        if (Kind.Length is 0 or > 32 || Session.Length is 0 or > 64 || Nonce.Length is 0 or > 64)
        {
            return false;
        }

        if (Math.Abs(now.ToUnixTimeMilliseconds() - Timestamp) > MaxSkew.TotalMilliseconds)
        {
            return false;
        }

        Span<byte> received = stackalloc byte[32];
        if (!Convert.TryFromBase64String(Mac, received, out int written) || written != 32)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(received, ComputeMac(key, from, to)))
        {
            return false;
        }

        return replay.TryAccept(from + "/" + Nonce, now);
    }

    public T? ReadBody<T>() => JsonSerializer.Deserialize<T>(Body, P2PJson.Options);

    private byte[] ComputeMac(byte[] key, string from, string to)
    {
        string transcript = string.Join('\n', "bc-signal-v1", from, to, Kind, Session, Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture), Nonce, Body);
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(transcript));
    }
}

/// <summary>Remembers recently seen nonces so a captured signal can't be replayed inside the timestamp window.</summary>
internal sealed class ReplayGuard
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, DateTimeOffset> seen = new();

    public bool TryAccept(string key, DateTimeOffset now)
    {
        if (seen.Count > 4096)
        {
            foreach (var entry in seen)
            {
                if (now - entry.Value > Window)
                {
                    seen.TryRemove(entry.Key, out _);
                }
            }
        }

        return seen.TryAdd(key, now);
    }
}

internal static class P2PJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
