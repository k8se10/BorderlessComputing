// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Text.Json;

namespace BorderlessComputing.P2P.Tests;

[TestClass]
public sealed class ConfigTests
{
    [TestMethod]
    public void NewConfigUsesTheProjectRelay()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bc-p2p-config-" + Guid.NewGuid().ToString("N"));
        var config = P2PConfig.Load(Path.Combine(dir, "p2p.json"));
        Assert.AreEqual(P2PConfig.DefaultRelayUrl, config.EffectiveRelayUrl);
        Assert.IsTrue(File.ReadAllText(Path.Combine(dir, "p2p.json")).Contains(P2PConfig.DefaultRelayUrl, StringComparison.Ordinal));
    }

    [TestMethod]
    public void EmptyRelayFallsBackToDefaultAndCustomOneIsKept()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bc-p2p-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "p2p.json");

        File.WriteAllText(path, JsonSerializer.Serialize(new { enabled = true, relayUrl = "" }));
        var empty = P2PConfig.Load(path);
        Assert.IsTrue(empty.TryGetRelayUri(out var uri));
        Assert.AreEqual(new Uri(P2PConfig.DefaultRelayUrl), uri);

        File.WriteAllText(path, JsonSerializer.Serialize(new { enabled = true, relayUrl = "http://localhost:8787" }));
        Assert.IsTrue(P2PConfig.Load(path).TryGetRelayUri(out var custom));
        Assert.AreEqual(new Uri("http://localhost:8787"), custom);
    }
}
