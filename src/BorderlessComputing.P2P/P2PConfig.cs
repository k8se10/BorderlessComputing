// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Text.Json;

namespace BorderlessComputing.P2P;

/// <summary>
/// User settings for the internet (P2P) transport, in %LOCALAPPDATA%\BorderlessComputing\p2p.json.
/// On by default: the relay is also how PCs with the same code find each other.
/// </summary>
public sealed class P2PConfig
{
    /// <summary>Bumped when defaults change, so older files can be migrated on load.</summary>
    public const int CurrentSchema = 2;
    /// <summary>The project's public rendezvous relay (Cloudflare Workers free tier). Used when no other is set.</summary>
    public const string DefaultRelayUrl = "https://borderless-computing-relay.officialk8.workers.dev";

    public bool Enabled { get; set; } = true;

    /// <summary>0 for files written by v0.5.0 (which defaulted to off), then <see cref="CurrentSchema"/>.</summary>
    public int Schema { get; set; }

    /// <summary>PCs the user removed from the layout. They aren't added back automatically when they link.</summary>
    public List<string> IgnoredPeers { get; set; } = [];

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
                var loaded = JsonSerializer.Deserialize<P2PConfig>(File.ReadAllText(path), P2PJson.Options) ?? new P2PConfig();
                if (loaded.Schema < CurrentSchema)
                {
                    // v0.5.0 shipped with the internet connection off, so PCs never found each other. Turn it on.
                    loaded.Enabled = true;
                    loaded.Schema = CurrentSchema;
                    loaded.Save(path);
                }

                return loaded;
            }

            var fresh = new P2PConfig { Schema = CurrentSchema };
            fresh.Save(path);
            return fresh;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            P2PLog.Info($"Could not read P2P settings: {e.GetType().Name}. P2P stays off.");
        }

        return new P2PConfig { Schema = CurrentSchema };
    }

    public bool IsIgnored(string name) => IgnoredPeers.Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));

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
