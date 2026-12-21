// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Quic;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Channels;

namespace BorderlessComputing.P2P;

public sealed class TunnelOptions
{
    public required Uri RelayUrl { get; init; }

    public required string PairingKey { get; init; }

    /// <summary>This machine's MWB name. Peers match it against their machine matrix.</summary>
    public required string MachineName { get; init; }

    /// <summary>MWB's message port (TcpPort + 1).</summary>
    public required int MessagePort { get; init; }

    /// <summary>MWB's clipboard port (TcpPort).</summary>
    public required int ClipboardPort { get; init; }

    /// <summary>Where the device ID and certificate are kept.</summary>
    public required string DataDirectory { get; init; }

    /// <summary>Called (on a worker thread) when a link to a peer comes up, with the peer's machine name.</summary>
    public Action<string>? PeerConnected { get; init; }
}

internal sealed class PeerState
{
    public PeerState(string id, string name, IPAddress tunnelAddress)
    {
        Id = id;
        Name = name;
        TunnelAddress = tunnelAddress;
    }

    public string Id { get; }

    public string Name { get; set; }

    public IPAddress TunnelAddress { get; }

    public bool Present { get; set; }

    public PeerLink? Link { get; set; }

    public PeerSession? Session { get; set; }

    public int Failures { get; set; }

    public DateTime NextAttempt { get; set; }

    public object Gate { get; } = new();
}

internal sealed class PeerSession : IDisposable
{
    public PeerSession(string id, bool initiator)
    {
        Id = id;
        Initiator = initiator;
    }

    public string Id { get; }

    public bool Initiator { get; }

    public Channel<SignalEnvelope> Inbox { get; } = Channel.CreateUnbounded<SignalEnvelope>();

    public CancellationTokenSource Cancel { get; } = new();

    public void Dispose()
    {
        Cancel.Cancel();
        Inbox.Writer.TryComplete();
    }
}

/// <summary>
/// Runs the P2P side of Borderless Computing: stays registered with the rendezvous relay, and for each paired peer
/// keeps one direct QUIC link up. Setup per link: authenticated offer/answer through the relay, simultaneous hole
/// punching (with port prediction for symmetric NATs), then a QUIC handshake over the opened path.
/// Once a link is up it no longer needs the relay at all.
/// </summary>
internal sealed class TunnelManager : IAsyncDisposable
{
    private const string Offer = "offer";
    private const string Answer = "answer";
    private const string Ready = "ready";
    private const string Listening = "listening";
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(10);

    private readonly TunnelOptions options;
    private readonly PairingSecrets secrets;
    private readonly string deviceId;
    private readonly X509Certificate2 certificate;
    private readonly string certificateHash;
    private readonly RelayClient relay;
    private readonly ConcurrentDictionary<string, PeerState> peers = new();
    private readonly ReplayGuard replay = new();
    private readonly Timer scheduler;
    private int nextTunnelHost;
    private int disposed;
    private NatInfo? lastNat;

    public TunnelManager(TunnelOptions options)
    {
        this.options = options;
        secrets = PairingSecrets.FromPairingKey(options.PairingKey);
        deviceId = DeviceIdentity.LoadOrCreate(Path.Combine(options.DataDirectory, "device-id"));
        certificate = PeerCertificate.LoadOrCreate(Path.Combine(options.DataDirectory, "p2p-identity.pfx"));
        certificateHash = PeerLink.CertificateHash(certificate.RawData);

        relay = new RelayClient(options.RelayUrl, secrets.RoomId, deviceId, options.MachineName);
        relay.Welcome += (_, list) =>
        {
            foreach (var p in list)
            {
                SeePeer(p);
            }
        };
        relay.PeerJoined += SeePeer;
        relay.PeerLeft += id =>
        {
            if (peers.TryGetValue(id, out var peer))
            {
                peer.Present = false;
            }
        };
        relay.SignalReceived += OnSignal;
        scheduler = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
    }

    public string DeviceId => deviceId;

