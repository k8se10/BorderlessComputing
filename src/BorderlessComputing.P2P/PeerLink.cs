// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Net.Quic;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace BorderlessComputing.P2P;

/// <summary>Which MWB connection a tunnel stream carries. The first byte of every stream.</summary>
internal enum TunnelChannel : byte
{
    Message = 1,
    Clipboard = 2,
}

/// <summary>
/// One QUIC connection to a peer, over the path the hole puncher opened. Each MWB TCP connection becomes one QUIC
/// stream. QUIC gives reliability, congestion control, keep-alives and fast dead-link detection. Its TLS is pinned
/// to the certificate hash the peer sent in its authenticated answer. MWB's own pairing-key encryption still runs
/// inside each stream, so the data stays end-to-end authenticated by the pairing key either way.
/// </summary>
internal sealed class PeerLink : IAsyncDisposable
{
    public static readonly SslApplicationProtocol Alpn = new("bc-tunnel/1");
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(2);
    private readonly QuicConnection connection;
    private readonly CancellationTokenSource closed = new();
    private Action<TunnelChannel, QuicStream>? onStream;
    private int disposed;
    private int started;

    private PeerLink(QuicConnection connection, IPEndPoint remote)
    {
        this.connection = connection;
        Remote = remote;
    }

    public static bool IsSupported => QuicConnection.IsSupported && QuicListener.IsSupported;

    public IPEndPoint Remote { get; }

    /// <summary>Plain-language description of the path, for the UI.</summary>
    public string PathDescription => IsPrivate(Remote.Address) ? "Same network" : "Direct over the internet";

    private static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal)
        {
            return true;
        }

        byte[] b = address.GetAddressBytes();
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || (b[0] == 169 && b[1] == 254));
    }

    public bool IsAlive => !closed.IsCancellationRequested;

    /// <summary>Raised once, when the connection dies (idle timeout, peer closed, network gone).</summary>
    public event Action<PeerLink>? Closed;

    public static async Task<PeerLink> ConnectAsync(IPEndPoint local, IPEndPoint remote, string expectedCertificateHash, CancellationToken cancellationToken)
    {
        var options = new QuicClientConnectionOptions
        {
            RemoteEndPoint = remote,
            LocalEndPoint = local,
            DefaultStreamErrorCode = 1,
            DefaultCloseErrorCode = 0,
            IdleTimeout = IdleTimeout,
            KeepAliveInterval = KeepAlive,
            HandshakeTimeout = TimeSpan.FromSeconds(6),
            MaxInboundBidirectionalStreams = 16,
            MaxInboundUnidirectionalStreams = 0,
            ClientAuthenticationOptions = new SslClientAuthenticationOptions
            {
                ApplicationProtocols = [Alpn],
                TargetHost = "borderless-computing-peer",
                RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                    certificate != null && CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(CertificateHash(certificate.GetRawCertData())),
                        Convert.FromHexString(expectedCertificateHash)),
            },
        };
        var connection = await QuicConnection.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        return new PeerLink(connection, remote);
    }

    public static async Task<PeerLink> AcceptAsync(IPEndPoint local, X509Certificate2 certificate, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var listenerOptions = new QuicListenerOptions
        {
            ListenEndPoint = local,
            ApplicationProtocols = [Alpn],
            ListenBacklog = 1,
            ConnectionOptionsCallback = (_, _, _) => ValueTask.FromResult(new QuicServerConnectionOptions
            {
                DefaultStreamErrorCode = 1,
                DefaultCloseErrorCode = 0,
                IdleTimeout = IdleTimeout,
                KeepAliveInterval = KeepAlive,
                HandshakeTimeout = TimeSpan.FromSeconds(6),
                MaxInboundBidirectionalStreams = 16,
                MaxInboundUnidirectionalStreams = 0,
                ServerAuthenticationOptions = new SslServerAuthenticationOptions
                {
                    ApplicationProtocols = [Alpn],
                    ServerCertificate = certificate,
                },
            }),
        };

        await using var listener = await QuicListener.ListenAsync(listenerOptions, cancellationToken).ConfigureAwait(false);
        using var accept = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        accept.CancelAfter(timeout);
        var connection = await listener.AcceptConnectionAsync(accept.Token).ConfigureAwait(false);
        return new PeerLink(connection, PunchSocket.Normalize(connection.RemoteEndPoint));
    }

    /// <summary>
    /// Starts accepting the peer's streams. Called once the owner is ready to handle them, so a stream opened
    /// the instant the link comes up is never dropped. Streams that arrive earlier wait in QUIC's queue.
    /// </summary>
    public void StartAccepting(Action<TunnelChannel, QuicStream> handler)
    {
        if (Interlocked.Exchange(ref started, 1) != 0)
        {
            throw new InvalidOperationException("Already accepting.");
        }

        onStream = handler;
        _ = Task.Run(AcceptLoop);
    }

    public async Task<QuicStream> OpenChannelAsync(TunnelChannel channel, CancellationToken cancellationToken)
    {
        var stream = await connection.OpenOutboundStreamAsync(QuicStreamType.Bidirectional, cancellationToken).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(new[] { (byte)channel }, cancellationToken).ConfigureAwait(false);
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        MarkClosed();
        try
        {
            await connection.CloseAsync(0).ConfigureAwait(false);
        }
        catch (Exception e) when (e is QuicException or ObjectDisposedException)
        {
        }

        await connection.DisposeAsync().ConfigureAwait(false);
    }

    internal static string CertificateHash(byte[] rawCertificate) => Convert.ToHexString(SHA256.HashData(rawCertificate));

    private async Task AcceptLoop()
    {
        try
        {
            while (true)
            {
                var stream = await connection.AcceptInboundStreamAsync(closed.Token).ConfigureAwait(false);
                _ = Task.Run(async () =>
                {
                    var header = new byte[1];
                    try
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        await stream.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
                        if (header[0] is (byte)TunnelChannel.Message or (byte)TunnelChannel.Clipboard && onStream != null)
                        {
                            onStream((TunnelChannel)header[0], stream);
                            return;
                        }
                    }
                    catch (Exception e) when (e is QuicException or OperationCanceledException or EndOfStreamException)
                    {
                    }

                    await stream.DisposeAsync().ConfigureAwait(false);
                });
            }
        }
        catch (Exception e) when (e is QuicException or OperationCanceledException or ObjectDisposedException)
        {
            P2PLog.Info($"Peer link closed: {(e is QuicException q ? q.QuicError.ToString() : e.GetType().Name)}.");
        }
        finally
        {
            MarkClosed();
        }
    }

    private void MarkClosed()
    {
        if (!closed.IsCancellationRequested)
        {
            closed.Cancel();
            Closed?.Invoke(this);
        }
    }
}

/// <summary>A self-signed certificate per device, stored locally. Its hash is pinned per connection via signalling.</summary>
internal static class PeerCertificate
{
    public static X509Certificate2 LoadOrCreate(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var existing = X509CertificateLoader.LoadPkcs12FromFile(path, null);
                if (existing.NotAfter > DateTime.Now.AddDays(30) && existing.HasPrivateKey)
                {
                    return existing;
                }
            }
        }
        catch (CryptographicException)
        {
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=borderless-computing-peer", key, HashAlgorithmName.SHA256);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(2));
        byte[] pfx = created.Export(X509ContentType.Pfx);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, pfx);

        // SChannel (used by QUIC on Windows) needs a key loaded from PKCS#12, not an in-memory ephemeral one.
        return X509CertificateLoader.LoadPkcs12(pfx, null);
    }
}
