// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace BorderlessComputing.P2P;

/// <summary>
/// The UDP socket used before QUIC takes over: STUN queries and hole punching. QUIC later binds the same local
/// port, so the NAT mapping and filter state opened here carry over to the real connection.
/// </summary>
internal sealed class PunchSocket : IDisposable
{
    private const int SioUdpConnReset = unchecked((int)0x9800000C);
    private readonly Socket socket;
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<IPEndPoint>> stunWaiters = new();

    public PunchSocket(int port = 0)
    {
        try
        {
            socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp) { DualMode = true };
            socket.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
            SupportsIPv6 = true;
        }
        catch (SocketException)
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
        }

        if (OperatingSystem.IsWindows())
        {
            // Stop ICMP "port unreachable" from a not-yet-open peer surfacing as WSAECONNRESET and killing receives.
            socket.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
        }

        LocalPort = ((IPEndPoint)socket.LocalEndPoint!).Port;
        _ = Task.Run(ReceiveLoop);
    }

    public int LocalPort { get; }

    public bool SupportsIPv6 { get; }

    /// <summary>Raised for every non-STUN datagram (hole-punch packets).</summary>
    public event Action<IPEndPoint, byte[]>? DatagramReceived;

    public void SendTo(IPEndPoint target, ReadOnlySpan<byte> data)
    {
        if (stop.IsCancellationRequested)
        {
            return;
        }

        try
        {
            EndPoint destination = SupportsIPv6 && target.AddressFamily == AddressFamily.InterNetwork
                ? new IPEndPoint(target.Address.MapToIPv6(), target.Port)
                : target;
            if (!SupportsIPv6 && target.AddressFamily == AddressFamily.InterNetworkV6)
            {
                return;
            }

            socket.SendTo(data, SocketFlags.None, destination);
        }
        catch (SocketException)
        {
            // Unreachable families or transient errors are expected while punching.
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public async Task<IPEndPoint?> QueryStunAsync(IPEndPoint server, TimeSpan timeout, CancellationToken cancellationToken)
    {
        byte[] request = Stun.BuildBindingRequest(out byte[] transactionId);
        string key = Convert.ToHexString(transactionId);
        var waiter = new TaskCompletionSource<IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
        stunWaiters[key] = waiter;
        try
        {
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stop.Token);
            timeoutSource.CancelAfter(timeout);
            for (int attempt = 0; attempt < 3 && !waiter.Task.IsCompleted; attempt++)
            {
                SendTo(server, request);
                try
                {
                    return await waiter.Task.WaitAsync(timeout / 3, timeoutSource.Token).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            stunWaiters.TryRemove(key, out _);
        }

        return null;
    }

    public void Dispose()
    {
        stop.Cancel();
        socket.Dispose();
    }

    internal static IPEndPoint Normalize(IPEndPoint endpoint) =>
        endpoint.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(endpoint.Address.MapToIPv4(), endpoint.Port) : endpoint;

    private async Task ReceiveLoop()
    {
        var buffer = new byte[2048];
        EndPoint any = SupportsIPv6 ? new IPEndPoint(IPAddress.IPv6Any, 0) : new IPEndPoint(IPAddress.Any, 0);
        while (!stop.IsCancellationRequested)
        {
            SocketReceiveFromResult result;
            try
            {
                result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, any, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            var from = Normalize((IPEndPoint)result.RemoteEndPoint);
            var data = buffer.AsSpan(0, result.ReceivedBytes);
            if (Stun.TryGetTransactionId(data, out var transactionId))
            {
                if (stunWaiters.TryGetValue(Convert.ToHexString(transactionId), out var waiter)
                    && Stun.TryParseBindingResponse(data, transactionId, out var mapped) && mapped != null)
                {
                    waiter.TrySetResult(Normalize(mapped));
                }

                continue;
            }

            DatagramReceived?.Invoke(from, data.ToArray());
        }
    }
}
