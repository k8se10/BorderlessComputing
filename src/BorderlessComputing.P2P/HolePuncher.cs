// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace BorderlessComputing.P2P;

/// <summary>
/// Simultaneous UDP hole punching. Both peers fire small authenticated probes at every address the other might
/// have. Each probe that gets through is acknowledged, which proves the path works both ways. Packets without a
/// valid tag (wrong pairing key or session) are ignored.
/// </summary>
internal sealed class HolePuncher : IDisposable
{
    private const byte Probe = 1;
    private const byte Ack = 2;
    private static readonly byte[] Magic = "BCP1"u8.ToArray();
    private const int TagSize = 16;

    private readonly PunchSocket socket;
    private readonly byte[] key;
    private readonly byte[] session;
    private readonly List<IPEndPoint> targets;
    private readonly ConcurrentDictionary<IPEndPoint, DateTime> confirmed = new();
    private readonly ConcurrentDictionary<IPEndPoint, DateTime> heardFrom = new();
    private readonly TaskCompletionSource firstConfirmed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource stop = new();

    public HolePuncher(PunchSocket socket, byte[] key, string session, List<IPEndPoint> targets)
    {
        this.socket = socket;
        this.key = key;
        this.session = SHA256.HashData(Encoding.UTF8.GetBytes(session))[..16];
        this.targets = targets;
        socket.DatagramReceived += OnDatagram;
        _ = Task.Run(SendLoop);
    }

    public IReadOnlyCollection<IPEndPoint> Confirmed => confirmed.Keys.ToArray();

    /// <summary>Waits for the first working path, then a short grace period so a better (e.g. LAN) path can win.</summary>
    public async Task<IPEndPoint?> WaitForBestAsync(Func<IPEndPoint, int> rank, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await firstConfirmed.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }

        await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        return confirmed.Keys.OrderBy(rank).FirstOrDefault();
    }

    public void Dispose()
    {
        stop.Cancel();
        socket.DatagramReceived -= OnDatagram;
    }

    internal static byte[] BuildPacket(byte[] key, byte[] session, byte type)
    {
        var packet = new byte[Magic.Length + 1 + session.Length + TagSize];
        Magic.CopyTo(packet, 0);
        packet[Magic.Length] = type;
        session.CopyTo(packet, Magic.Length + 1);
        Tag(key, packet.AsSpan(0, Magic.Length + 1 + session.Length)).CopyTo(packet, Magic.Length + 1 + session.Length);
        return packet;
    }

    internal static bool TryReadPacket(byte[] key, byte[] session, ReadOnlySpan<byte> packet, out byte type)
    {
        type = 0;
        int bodyLength = Magic.Length + 1 + session.Length;
        if (packet.Length != bodyLength + TagSize || !packet[..Magic.Length].SequenceEqual(Magic) || !packet.Slice(Magic.Length + 1, session.Length).SequenceEqual(session))
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(packet[bodyLength..], Tag(key, packet[..bodyLength])))
        {
            return false;
        }

        type = packet[Magic.Length];
        return type is Probe or Ack;
    }

    private static byte[] Tag(byte[] key, ReadOnlySpan<byte> body)
    {
        Span<byte> mac = stackalloc byte[32];
        HMACSHA256.HashData(key, body, mac);
        return mac[..TagSize].ToArray();
    }

    private void OnDatagram(IPEndPoint from, byte[] data)
    {
        if (!TryReadPacket(key, session, data, out byte type))
        {
            return;
        }

        if (type == Probe)
        {
            heardFrom[from] = DateTime.UtcNow;
            socket.SendTo(from, BuildPacket(key, session, Ack));
        }
        else if (confirmed.TryAdd(from, DateTime.UtcNow))
        {
            P2PLog.Info($"Hole punch confirmed a path ({(from.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? "IPv6" : "IPv4")}).");
            firstConfirmed.TrySetResult();
        }
    }

    private async Task SendLoop()
    {
        byte[] probe = BuildPacket(key, session, Probe);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!stop.IsCancellationRequested && DateTime.UtcNow < deadline)
        {
            foreach (var target in targets)
            {
                socket.SendTo(target, probe);
            }

            // Answer back along paths the peer found that we didn't know about (e.g. its symmetric-NAT port).
            foreach (var learned in heardFrom.Keys)
            {
                if (!targets.Contains(learned))
                {
                    socket.SendTo(learned, probe);
                }
            }

            try
            {
                await Task.Delay(firstConfirmed.Task.IsCompleted ? 500 : 100, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
