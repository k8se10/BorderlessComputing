// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using BorderlessComputing.P2P;
using Microsoft.PowerToys.Settings.UI.Library;
using MouseWithoutBorders.Core;

namespace BorderlessComputing.SimPeer;

internal static class Program
{
    private const int MwbMessagePort = 15101; // The real app's default TcpPort (15100) + 1.
    private static readonly object ConsoleLock = new();
    private static string name = "SIM-PC";
    private static ID myId;
    private static int width = 1920;
    private static int height = 1080;
    private static int mouseCount;
    private static (int X, int Y, int Flags) lastMouse;

    private static async Task<int> Main(string[] args)
    {
        var options = ParseArgs(args);
        if (options.TryGetValue("write-host-config", out _))
        {
            return WriteHostConfig(options);
        }

        if (!options.TryGetValue("relay", out string? relay) || !options.TryGetValue("key", out string? key))
        {
            Console.WriteLine("Usage: SimPeer --relay <url> --key <pairing key> [--name SIM-PC] [--width 1920 --height 1080]");
            Console.WriteLine("       SimPeer --write-host-config --relay <url> --key <pairing key>");
            return 2;
        }

        name = options.GetValueOrDefault("name", name)!;
        width = int.Parse(options.GetValueOrDefault("width", "1920")!);
        height = int.Parse(options.GetValueOrDefault("height", "1080")!);
        // Stable per name, so the real app's machine pool keeps one entry for this simulated PC across runs.
        myId = (ID)(1000 + (BitConverter.ToUInt32(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name))) % 1_000_000));
        Encryption.MyKey = key!;
        Encryption.MagicNumber = Encryption.Get24BitHash(key!);
        P2PLog.Sink = line => Log(line);

        // Stand-ins for MWB's local ports: the tunnel bridges the real app's connections to these.
        var messageServer = new TcpListener(IPAddress.Loopback, 0);
        var clipboardServer = new TcpListener(IPAddress.Loopback, 0);
        messageServer.Start();
        clipboardServer.Start();
        int messagePort = ((IPEndPoint)messageServer.LocalEndpoint).Port;
        int clipboardPort = ((IPEndPoint)clipboardServer.LocalEndpoint).Port;

        TunnelManager? manager = null;
        manager = new TunnelManager(new TunnelOptions
        {
            RelayUrl = new Uri(relay!),
            PairingKey = key!,
            MachineName = name,
            MessagePort = messagePort,
            ClipboardPort = clipboardPort,
            DataDirectory = Path.Combine(Path.GetTempPath(), "bc-simpeer", name),
            PeerConnected = peer => _ = Task.Run(() => DialLoop(manager!, peer, messagePort)),
        });

        Log($"Simulated PC '{name}' (MWB id {(uint)myId}, virtual screen {width}x{height}). Ctrl+C to quit.");
        manager.Start();

        _ = Task.Run(() => AcceptLoop(messageServer, isClipboard: false));
        _ = Task.Run(() => AcceptLoop(clipboardServer, isClipboard: true));

        var quit = new TaskCompletionSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            quit.TrySetResult();
        };
        _ = Task.Run(async () =>
        {
            while (!quit.Task.IsCompleted)
            {
                await Task.Delay(1000);
                int n = Interlocked.Exchange(ref mouseCount, 0);
                if (n > 0)
                {
                    var m = lastMouse;
                    Log($"MOUSE  {n,3} packets/s  last at ({m.X * width / 65535}, {m.Y * height / 65535}) on the virtual screen  flags 0x{m.Flags:X}");
                }
            }
        });

        await quit.Task;
        await manager.DisposeAsync();
        return 0;
    }

    /// <summary>Our side dials the real app, like MWB does for every machine in its layout.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Dialling = new(StringComparer.OrdinalIgnoreCase);

    private static async Task DialLoop(TunnelManager manager, string peer, int localMessagePort)
    {
        // One dial loop per peer, however many times its link comes back up.
        if (!Dialling.TryAdd(peer, true))
        {
            return;
        }

        try
        {
            await DialLoopCore(manager, peer, localMessagePort);
        }
        finally
        {
            Dialling.TryRemove(peer, out _);
        }
    }

    private static async Task DialLoopCore(TunnelManager manager, string peer, int localMessagePort)
    {
        while (true)
        {
            if (!manager.TryGetTunnelAddress(peer, out IPAddress? address) || address == null)
            {
                Log($"Link to {peer} is gone. Stopped dialling it.");
                return;
            }

            try
            {
                var socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp) { DualMode = true, NoDelay = true };

                // The port argument only selects the tunnel channel. Our message port maps to MWB's message channel.
                manager.ConnectThroughTunnel(socket, address, localMessagePort);
                Log($"Dialled {peer} through the tunnel (its MWB port {MwbMessagePort}).");
                await RunSession(new NetworkStream(socket, ownsSocket: true), isClient: true);
            }
            catch (Exception e) when (e is SocketException or IOException or InvalidDataException or System.Security.Cryptography.CryptographicException)
            {
                Log($"Client session with {peer} ended: {e.GetType().Name}: {e.Message}");
            }

            await Task.Delay(3000);
        }
    }

    private static async Task AcceptLoop(TcpListener server, bool isClipboard)
    {
        while (true)
        {
            var socket = await server.AcceptSocketAsync();
            if (isClipboard)
            {
                Log("Clipboard connection received (not simulated). Closing it.");
                socket.Dispose();
                continue;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await RunSession(new NetworkStream(socket, ownsSocket: true), isClient: false);
                }
                catch (Exception e) when (e is SocketException or IOException or InvalidDataException or System.Security.Cryptography.CryptographicException)
                {
                    Log($"Server session ended: {e.GetType().Name}: {e.Message}");
                }
            });
        }
    }

    private static async Task RunSession(Stream transport, bool isClient)
    {
        // MWB's own pairing-key handshake and encryption, unchanged.
        using var stream = AuthenticatedStream.Open(transport, isClient, isClipboard: false, Encryption.MyKey);
        var writeLock = new object();
        void Send(DATA package)
        {
            package.Src = myId;
            package.Id = Interlocked.Increment(ref Package.PackageID);
            byte[] bytes = package.Bytes;
            bytes[3] = (byte)((Encryption.MagicNumber >> 24) & 0xFF);
            bytes[2] = (byte)((Encryption.MagicNumber >> 16) & 0xFF);
            bytes[1] = 0;
            for (int i = 2; i < Package.PACKAGE_SIZE; i++)
            {
                bytes[1] = (byte)(bytes[1] + bytes[i]);
            }

            lock (writeLock)
            {
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        Send(new DATA { Type = PackageType.Handshake, MachineName = name });
        DATA peer = ReadFrame(stream);
        if (peer.Type != PackageType.Handshake)
        {
            throw new InvalidDataException($"Expected a handshake, got {peer.Type}.");
        }

        Log($"MWB handshake OK with '{peer.MachineName}' (id {(uint)peer.Src}) as {(isClient ? "client" : "server")}.");
        using var cts = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            // Heartbeats make the real app add this machine to its pool and layout, and keep it marked alive.
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    Send(new DATA { Type = PackageType.Heartbeat, Des = ID.ALL, MachineName = name });
                }
                catch (Exception)
                {
                    return;
                }

                await Task.Delay(2000);
            }
        });

        try
        {
            while (true)
            {
                DATA package = ReadFrame(stream);
                Handle(package, Send);
            }
        }
        finally
        {
            cts.Cancel();
        }
    }

    private static void Handle(DATA package, Action<DATA> send)
    {
        switch (package.Type)
        {
            case PackageType.Mouse when package.Des == myId || package.Des == ID.ALL:
                Interlocked.Increment(ref mouseCount);
                lastMouse = (package.Md.X, package.Md.Y, package.Md.dwFlags);
                if (package.Md.dwFlags != 0x200)
                {
                    Log($"MOUSE  button/wheel event 0x{package.Md.dwFlags:X} (wheel {package.Md.WheelDelta})");
                }

                break;
            case PackageType.Keyboard when package.Des == myId || package.Des == ID.ALL:
                bool up = (package.Kd.dwFlags & 0x80) != 0;
                Log($"KEY    vk 0x{package.Kd.wVk:X2} {(up ? "up" : "down")}");
                break;
            case PackageType.Hello:
                send(new DATA { Type = PackageType.Heartbeat, Des = ID.ALL, MachineName = name });
                break;
            case PackageType.Heartbeat or PackageType.Heartbeat_ex or PackageType.Awake or PackageType.Heartbeat_ex_l2 or PackageType.Heartbeat_ex_l3:
                break;
            case PackageType.NextMachine:
                Log($"SWITCH NextMachine received (target id {package.Md.WheelDelta}).");
                break;
            default:
                if ((package.Type & PackageType.Matrix) == PackageType.Matrix)
                {
                    Log($"LAYOUT {(uint)package.Machine1} {(uint)package.Machine2} {(uint)package.Machine3} {(uint)package.Machine4}");
                }
                else
                {
                    Log($"OTHER  {package.Type}");
                }

                break;
        }
    }

    private static DATA ReadFrame(Stream stream)
    {
        byte[] buffer = new byte[Package.PACKAGE_SIZE_EX];
        stream.ReadExactly(buffer, 0, Package.PACKAGE_SIZE);
        // Same checks as MWB's SocketStuff.ProcessReceivedDataEx: magic number and checksum live in bytes 1-3
        // and are cleared before the package type is read.
        uint magic = (uint)((buffer[3] << 24) + (buffer[2] << 16));
        if (magic != (Encryption.MagicNumber & 0xFFFF0000))
        {
            throw new InvalidDataException("Frame magic number mismatch (different pairing key?).");
        }

        byte checksum = 0;
        for (int i = 2; i < Package.PACKAGE_SIZE; i++)
        {
            checksum = (byte)(checksum + buffer[i]);
        }

        if (buffer[1] != checksum)
        {
            throw new InvalidDataException("Frame checksum mismatch.");
        }

        buffer[3] = buffer[2] = buffer[1] = 0;
        var package = new DATA(buffer);
        if (package.IsBigPackage)
        {
            stream.ReadExactly(buffer, Package.PACKAGE_SIZE, Package.PACKAGE_SIZE_EX - Package.PACKAGE_SIZE);
            package = new DATA(buffer);
        }

        return package;
    }

    /// <summary>Prepares this PC's real app for the test: settings with the shared key, and P2P on.</summary>
    private static int WriteHostConfig(Dictionary<string, string?> options)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BorderlessComputing");
        string settingsPath = Path.Combine(dir, "MouseWithoutBorders", "settings.json");
        if (File.Exists(settingsPath))
        {
            Console.WriteLine($"Refusing to overwrite existing settings: {settingsPath}");
            return 1;
        }

        var settings = new MouseWithoutBordersSettings();
        settings.Properties.SecurityKey.Value = options["key"];
        settings.Properties.FirstRun = false;
        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
        File.WriteAllText(settingsPath, settings.ToSnapshotJson());
        File.WriteAllText(Path.Combine(dir, "p2p.json"), JsonSerializer.Serialize(new { enabled = true, relayUrl = options["relay"] }));
        Console.WriteLine($"Wrote {settingsPath} and p2p.json.");
        return 0;
    }

    private static Dictionary<string, string?> ParseArgs(string[] args)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                string k = args[i][2..];
                string? v = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
                result[k] = v;
            }
        }

        return result;
    }

    private static void Log(string line)
    {
        lock (ConsoleLock)
        {
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {line}");
        }
    }
}