    public TunnelStatus GetStatus()
    {
        var peerList = peers.Values
            .Select(p =>
            {
                var link = p.Link;
                bool linked = link?.IsAlive == true;
                string path = linked ? link!.PathDescription : p.Present ? (p.Session != null ? "Finding a path" : p.Failures > 0 ? "No direct path yet, retrying" : "Waiting") : "Offline";
                return new TunnelPeerStatus(p.Name, linked, path);
            })
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new TunnelStatus(true, relay.IsConnected, unsupported ? "Direct links aren't available on this PC." : DescribeNat(lastNat), peerList)
        {
            Problem = unsupported ? "Direct links need Windows 11. This PC's version of Windows doesn't support them (QUIC)." : null,
        };
    }

    private static string DescribeNat(NatInfo? nat) => nat switch
    {
        null => "Not checked yet.",
        { Known: false, Mapped: null } => "Couldn't reach the address checker. Only local links are possible.",
        { Known: false } => "Behind a router. Direct links usually work.",
        { MappingIndependent: true } => "Friendly NAT. Direct links should work almost everywhere.",
        _ => "Strict NAT (common on mobile hotspots and some ISPs). Direct links work toward most home networks.",
    };

    public void Start()
    {
        if (!PeerLink.IsSupported)
        {
            P2PLog.Info("QUIC is not available on this system (needs Windows 11 or Windows Server 2022). P2P is off.");
            unsupported = true;
            return;
        }

        relay.Start();
    }

    private bool unsupported;

    public bool TryGetTunnelAddress(string machineName, out IPAddress? address)
    {
        var peer = peers.Values.FirstOrDefault(p => p.Link?.IsAlive == true && string.Equals(p.Name, machineName, StringComparison.OrdinalIgnoreCase));
        address = peer?.TunnelAddress;
        return address != null;
    }

    public void ConnectThroughTunnel(Socket mwbSocket, IPAddress tunnelAddress, int port)
    {
        var peer = peers.Values.FirstOrDefault(p => p.TunnelAddress.Equals(tunnelAddress));
        var link = peer?.Link;
        if (link?.IsAlive != true)
        {
            throw new SocketException((int)SocketError.ConnectionRefused);
        }

        TunnelChannel channel = port == options.MessagePort ? TunnelChannel.Message
            : port == options.ClipboardPort ? TunnelChannel.Clipboard
            : throw new SocketException((int)SocketError.ConnectionRefused);

        QuicStream stream;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            stream = link.OpenChannelAsync(channel, timeout.Token).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is QuicException or OperationCanceledException or ObjectDisposedException)
        {
            throw new SocketException((int)SocketError.ConnectionRefused);
        }

        try
        {
            TunnelBridge.ConnectClientSocket(mwbSocket, stream);
        }
        catch
        {
            stream.Abort(QuicAbortDirection.Both, 0);
            stream.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        await scheduler.DisposeAsync().ConfigureAwait(false);
        await relay.DisposeAsync().ConfigureAwait(false);
        foreach (var peer in peers.Values)
        {
            PeerLink? link;
            lock (peer.Gate)
            {
                peer.Session?.Dispose();
                peer.Session = null;
                link = peer.Link;
                peer.Link = null;
            }

            if (link != null)
            {
                await link.DisposeAsync().ConfigureAwait(false);
            }
        }

        certificate.Dispose();
    }

    private bool IsInitiatorFor(string peerId) => string.CompareOrdinal(deviceId, peerId) < 0;

    private void SeePeer(RelayPeer seen)
    {
        if (seen.Id == deviceId || !DeviceIdentity.IsValid(seen.Id))
        {
            return;
        }

        var peer = peers.GetOrAdd(seen.Id, id => new PeerState(id, seen.Name, NextTunnelAddress()));
        peer.Name = seen.Name;
        peer.Present = true;
        lock (peer.Gate)
        {
            // A peer that reappears gets an immediate attempt rather than waiting out a long backoff.
            peer.NextAttempt = DateTime.UtcNow;
        }

        MaybeStart(peer);
    }

    private IPAddress NextTunnelAddress()
    {
        int n = Interlocked.Increment(ref nextTunnelHost);
        return new IPAddress(new byte[] { 127, 77, (byte)(n >> 8), (byte)(n & 0xFF) });
    }

    private void Tick()
    {
        foreach (var peer in peers.Values)
        {
            MaybeStart(peer);
        }
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        P2PLog.Info("Network addresses changed. Reconnecting to the relay.");
        relay.Reconnect();
    }

