// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MouseWithoutBorders.Core;

// The app's protocol code keeps the pairing code in statics, so these can't run side by side.
[assembly: DoNotParallelize]

namespace BorderlessComputing.SecureDesktop.Tests;

internal sealed class FakeInput : IInputTarget
{
    internal ConcurrentQueue<string> Events { get; } = new();

    internal int CtrlAltDel;

    public (int X, int Y) Cursor { get; set; }

    public IReadOnlyList<MonitorBounds> Monitors { get; } = [new(-1280, 0, 0, 1024, false), new(0, 0, 1920, 1080, true)];

    public bool Key(ushort vk, uint flags)
    {
        Events.Enqueue($"key {vk:X2} {flags:X}");
        return true;
    }

    public bool Mouse(int dx, int dy, int data, uint flags)
    {
        Events.Enqueue($"mouse {dx} {dy} {data} {flags:X}");
        return true;
    }

    public void RequestCtrlAltDel() => CtrlAltDel++;
}

[TestClass]
public class ProfileTests
{
    internal const string Key = "ABCDEFGH23456789";

    internal static SignInProfile Valid() => new()
    {
        Enabled = true,
        PairingKey = Key,
        MachineName = "BOOTED",
        MachineId = 1234,
        TcpPort = 15100,
        Layout = ["DESK", "BOOTED", "", ""],
        Peers = [new SignInPeer { Name = "DESK", Addresses = ["192.168.1.5"] }],
    };

    [TestMethod]
    public void RoundTrips()
    {
        SignInProfile p = SignInProfile.Parse(Valid().Serialize(), out string problem);
        Assert.IsNull(problem);
        Assert.AreEqual("BOOTED", p.MachineName);
        Assert.AreEqual("192.168.1.5", p.Peers[0].Addresses[0]);
    }

    [TestMethod]
    public void TurnedOffNeedsNothingElse() => Assert.IsNotNull(SignInProfile.Parse("{\"Enabled\":false}"u8, out _));

    [TestMethod]
    public void RefusesBadProfiles()
    {
        var breakers = new Action<SignInProfile>[]
        {
            p => p.PairingKey = "short",
            p => p.PairingKey = null,
            p => p.MachineName = " ",
            p => p.MachineName = new string('A', 33),
            p => p.MachineId = 0,
            p => p.MachineId = 255,
            p => p.TcpPort = 80,
            p => p.TcpPort = 65535,
            p => p.Layout = null,
            p => p.Layout = ["a", "b", "c", "d", "e"],
            p => p.Peers = null,
            p => p.Peers = [null],
            p => p.Peers[0].Addresses = ["not an address"],
            p => (p.RelayEnabled, p.RelayUrl) = (true, "file:///c:/x"),
            p => (p.RelayEnabled, p.RelayUrl) = (true, ""),
        };
        for (int i = 0; i < breakers.Length; i++)
        {
            SignInProfile p = Valid();
            breakers[i](p);
            Assert.IsNull(SignInProfile.Parse(p.Serialize(), out string problem), $"case {i} was accepted");
            Assert.IsFalse(string.IsNullOrEmpty(problem));
        }

        Assert.IsNull(SignInProfile.Parse("{"u8, out _));
        Assert.IsNull(SignInProfile.Parse("null"u8, out _));
        Assert.IsNull(SignInProfile.Parse(new byte[SignInProfile.MaxBytes + 1], out _));
    }

    [TestMethod]
    public void StoreKeepsOnlyTheEncryptedForm()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bc-store-" + Guid.NewGuid().ToString("N"));
        static byte[] Flip(byte[] b) => b.Select(x => (byte)(x ^ 0x5A)).ToArray();
        var store = new ProfileStore(folder, Flip, Flip, restrictFolder: false);
        try
        {
            Assert.IsNull(store.Load(out _));
            store.Save(Valid());
            Assert.IsTrue(store.Exists);
            Assert.AreEqual(Key, store.Load(out _).PairingKey);
            Assert.IsFalse(Encoding.UTF8.GetString(File.ReadAllBytes(Directory.GetFiles(folder).Single())).Contains(Key));
            store.Delete();
            Assert.IsFalse(store.Exists);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}

[TestClass]
public class RemoteInputTests
{
    private static KEYBDDATA K(int vk, bool up = false, bool extended = false) => new() { wVk = vk, dwFlags = (up ? 0x80 : 0) | (extended ? 1 : 0) };

    [TestMethod]
    public void ReleasesWhatIsHeld()
    {
        var target = new FakeInput();
        var input = new RemoteInput(target);
        input.Key(K(0xA3, extended: true));
        input.Key(K(0x41));
        input.Key(K(0x41, up: true));
        input.Mouse(new MOUSEDATA { dwFlags = 0x201 });
        target.Events.Clear();
        input.ReleaseAll();
        input.ReleaseAll();
        CollectionAssert.AreEqual(new[] { "key A3 3", "mouse 0 0 0 4" }, target.Events.ToArray());
    }

