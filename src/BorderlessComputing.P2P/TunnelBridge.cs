// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Net.Quic;
using System.Net.Sockets;

namespace BorderlessComputing.P2P;

/// <summary>
/// Joins a QUIC stream to an ordinary local TCP socket, so MWB's unchanged socket code (handshake, encryption,
/// duplicate handling, clipboard) runs over the P2P link exactly as it does over the LAN.
/// </summary>
internal static class TunnelBridge
{
    /// <summary>Outbound: connect MWB's own client socket to a one-shot loopback listener and pump it into the stream.</summary>
    public static void ConnectClientSocket(Socket mwbSocket, QuicStream stream)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(1);
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            mwbSocket.Connect(new IPEndPoint(IPAddress.Loopback, port));
            int expectedPort = ((IPEndPoint)mwbSocket.LocalEndPoint!).Port;

            var acceptTask = listener.AcceptSocketAsync();
            if (!acceptTask.Wait(TimeSpan.FromSeconds(5)))
            {
                throw new SocketException((int)SocketError.TimedOut);
            }

            Socket accepted = acceptTask.Result;

            // Only our own socket may take this end of the bridge.
            if (((IPEndPoint)accepted.RemoteEndPoint!).Port != expectedPort)
            {
                accepted.Dispose();
                throw new SocketException((int)SocketError.ConnectionRefused);
            }

            accepted.NoDelay = true;
            _ = PumpAsync(accepted, stream);
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Inbound: the peer opened a stream to one of our MWB ports. Connect to it locally and pump.</summary>
    public static async Task AcceptInboundAsync(QuicStream stream, int localPort, IPAddress sourceAddress)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            try
            {
                // Bind to the peer's tunnel address so MWB sees a distinct, recognisable remote address.
                socket.Bind(new IPEndPoint(sourceAddress, 0));
            }
            catch (SocketException)
            {
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, localPort), timeout.Token).ConfigureAwait(false);
        }
        catch
        {
            socket.Dispose();
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        await PumpAsync(socket, stream).ConfigureAwait(false);
    }

    private static async Task PumpAsync(Socket socket, QuicStream stream)
    {
        var network = new NetworkStream(socket, ownsSocket: true);
        try
        {
            var toPeer = Task.Run(async () =>
            {
                await network.CopyToAsync(stream, 16 * 1024).ConfigureAwait(false);
                stream.CompleteWrites();
            });
            var fromPeer = Task.Run(async () =>
            {
                await stream.CopyToAsync(network, 16 * 1024).ConfigureAwait(false);
                socket.Shutdown(SocketShutdown.Send);
            });

            // When either direction fails, tear both down so MWB sees a closed socket and releases held input.
            var first = await Task.WhenAny(toPeer, fromPeer).ConfigureAwait(false);
            if (first.IsFaulted)
            {
                return;
            }

            await Task.WhenAll(toPeer, fromPeer).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException or QuicException or ObjectDisposedException or OperationCanceledException)
        {
        }
        finally
        {
            await network.DisposeAsync().ConfigureAwait(false);
            stream.Abort(QuicAbortDirection.Both, 0);
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }
}