    private void MaybeStart(PeerState peer)
    {
        if (Volatile.Read(ref disposed) != 0 || !peer.Present || !relay.IsConnected || !IsInitiatorFor(peer.Id))
        {
            return;
        }

        PeerSession session;
        lock (peer.Gate)
        {
            if (peer.Link?.IsAlive == true || peer.Session != null || DateTime.UtcNow < peer.NextAttempt)
            {
                return;
            }

            session = new PeerSession(DeviceIdentity.Base64Url(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)), initiator: true);
            peer.Session = session;
        }

        _ = Task.Run(() => RunSessionAsync(peer, session, offer: null));
    }

    private void OnSignal(string from, JsonElement data)
    {
        if (!peers.TryGetValue(from, out var peer))
        {
            return;
        }

        SignalEnvelope? envelope;
        try
        {
            envelope = data.Deserialize<SignalEnvelope>(P2PJson.Options);
        }
        catch (JsonException)
        {
            return;
        }

        if (envelope == null || !envelope.Verify(secrets.SignalKey, from, deviceId, replay, DateTimeOffset.UtcNow))
        {
            P2PLog.Info("Dropped a signalling message that failed authentication.");
            return;
        }

        if (envelope.Kind == Offer)
        {
            if (IsInitiatorFor(from))
            {
                return; // We initiate towards this peer. Its offers would only collide with ours.
            }

            PeerSession session;
            PeerLink? oldLink;
            lock (peer.Gate)
            {
                peer.Session?.Dispose();
                session = new PeerSession(envelope.Session, initiator: false);
                peer.Session = session;

                // A new offer means the peer considers the old link dead.
                oldLink = peer.Link;
                peer.Link = null;
            }

            if (oldLink != null)
            {
                _ = oldLink.DisposeAsync().AsTask();
            }

            _ = Task.Run(() => RunSessionAsync(peer, session, envelope));
            return;
        }

        lock (peer.Gate)
        {
            if (peer.Session?.Id == envelope.Session)
            {
                peer.Session.Inbox.Writer.TryWrite(envelope);
            }
        }
    }

    private async Task RunSessionAsync(PeerState peer, PeerSession session, SignalEnvelope? offer)
    {
        PeerLink? link = null;
        var started = DateTime.UtcNow;
        try
        {
            link = session.Initiator
                ? await InitiateAsync(peer, session).ConfigureAwait(false)
                : await RespondAsync(peer, session, offer!).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException or QuicException or SocketException or IOException or System.Security.Authentication.AuthenticationException or InvalidDataException)
        {
            P2PLog.Info($"Link setup with {peer.Name} failed after {(DateTime.UtcNow - started).TotalSeconds:0.0}s: {e.GetType().Name}.");
        }

        lock (peer.Gate)
        {
            if (peer.Session == session)
            {
                peer.Session = null;
            }

            if (link != null && !session.Cancel.IsCancellationRequested)
            {
                peer.Link = link;
                peer.Failures = 0;
            }
            else
            {
                peer.Failures++;
                peer.NextAttempt = DateTime.UtcNow.AddSeconds(Math.Min(60, 2 << Math.Min(peer.Failures, 5)));
            }
        }

        session.Dispose();
        if (link == null)
        {
            return;
        }

        if (peer.Link != link)
        {
            await link.DisposeAsync().ConfigureAwait(false);
            return;
        }

        P2PLog.Info($"Direct link to {peer.Name} is up.");
        link.Closed += closedLink =>
        {
            lock (peer.Gate)
            {
                if (peer.Link == closedLink)
                {
                    peer.Link = null;
                    peer.NextAttempt = DateTime.UtcNow.AddSeconds(1);
                }
            }

            P2PLog.Info($"Direct link to {peer.Name} went down.");
        };
        link.StartAccepting((channel, stream) =>
        {
            int port = channel == TunnelChannel.Message ? options.MessagePort : options.ClipboardPort;
            _ = TunnelBridge.AcceptInboundAsync(stream, port, peer.TunnelAddress).ContinueWith(
                t => P2PLog.Info($"Inbound tunnel stream failed: {t.Exception?.InnerException?.GetType().Name}."),
                TaskContinuationOptions.OnlyOnFaulted);
        });
        if (!link.IsAlive)
        {
            lock (peer.Gate)
            {
                if (peer.Link == link)
                {
                    peer.Link = null;
                }
            }

            return;
        }

        try
        {
            options.PeerConnected?.Invoke(peer.Name);
        }
        catch (Exception e)
        {
            P2PLog.Info($"PeerConnected callback failed: {e.GetType().Name}.");
        }
    }

    private async Task<PeerLink> InitiateAsync(PeerState peer, PeerSession session)
    {
        var ct = session.Cancel.Token;
        using var punchSocket = new PunchSocket();
        var mine = await CandidateGatherer.GatherAsync(punchSocket, ct).ConfigureAwait(false);
        lastNat = mine.Nat;
        await SendAsync(peer, session, Offer, mine).ConfigureAwait(false);

        var answerEnvelope = await ExpectAsync(session, Answer, ct).ConfigureAwait(false);
        var theirs = answerEnvelope.ReadBody<PeerAddresses>() ?? throw new InvalidDataException("Empty answer.");
        if (string.IsNullOrEmpty(theirs.CertificateHash))
        {
            throw new InvalidDataException("Answer has no certificate hash.");
        }

        IPEndPoint chosen;
        using (var puncher = new HolePuncher(punchSocket, secrets.SignalKey, session.Id, CandidateGatherer.PunchTargets(theirs)))
        {
            chosen = await puncher.WaitForBestAsync(ep => CandidateGatherer.Rank(ep, theirs), TimeSpan.FromSeconds(8), ct).ConfigureAwait(false)
                ?? throw new TimeoutException("No direct path found.");
            await SendAsync(peer, session, Ready, new { }).ConfigureAwait(false);
            await ExpectAsync(session, Listening, ct).ConfigureAwait(false);
        }

        int localPort = punchSocket.LocalPort;
        punchSocket.Dispose();

        // QUIC takes over the same local port, so the NAT state the punch opened is reused.
        var local = chosen.AddressFamily == AddressFamily.InterNetworkV6
            ? new IPEndPoint(IPAddress.IPv6Any, localPort)
            : new IPEndPoint(IPAddress.Any, localPort);
        P2PLog.Info($"Connecting QUIC to {peer.Name} over a {(CandidateGatherer.Rank(chosen, theirs) == 0 ? "LAN" : "direct internet")} path.");
        return await PeerLink.ConnectAsync(local, chosen, theirs.CertificateHash, ct).ConfigureAwait(false);
    }

    private async Task<PeerLink> RespondAsync(PeerState peer, PeerSession session, SignalEnvelope offer)
    {
        var ct = session.Cancel.Token;
        var theirs = offer.ReadBody<PeerAddresses>() ?? throw new InvalidDataException("Empty offer.");
        using var punchSocket = new PunchSocket();
        var mine = await CandidateGatherer.GatherAsync(punchSocket, ct).ConfigureAwait(false);
        lastNat = mine.Nat;
        await SendAsync(peer, session, Answer, mine with { CertificateHash = certificateHash }).ConfigureAwait(false);

        using (new HolePuncher(punchSocket, secrets.SignalKey, session.Id, CandidateGatherer.PunchTargets(theirs)))
        {
            // Keep punching and acknowledging until the initiator has found a path.
            await ExpectAsync(session, Ready, ct).ConfigureAwait(false);
        }

        int localPort = punchSocket.LocalPort;
        punchSocket.Dispose();
        var acceptTask = PeerLink.AcceptAsync(new IPEndPoint(IPAddress.IPv6Any, localPort), certificate, TimeSpan.FromSeconds(10), ct);
        await SendAsync(peer, session, Listening, new { }).ConfigureAwait(false);
        return await acceptTask.ConfigureAwait(false);
    }

    private async Task SendAsync<T>(PeerState peer, PeerSession session, string kind, T body)
    {
        var envelope = SignalEnvelope.Create(secrets.SignalKey, deviceId, peer.Id, kind, session.Id, body);
        if (!await relay.SendSignalAsync(peer.Id, envelope).ConfigureAwait(false))
        {
            throw new IOException("Relay is not connected.");
        }
    }

    private static async Task<SignalEnvelope> ExpectAsync(PeerSession session, string kind, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StepTimeout);
        while (true)
        {
            var envelope = await session.Inbox.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
            if (envelope.Kind == kind)
            {
                return envelope;
            }
        }
    }
}