    [TestMethod]
    public void CtrlAltEndRaisesCtrlAltDelAndIsNotTyped()
    {
        var target = new FakeInput();
        var input = new RemoteInput(target);
        input.Key(K(0x23));
        Assert.AreEqual(0, target.CtrlAltDel);
        input.Key(K(0xA2));
        input.Key(K(0xA4));
        target.Events.Clear();
        input.Key(K(0x23));
        Assert.AreEqual(1, target.CtrlAltDel);
        CollectionAssert.AreEquivalent(new[] { "key 23 2", "key A2 2", "key A4 2" }, target.Events.ToArray());
    }

    [TestMethod]
    public void MouseMatchesTheApp()
    {
        var target = new FakeInput();
        var input = new RemoteInput(target);
        Assert.IsNull(input.Mouse(new MOUSEDATA { X = 100, Y = 65535, dwFlags = 0x200 }));
        Assert.AreEqual((5, -7), input.Mouse(new MOUSEDATA { X = 100005, Y = -100007, dwFlags = 0x200 }));
        input.Mouse(new MOUSEDATA { WheelDelta = -120, dwFlags = 0x20A });
        input.Mouse(new MOUSEDATA { dwFlags = 0x999 });
        CollectionAssert.AreEqual(new[] { "mouse 100 65535 0 C001", "mouse 5 -7 0 1", "mouse 0 0 -120 800" }, target.Events.ToArray());
    }

    [TestMethod]
    public void LeavesOnlyTowardTheControllingPc()
    {
        SignInProfile p = ProfileTests.Valid();
        var area = new MonitorBounds(-1280, 0, 1920, 1080, false);
        Assert.IsNotNull(EdgeExit.Find(p, "desk", area, -1280, 500, -5, 0));
        Assert.IsNull(EdgeExit.Find(p, "desk", area, 1919, 500, 5, 0));
        Assert.IsNull(EdgeExit.Find(p, "desk", area, -1280, 500, 5, 0));
        Assert.IsNull(EdgeExit.Find(p, "unknown", area, -1280, 500, -5, 0));
        p.OneRow = false;
        p.Layout = ["DESK", "", "BOOTED", ""];
        Assert.IsNotNull(EdgeExit.Find(p, "desk", area, 0, 0, 0, -5));
        Assert.IsNull(EdgeExit.Find(p, "desk", area, -1280, 500, -5, 0));
    }
}

/// <summary>Real sockets, and the app's own handshake, encryption and packets, against the running agent.</summary>
[TestClass]
public class AgentTests
{
    private const ID Me = (ID)1234, Desk = (ID)777;

