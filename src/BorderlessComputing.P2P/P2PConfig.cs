// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Text.Json;

namespace BorderlessComputing.P2P;

/// <summary>
/// User settings for the internet (P2P) transport, in %LOCALAPPDATA%\BorderlessComputing\p2p.json.
/// Off until a relay URL is set, so plain LAN use is unaffected.
/// </summary>
public sealed class P2PConfig
{
    /// <summary>The project's public rendezvous relay (Cloudflare Workers free tier). Used when no other is set.</summary>
    public const string DefaultRelayUrl = "https://borderless-computing-relay.officialk8.workers.dev";

    public bool Enabled { get; set; }

    /// <summary>The rendezvous Worker. Empty means <see cref="DefaultRelayUrl"/>.</summary>
    public string RelayUrl { get; set; } = DefaultRelayUrl;

    /// <summary>The relay actually used: the configured one, or the default when none is set.</summary>
    public string EffectiveRelayUrl => string.IsNullOrWhiteSpace(RelayUrl) ? DefaultRelayUrl : RelayUrl.Trim();

    public static P2PConfig Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<P2PConfig>(File.ReadAllText(path), P2PJson.Options) ?? new P2PConfig();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new P2PConfig(), new JsonSerializerOptions(P2PJson.Options) { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            P2PLog.Info($"Could not read P2P settings: {e.GetType().Name}. P2P stays off.");
        }

        return new P2PConfig();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions(P2PJson.Options) { WriteIndented = true }));
    }

    public bool TryGetRelayUri(out Uri? uri)
    {
        uri = null;
        return Enabled
            && Uri.TryCreate(EffectiveRelayUrl, UriKind.Absolute, out uri)
            && uri.Scheme is "https" or "wss" or "http" or "ws";
    }
}
