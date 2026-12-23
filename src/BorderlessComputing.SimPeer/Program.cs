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

        gamepadTest = options.ContainsKey("gamepad");
        uacTest = options.ContainsKey("uac");
        cueTest = options.ContainsKey("cue");
        casTest = options.ContainsKey("cad");
        inputTest = options.ContainsKey("input");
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
        if (gamepadTest && Interlocked.Exchange(ref gamepadTestStarted, 1) == 0)
        {
            _ = Task.Run(() => GamepadScript(Send, peer.Src));
        }

        if (inputTest && Interlocked.Exchange(ref inputTestStarted, 1) == 0)
        {
            _ = Task.Run(async () =>
            {
                // Input test (--input): control the peer like a real PC: moves, a click, a key, then Ctrl+Alt+End.
                await Task.Delay(2000);
                void Mouse(int x, int y, int flags)
                {
                    var m = new DATA { Type = PackageType.Mouse, Des = peer.Src };
                    m.Md.X = x;
                    m.Md.Y = y;
                    m.Md.dwFlags = flags;
                    Send(m);
                }

                void Key(int vk, bool up)
                {
                    var k = new DATA { Type = PackageType.Keyboard, Des = peer.Src };
                    k.Kd.wVk = vk;
                    k.Kd.dwFlags = up ? 0x80 : 0;
                    Send(k);
                }

                Log("INPUT  sending 5 moves, a left click, the A key, then Ctrl+Alt+End.");
                for (int i = 0; i < 5; i++)
                {
                    Mouse(30000 + (i * 500), 30000, 0x200);
                    await Task.Delay(20);
                }

                Mouse(32000, 30000, 0x201);
                Mouse(32000, 30000, 0x202);
                Key(0x41, false);
                Key(0x41, true);
                await Task.Delay(50);
                Key(0xA2, false);
                Key(0xA4, false);
                Key(0x23, false);
                await Task.Delay(50);
                Key(0x23, true);
                Key(0xA4, true);
                Key(0xA2, true);
                Log("INPUT  sent.");
            });
        }

        if (casTest && Interlocked.Exchange(ref casTestStarted, 1) == 0)
        {
            _ = Task.Run(async () =>
            {
                // Ctrl+Alt+End test (--cad): press Ctrl+Alt+End on the app's PC, like the controlling PC does.
                await Task.Delay(4000);
                void Key(int vk, bool up)
                {
                    var k = new DATA { Type = PackageType.Keyboard, Des = peer.Src };
                    k.Kd.wVk = vk;
                    k.Kd.dwFlags = up ? 0x80 : 0;
                    Send(k);
                }

                Log("CAD    sending Ctrl+Alt+End.");
                Key(0xA2, false); // LCtrl
                await Task.Delay(30);
                Key(0xA4, false); // LAlt
                await Task.Delay(30);
                Key(0x23, false); // End
                await Task.Delay(60);
                Key(0x23, true);
                Key(0xA4, true);
                Key(0xA2, true);
                Log("CAD    sent.");
            });
        }

        if (cueTest && Interlocked.Exchange(ref cueTestStarted, 1) == 0)
        {
            _ = Task.Run(async () =>
            {
                // Switch-glow test (--cue): hand control to the app's PC three times, like the PC you leave does.
                await Task.Delay(4000);
                for (int i = 1; i <= 3; i++)
                {
                    Log($"CUE    handing control to the app's PC ({i}/3).");
                    Send(new DATA { Type = PackageType.MachineSwitched, Des = peer.Src });
                    await Task.Delay(2500);
                }
            });
        }

        if (uacTest && Interlocked.Exchange(ref uacTestStarted, 1) == 0)
        {
            _ = Task.Run(async () =>
            {
                await UacScript(Send, peer.Src);
                Volatile.Write(ref uacTestStarted, 0);
            });
        }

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
            Interlocked.Increment(ref sessionsEnded);
            Log("SESSION ended.");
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
            case PackageType.GamepadActive:
                Log($"PAD    active PC is now {(uint)package.Md.X} (announced by {(uint)package.Src})");
                break;
            case PackageType.GamepadState when package.Des == myId:
                Interlocked.Increment(ref padStatesIn);
                lastPadIn = (package.Md.X, package.Md.Y, package.Md.WheelDelta, package.Md.dwFlags);
                break;
            case PackageType.GamepadRumble when package.Des == myId:
                Log($"PAD    rumble from the app for controller {package.Md.X + 1}: large {package.Md.Y}, small {package.Md.WheelDelta}");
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

    private static bool inputTest;
    private static int inputTestStarted;
    private static bool casTest;
    private static int casTestStarted;
    private static bool cueTest;
    private static int cueTestStarted;
    private static bool uacTest;
    private static int uacTestStarted;
    private static int sessionsEnded;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr desktop);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool GetUserObjectInformation(IntPtr obj, int index, char[] info, int length, out int needed);

    /// <summary>True while a UAC prompt or the lock screen has input (a normal user can't open that desktop).</summary>
    private static bool SecureDesktopActive()
    {
        IntPtr d = OpenInputDesktop(0, false, 0x0001 /* DESKTOP_READOBJECTS */);
        if (d == IntPtr.Zero)
        {
            return true;
        }

        try
        {
            var buf = new char[256];
            return GetUserObjectInformation(d, 2 /* UOI_NAME */, buf, buf.Length * 2, out _)
                && !new string(buf).TrimEnd('\0').Equals("Default", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CloseDesktop(d);
        }
    }

    /// <summary>
    /// UAC test (--uac): act as the PC controlling the app's PC. Whenever a UAC prompt or the lock screen opens there,
    /// stream mouse movement at it (like the stream PC got from the dev PC), and report whether the connection to the
    /// app survived the prompt. Nothing is sent while the normal desktop is active, so the real mouse isn't taken over.
    /// </summary>
    private static async Task UacScript(Action<DATA> send, ID host)
    {
        Log("UAC    test armed: open a UAC prompt on this PC (for example run something as administrator), leave it a few seconds, then cancel it.");
        int round = 0;
        while (true)
        {
            while (!SecureDesktopActive())
            {
                await Task.Delay(2);
            }

            round++;
            int endedBefore = Volatile.Read(ref sessionsEnded);
            int sent = 0, failed = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Log($"UAC    round {round}: secure desktop opened; streaming mouse movement at the app.");
            while (SecureDesktopActive())
            {
                var p = new DATA { Type = PackageType.Mouse, Des = host };
                p.Md.X = 32768 + (int)(Math.Sin(sw.ElapsedMilliseconds / 150.0) * 2000);
                p.Md.Y = 32768;
                p.Md.dwFlags = 0x200; // WM_MOUSEMOVE
                try
                {
                    send(p);
                    sent++;
                }
                catch (Exception)
                {
                    failed++;
                }

                await Task.Delay(5);
            }

            Log($"UAC    round {round}: secure desktop closed after {sw.ElapsedMilliseconds} ms; sent {sent} moves, {failed} failed to send. Checking the connection for 5 s.");
            await Task.Delay(5000);
            int drops = Volatile.Read(ref sessionsEnded) - endedBefore;
            Log(drops == 0 && failed == 0
                ? $"UAC    round {round}: PASS: the connection to the app stayed up through the prompt."
                : $"UAC    round {round}: FAIL: {drops} connection(s) to the app dropped during the prompt.");
            if (drops > 0 || failed > 0)
            {
                return; // This session is gone; the dial loop reconnects and arms a new script.
            }
        }
    }

    private static bool gamepadTest;
    private static int gamepadTestStarted;
    private static int padStatesIn;
    private static (int X, int Y, int W, int F) lastPadIn;

    /// <summary>
    /// Controller sharing test (--gamepad): 1) act as a PC with a controller and drive the app's virtual copy,
    /// 2) claim to be the active PC and log the app's controller states, 3) hand control back, 4) send rumble.
    /// </summary>
    private static async Task GamepadScript(Action<DATA> send, ID host)
    {
        await Task.Delay(1500);
        Log("PAD    phase 1: sending controller 1 (A held, left stick sweeping, right trigger 200) for 4 s.");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 4000)
        {
            short lx = (short)((sw.ElapsedMilliseconds % 2000) * 16 - 16000);
            var p = new DATA { Type = PackageType.GamepadState, Des = host };
            p.Md.X = 0 | (0x1000 << 8) | (0 << 24);
            p.Md.Y = (ushort)lx | (12345 << 16);
            p.Md.WheelDelta = 0;
            p.Md.dwFlags = 200;
            send(p);
            await Task.Delay(10);
        }

        Log("PAD    phase 1 done; going silent (the app's copy should rest at neutral within 1.5 s).");
        await Task.Delay(2500);

        Log("PAD    phase 2: announcing this PC as active for 6 s; the app should forward its real controllers here.");
        var a = new DATA { Type = PackageType.GamepadActive, Des = ID.ALL };
        a.Md.X = (int)myId;
        send(a);
        int before = padStatesIn;
        await Task.Delay(6000);
        Log($"PAD    phase 2: received {padStatesIn - before} controller states; last: slot {lastPadIn.X & 0xFF}, buttons 0x{(lastPadIn.X >> 8) & 0xFFFF:X4}, LX {(short)(lastPadIn.Y & 0xFFFF)}, LY {(short)(lastPadIn.Y >> 16)}, LT {(lastPadIn.X >> 24) & 0xFF}, RT {lastPadIn.F}");

        Log("PAD    phase 3: rumble to the app's controller 1 (large 160) for 0.6 s.");
        var r = new DATA { Type = PackageType.GamepadRumble, Des = host };
        r.Md.X = 0;
        r.Md.Y = 160;
        r.Md.WheelDelta = 0;
        send(r);
        await Task.Delay(600);
        r = new DATA { Type = PackageType.GamepadRumble, Des = host };
        r.Md.X = 0;
        send(r);

        Log("PAD    phase 4: handing control back to the app's PC.");
        a = new DATA { Type = PackageType.GamepadActive, Des = ID.ALL };
        a.Md.X = (int)host;
        send(a);
        int after = padStatesIn;
        await Task.Delay(1500);
        Log($"PAD    phase 4: {padStatesIn - after} states after handing back (the last should be neutral): last buttons 0x{(lastPadIn.X >> 8) & 0xFFFF:X4}, LX {(short)(lastPadIn.Y & 0xFFFF)}");
        Log("PAD    test script finished.");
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