    private static int FreePort()
    {
        var l = TcpListener.Create(0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static (SignInAgent Agent, FakeInput Input, int Port) StartAgent(Action<SignInProfile> change = null)
    {
        int port = FreePort();
        SignInProfile p = ProfileTests.Valid();
        p.TcpPort = port - 1;
        p.Peers.Clear();
        change?.Invoke(p);
        var input = new FakeInput();
        var agent = new SignInAgent(p, input, Path.GetTempPath());
        agent.Start();
        return (agent, input, port);
    }

    private static Socket Connect(int port)
    {
        for (int i = 0; ; i++)
        {
            var s = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                s.Connect(IPAddress.Loopback, port);
                return s;
            }
            catch (SocketException) when (i < 100)
            {
                s.Dispose();
                Thread.Sleep(50);
            }
        }
    }

    private static int id = 5000;

    private static void Send(Stream stream, DATA package, int? fixedId = null)
    {
        package.Src = Desk;
        package.Id = fixedId ?? Interlocked.Increment(ref id);
        byte[] frame = MessageFrames.Encode(package, Encryption.MagicNumber);
        stream.Write(frame, 0, frame.Length);
    }

    private static AuthenticatedStream Pair(Socket socket, bool isClient = true)
    {
        AuthenticatedStream stream = AuthenticatedStream.Open(new NetworkStream(socket, true), isClient, false, ProfileTests.Key);
        Send(stream, new DATA { Type = PackageType.Handshake, MachineName = "DESK" });
        DATA hello = MessageFrames.Read(stream, Encryption.MagicNumber);
        Assert.AreEqual(PackageType.Handshake, hello.Type);
        Assert.AreEqual(Me, hello.Src);
        Assert.AreEqual("BOOTED", hello.MachineName);
        return stream;
    }

    private static DATA Next(Stream stream, PackageType type)
    {
        while (true)
        {
            DATA d = MessageFrames.Read(stream, Encryption.MagicNumber);
            if (d.Type == type)
            {
                return d;
            }
        }
    }

    private static DATA KeyDown(int vk, ID to) => new() { Type = PackageType.Keyboard, Des = to, Kd = new KEYBDDATA { wVk = vk } };

    private static void WaitFor(Func<bool> done, string what)
    {
        Assert.IsTrue(SpinWait.SpinUntil(done, 10_000), "Timed out: " + what);
    }

    [TestMethod]
    [Timeout(60_000)]
    public void PairedPcCanTypeAndItsMonitorsAreReported()
    {
        (SignInAgent agent, FakeInput input, int port) = StartAgent();
        using (agent)
        {
            using AuthenticatedStream desk = Pair(Connect(port));
            Assert.AreEqual("BOOTED", Next(desk, PackageType.Heartbeat).MachineName);
            DATA left = Next(desk, PackageType.MonitorInfo), main = Next(desk, PackageType.MonitorInfo);
            Assert.AreEqual(-1280, (short)(left.Md.X & 0xFFFF));
            Assert.AreEqual(1 | (2 << 8) | (1 << 16), main.Md.WheelDelta);
            Assert.AreEqual(1920, (short)(main.Md.Y & 0xFFFF));

            Send(desk, KeyDown(0x41, Me));
            Send(desk, KeyDown(0x42, (ID)999)); // for another PC
            Send(desk, KeyDown(0x43, Me), fixedId: 42);
            Send(desk, KeyDown(0x43, Me), fixedId: 42); // the copy from a second connection
            Send(desk, KeyDown(0x44, Me));
            WaitFor(() => input.Events.Contains("key 44 0"), "the last key");
            CollectionAssert.AreEqual(new[] { "key 41 0", "key 43 0", "key 44 0" }, input.Events.ToArray());
        }
    }

    [TestMethod]
    [Timeout(60_000)]
    public void HeldKeysAreReleasedWhenThePcDisconnects()
    {
        (SignInAgent agent, FakeInput input, int port) = StartAgent();
        using (agent)
        {
            AuthenticatedStream desk = Pair(Connect(port));
            Send(desk, KeyDown(0xA0, Me));
            WaitFor(() => !input.Events.IsEmpty, "the key");
            desk.Dispose();
            WaitFor(() => input.Events.Contains("key A0 2"), "the release");
        }
    }

    [TestMethod]
    [Timeout(60_000)]
    public void WrongPairingCodeGetsNothing()
    {
        (SignInAgent agent, FakeInput input, int port) = StartAgent();
        using (agent)
        {
            Assert.ThrowsExactly<IOException>(() => AuthenticatedStream.Open(new NetworkStream(Connect(port), true), true, false, "WRONGWRONGWRONG1"));

            // Plain garbage must not hurt it either.
            using (Socket noise = Connect(port))
            {
                noise.Send(new byte[4096]);
            }

            using AuthenticatedStream desk = Pair(Connect(port));
            Assert.IsTrue(input.Events.IsEmpty);
            WaitFor(() => agent.ConnectedCount == 1, "only the paired PC connected");
        }
    }

    [TestMethod]
    [Timeout(60_000)]
    public void StoppingSaysGoodbyeAndFreesThePortForTheApp()
    {
        (SignInAgent agent, _, int port) = StartAgent();
        using AuthenticatedStream desk = Pair(Connect(port));
        WaitFor(() => agent.ConnectedCount == 1, "the connection");
        agent.Dispose();
        Assert.AreEqual(Me, Next(desk, PackageType.ByeBye).Src);
        var app = TcpListener.Create(port);
        app.Server.ExclusiveAddressUse = false; // as P2PIntegration.IsPortFree does
        app.Start();
        app.Stop();
    }

    [TestMethod]
    [Timeout(60_000)]
    public void CallsThePcsInTheLayoutAndCallsAgainAfterADrop()
    {
        // The other PC listens on the same port number as this one, so give it its own loopback address.
        int port = FreePort();
        var deskListener = new TcpListener(IPAddress.Parse("127.0.0.2"), port);
        deskListener.Start();
        SignInProfile p = ProfileTests.Valid();
        p.TcpPort = port - 1;
        p.Peers = [new SignInPeer { Name = "DESK", Addresses = ["127.0.0.2"] }];
        var input = new FakeInput();
        using var agent = new SignInAgent(p, input, Path.GetTempPath());
        agent.Start();
        for (int round = 0; round < 2; round++)
        {
            using AuthenticatedStream desk = Pair(deskListener.AcceptSocket(), isClient: false);
            Send(desk, KeyDown(0x50 + round, Me));
            WaitFor(() => input.Events.Contains($"key {0x50 + round:X2} 0"), $"key in round {round}");
        }

        deskListener.Stop();
    }

    [TestMethod]
    [Timeout(60_000)]
    public void WaitsForThePortWhenItIsTaken()
    {
        int port = FreePort();
        var other = TcpListener.Create(port);
        other.Start();
        SignInProfile p = ProfileTests.Valid();
        p.TcpPort = port - 1;
        p.Peers.Clear();
        using var agent = new SignInAgent(p, new FakeInput(), Path.GetTempPath());
        agent.Start();
        Thread.Sleep(500);
        other.Stop();
        using AuthenticatedStream desk = Pair(Connect(port));
    }
}

/// <summary>
/// The sign-in agent against the simulated PC (SimPeer) through a relay and the internet tunnel, the way a PC at its
/// sign-in screen is reached from another network. Runs only with BC_TEST_RELAY_URL (for example a local relay from
/// npx cf dev) and BC_SIMPEER_EXE (the built BorderlessComputing.SimPeer.exe). Uses a throwaway pairing code, so no
/// real PC joins the room.
/// </summary>
[TestClass]
public class SimPeerTests
{
    [TestMethod]
    public void SimPeerControlsTheAgentThroughTheTunnel()
    {
        string relay = Environment.GetEnvironmentVariable("BC_TEST_RELAY_URL");
        string simPeer = Environment.GetEnvironmentVariable("BC_SIMPEER_EXE");
        if (string.IsNullOrEmpty(relay) || string.IsNullOrEmpty(simPeer))
        {
            Assert.Inconclusive("Set BC_TEST_RELAY_URL and BC_SIMPEER_EXE to run this.");
        }

        string key = "SIM" + Guid.NewGuid().ToString("N")[..13].ToUpperInvariant();
        var listener = TcpListener.Create(0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var profile = new SignInProfile
        {
            Enabled = true,
            PairingKey = key,
            MachineName = "SIGNIN-AGENT",
            MachineId = 4321,
            TcpPort = port - 1,
            Layout = ["SIM-PC", "SIGNIN-AGENT", "", ""],
            Peers = [new SignInPeer { Name = "SIM-PC", Addresses = [] }],
            RelayEnabled = true,
            RelayUrl = relay,
        };

        string data = Path.Combine(Path.GetTempPath(), "bc-signin-sim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        var input = new FakeInput();
        var log = new ConcurrentQueue<string>();
        var agent = new SignInAgent(profile, input, data);
        var psi = new System.Diagnostics.ProcessStartInfo(simPeer)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string a in new[] { "--relay", relay, "--key", key, "--name", "SIM-PC", "--input" })
        {
            psi.ArgumentList.Add(a);
        }

        using var sim = new System.Diagnostics.Process { StartInfo = psi };
        sim.OutputDataReceived += (_, e) => { if (e.Data != null) { log.Enqueue(e.Data); } };
        sim.ErrorDataReceived += (_, e) => { if (e.Data != null) { log.Enqueue(e.Data); } };
        try
        {
            agent.Start();
            sim.Start();
            sim.BeginOutputReadLine();
            sim.BeginErrorReadLine();

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(90) && input.CtrlAltDel == 0)
            {
                Thread.Sleep(200);
            }

            string[] events = input.Events.ToArray();
            string trace = string.Join("\n", log);
            Assert.IsTrue(trace.Contains("MWB handshake OK with 'SIGNIN-AGENT'", StringComparison.Ordinal), "SimPeer never paired with the agent.\n" + trace);
            Assert.AreEqual(1, input.CtrlAltDel, "Ctrl+Alt+End didn't raise Ctrl+Alt+Del.\n" + trace);
            Assert.IsTrue(events.Count(e => e.StartsWith("mouse ", StringComparison.Ordinal)) >= 5, "Too few mouse events: " + string.Join(", ", events));
            Assert.IsTrue(events.Any(e => e.StartsWith("key 41 ", StringComparison.Ordinal)), "The A key never arrived: " + string.Join(", ", events));
            Assert.IsFalse(events.Any(e => e.StartsWith("key 23 0", StringComparison.Ordinal)), "End was typed instead of raising Ctrl+Alt+Del.");

            // Stopping (someone signed in) tells the other PCs this one is leaving.
            agent.Dispose();
            sw.Restart();
            while (sw.Elapsed < TimeSpan.FromSeconds(10) && !log.Any(l => l.Contains("ByeBye", StringComparison.Ordinal) || l.Contains("ended", StringComparison.Ordinal)))
            {
                Thread.Sleep(200);
            }

            Assert.IsTrue(log.Any(l => l.Contains("ByeBye", StringComparison.Ordinal) || l.Contains("ended", StringComparison.Ordinal)), "SimPeer didn't notice the agent leaving.\n" + string.Join("\n", log));
            Console.WriteLine(string.Join("\n", log));
        }
        finally
        {
            agent.Dispose();
            if (!sim.HasExited)
            {
                sim.Kill();
            }

            try
            {
                Directory.Delete(data, true);
            }
            catch (IOException)
            {
            }
        }
    }
}
