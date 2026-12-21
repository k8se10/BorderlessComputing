// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Net.Sockets;

namespace BorderlessComputing.P2P;

/// <summary>
/// The small surface MWB's code calls. Peers reached over the internet get a private loopback "tunnel address"
/// (127.77.x.y). MWB dials that address like any other IP, and <see cref="Connect"/> routes it into the P2P link.
/// </summary>
public static class PeerTunnel
{
    private static readonly Lock Gate = new();
    private static TunnelManager? current;
    private static string? currentSignature;

    public static bool IsRunning => Volatile.Read(ref current) != null;

    /// <summary>Starts, restarts (if settings changed) or leaves running the P2P transport.</summary>
    public static void Start(TunnelOptions options)
    {
        string signature = string.Join('|', options.RelayUrl, options.PairingKey.GetHashCode(StringComparison.Ordinal), options.MachineName, options.MessagePort, options.ClipboardPort);
        TunnelManager? old;
        lock (Gate)
        {
            if (current != null && currentSignature == signature)
            {
                return;
            }

            old = current;
            current = null;
        }

        old?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));

        TunnelManager manager;
        try
        {
            manager = new TunnelManager(options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            P2PLog.Info($"P2P transport could not start: {e.GetType().Name}.");
            ReportProblem($"The internet connection couldn't start ({e.GetType().Name}). Check the log in About.");
            return;
        }

        ReportProblem(null);

        lock (Gate)
        {
            current = manager;
            currentSignature = signature;
        }

        manager.Start();
        P2PLog.Info("P2P transport started.");
    }

    public static void Stop()
    {
        TunnelManager? old;
        lock (Gate)
        {
            old = current;
            current = null;
            currentSignature = null;
        }

        old?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
    }

    public static TunnelStatus GetStatus() => Volatile.Read(ref current)?.GetStatus() ?? TunnelStatus.Off with { Problem = startProblem };

    private static string? startProblem;

    /// <summary>Records why the transport isn't running (shown in the UI), or clears it.</summary>
    public static void ReportProblem(string? problem) => Volatile.Write(ref startProblem, problem);

    public static bool IsTunnelAddress(IPAddress? address)
    {
        if (address == null)
        {
            return false;
        }

        // Dual-stack listeners (like MWB's) report IPv4 peers as IPv4-mapped IPv6 (::ffff:127.77.x.y).
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is [127, 77, _, _];
    }

    /// <summary>The tunnel address for a peer with a live direct link, by MWB machine name.</summary>
    public static bool TryGetTunnelAddress(string machineName, out IPAddress? address)
    {
        address = null;
        return Volatile.Read(ref current)?.TryGetTunnelAddress(machineName, out address) == true;
    }

    /// <summary>
    /// Connects an MWB socket. Tunnel addresses go through the P2P link, everything else is a normal connect.
    /// Throws <see cref="SocketException"/> on failure, like <see cref="Socket.Connect(IPAddress, int)"/>.
    /// </summary>
    public static void Connect(Socket socket, IPAddress address, int port)
    {
        if (!IsTunnelAddress(address))
        {
            socket.Connect(address, port);
            return;
        }

        var manager = Volatile.Read(ref current) ?? throw new SocketException((int)SocketError.ConnectionRefused);
        manager.ConnectThroughTunnel(socket, address, port);
    }
}
