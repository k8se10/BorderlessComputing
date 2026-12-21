// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace BorderlessComputing.P2P.Tests;

[TestClass]
public sealed class IntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task PunchThenQuicCarriesBytesOverLoopback()
    {
        if (!PeerLink.IsSupported)
        {
            Assert.Inconclusive("QUIC is not supported on this machine.");
        }

        var ct = TestContext.CancellationToken;
        byte[] key = RandomNumberGenerator.GetBytes(32);
        var a = new PunchSocket();
        var b = new PunchSocket();
        var aAddresses = new PeerAddresses([new Candidate(CandidateType.Host, $"127.0.0.1:{a.LocalPort}")], new NatInfo(false, true, null, 0));
        var bAddresses = new PeerAddresses([new Candidate(CandidateType.Host, $"127.0.0.1:{b.LocalPort}")], new NatInfo(false, true, null, 0));

        IPEndPoint chosen;
        using (var punchA = new HolePuncher(a, key, "session-1", CandidateGatherer.PunchTargets(bAddresses)))
        using (var punchB = new HolePuncher(b, key, "session-1", CandidateGatherer.PunchTargets(aAddresses)))
        {
            chosen = await punchA.WaitForBestAsync(ep => CandidateGatherer.Rank(ep, bAddresses), TimeSpan.FromSeconds(5), ct) ?? throw new AssertFailedException("no path");
        }

        int aPort = a.LocalPort;
        int bPort = b.LocalPort;
        a.Dispose();
        b.Dispose();
        Assert.AreEqual(bPort, chosen.Port);

        var dir = Path.Combine(Path.GetTempPath(), "bc-p2p-test-" + Guid.NewGuid().ToString("N"));
        using var certificate = PeerCertificate.LoadOrCreate(Path.Combine(dir, "id.pfx"));
        var acceptTask = PeerLink.AcceptAsync(new IPEndPoint(IPAddress.IPv6Any, bPort), certificate, TimeSpan.FromSeconds(10), ct);
        await using var client = await PeerLink.ConnectAsync(new IPEndPoint(IPAddress.Any, aPort), chosen, PeerLink.CertificateHash(certificate.RawData), ct);
        await using var server = await acceptTask;

        var received = new TaskCompletionSource<(TunnelChannel, byte[])>();
        server.StartAccepting(async (channel, stream) =>
        {
            var buffer = new byte[5];
            await stream.ReadExactlyAsync(buffer, ct);
            await stream.WriteAsync(buffer, ct);
            received.TrySetResult((channel, buffer));
        });

        await using var outbound = await client.OpenChannelAsync(TunnelChannel.Clipboard, ct);
        await outbound.WriteAsync("hello"u8.ToArray(), ct);
        var echo = new byte[5];
        await outbound.ReadExactlyAsync(echo, ct);

        var (gotChannel, gotBytes) = await received.Task.WaitAsync(ct);
        Assert.AreEqual(TunnelChannel.Clipboard, gotChannel);
        CollectionAssert.AreEqual("hello"u8.ToArray(), gotBytes);
        CollectionAssert.AreEqual("hello"u8.ToArray(), echo);
    }

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task QuicRejectsAnUnpinnedCertificate()
    {
        if (!PeerLink.IsSupported)
        {
            Assert.Inconclusive("QUIC is not supported on this machine.");
        }

        var ct = TestContext.CancellationToken;
        var dir = Path.Combine(Path.GetTempPath(), "bc-p2p-test-" + Guid.NewGuid().ToString("N"));
        using var certificate = PeerCertificate.LoadOrCreate(Path.Combine(dir, "id.pfx"));
        int port = FreeUdpPort();
        var acceptTask = PeerLink.AcceptAsync(new IPEndPoint(IPAddress.IPv6Any, port), certificate, TimeSpan.FromSeconds(5), ct);
        string wrongHash = Convert.ToHexString(new byte[32]);

        await Assert.ThrowsExactlyAsync<System.Security.Authentication.AuthenticationException>(
            async () => await PeerLink.ConnectAsync(new IPEndPoint(IPAddress.Any, 0), new IPEndPoint(IPAddress.Loopback, port), wrongHash, ct));
        try
        {
            await acceptTask;
        }
        catch (Exception)
        {
            // The server side fails or times out too. Either is fine.
        }
    }

    /// <summary>
    /// Full path through a running relay (set BC_TEST_RELAY_URL, e.g. to a local "cf dev" Worker):
    /// two managers find each other, punch, bring up QUIC, and an MWB-style client socket reaches a server port
    /// on the other side through the tunnel.
    /// </summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task TwoManagersConnectThroughRelayAndTunnelASocket()
    {
        string? relay = Environment.GetEnvironmentVariable("BC_TEST_RELAY_URL");
        if (string.IsNullOrEmpty(relay) || !PeerLink.IsSupported)
        {
            Assert.Inconclusive("Set BC_TEST_RELAY_URL to a running relay to run this test.");
        }

        var ct = TestContext.CancellationToken;
        var log = new List<string>();
        P2PLog.Sink = line =>
        {
            lock (log)
            {
                log.Add(line);
            }
        };

        // The "MWB message port" on side B: an echo server.
        var echoServer = new TcpListener(IPAddress.Loopback, 0);
        echoServer.Start();
        int bMessagePort = ((IPEndPoint)echoServer.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            using var s = await echoServer.AcceptSocketAsync(ct);
            var buffer = new byte[64];
            int n = await s.ReceiveAsync(buffer, SocketFlags.None, ct);
            await s.SendAsync(buffer.AsMemory(0, n), SocketFlags.None, ct);
        }, ct);

        string pairingKey = "test-pairing-key-" + Guid.NewGuid().ToString("N");
        var connected = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        TunnelOptions Options(string name, int messagePort, Action<string>? onPeer) => new()
        {
            RelayUrl = new Uri(relay!),
            PairingKey = pairingKey,
            MachineName = name,
            MessagePort = messagePort,
            ClipboardPort = messagePort - 1,
            DataDirectory = Path.Combine(Path.GetTempPath(), "bc-p2p-test-" + Guid.NewGuid().ToString("N")),
            PeerConnected = onPeer,
        };

        await using var a = new TunnelManager(Options("PC-A", 15101, name => connected.TrySetResult(name)));
        await using var b = new TunnelManager(Options("PC-B", bMessagePort, null));
        a.Start();
        b.Start();

        string peerName = await connected.Task.WaitAsync(TimeSpan.FromSeconds(40), ct);
        IPAddress? bAddress = null;
        for (int i = 0; i < 50 && !(a.TryGetTunnelAddress("PC-B", out bAddress) || b.TryGetTunnelAddress("PC-A", out _)); i++)
        {
            await Task.Delay(100, ct);
        }

        // Whichever side initiated, side A dials B's message port through the tunnel.
        if (bAddress == null)
        {
            Assert.IsTrue(a.TryGetTunnelAddress("PC-B", out bAddress), "A should see a live link to B. Log:\n" + string.Join('\n', log));
        }

        using var mwbSocket = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp) { DualMode = true };
        a.ConnectThroughTunnel(mwbSocket, bAddress!, 15101);
        await mwbSocket.SendAsync("ping-through-tunnel"u8.ToArray(), SocketFlags.None, ct);
        var reply = new byte[64];
        int got = await mwbSocket.ReceiveAsync(reply, SocketFlags.None, ct);

        Assert.AreEqual("ping-through-tunnel", System.Text.Encoding.ASCII.GetString(reply, 0, got));
        TestContext.WriteLine($"Linked to {peerName}. Log:\n" + string.Join('\n', log));
    }

    private static int FreeUdpPort()
    {
        using var s = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp) { DualMode = true };
        s.Bind(new IPEndPoint(IPAddress.IPv6Any, 0));
        return ((IPEndPoint)s.LocalEndPoint!).Port;
    }
}
