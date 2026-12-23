// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

using BorderlessComputing.P2P;
using MouseWithoutBorders.Core;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Joins the user's other PCs while nobody is signed in to this one, using the app's own protocol, pairing code and
    /// encryption, so they can move onto this PC and sign in. It only takes mouse and keyboard input: no clipboard,
    /// files, controllers or settings, and it never sends anything typed here.
    /// </summary>
    internal sealed class SignInAgent : IDisposable
    {
        private const int MaxConnections = 16;
        private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan MonitorsEvery = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

        private readonly SignInProfile profile;
        private readonly RemoteInput input;
        private readonly IInputTarget target;
        private readonly string dataDirectory;
        private readonly ID self;
        private readonly CancellationTokenSource stop = new();
        private readonly ConcurrentDictionary<Connection, bool> connections = new();
        private readonly ConcurrentDictionary<string, bool> dialling = new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim slots = new(MaxConnections);
        private readonly object inputGate = new();
        private readonly Queue<(ID, int)> recentOrder = new();
        private readonly HashSet<(ID, int)> recent = [];
        private int packageId = RandomNumberGenerator.GetInt32(1, int.MaxValue / 2);
        private long lastEdgeSwitch;
        private TcpListener listener;
        private bool tunnel;

        internal SignInAgent(SignInProfile profile, IInputTarget target, string dataDirectory)
        {
            this.profile = profile;
            this.target = target;
            this.dataDirectory = dataDirectory;
            input = new RemoteInput(target);
            self = (ID)profile.MachineId;
            Encryption.MyKey = profile.PairingKey;
            Encryption.MagicNumber = Encryption.Get24BitHash(profile.PairingKey);
        }

        internal long Injected => input.Injected;

        internal int ConnectedCount => connections.Count;

        internal void Start()
        {
            Task.Run(AcceptLoop);
            foreach (SignInPeer peer in profile.Peers)
            {
                Dial(peer.Name, peer.Addresses);
            }

            Task.Run(BeatLoop);
        }

        /// <summary>Tells the other PCs this one is leaving and closes everything, so the app can take over the port.</summary>
        public void Dispose()
        {
            if (stop.IsCancellationRequested)
            {
                return;
            }

            Broadcast(new DATA { Type = PackageType.ByeBye, Des = ID.ALL, MachineName = profile.MachineName });
            stop.Cancel();
            listener?.Stop();
            foreach (Connection connection in connections.Keys)
            {
                connection.Dispose();
            }

            input.ReleaseAll();
            if (tunnel)
            {
                PeerTunnel.Stop();
            }
        }

        private async Task AcceptLoop()
        {
            bool logged = false;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    // Dual stack, like the app's own listener.
                    listener = TcpListener.Create(profile.TcpPort + 1);
                    listener.Start();
                    Log.Write($"Sign-in: listening on port {profile.TcpPort + 1}.");
                    StartTunnel();
                    while (true)
                    {
                        Socket socket = await listener.AcceptSocketAsync(stop.Token);
                        if (!slots.Wait(0))
                        {
                            socket.Dispose();
                            continue;
                        }

                        _ = Task.Run(() =>
                        {
                            try
                            {
                                Run(socket, isClient: false);
                            }
                            finally
                            {
                                slots.Release();
                            }
                        });
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
                {
                    listener?.Stop();
                    if (!logged && !stop.IsCancellationRequested)
                    {
                        // For example another user's app, still running in the background, holds the port. Keep trying.
                        logged = true;
                        Log.Write($"Sign-in: can't listen on port {profile.TcpPort + 1} yet ({e.GetType().Name}). Retrying.");
                    }

                    await Pause(RetryEvery);
                }
            }
        }

        private void StartTunnel()
        {
            if (tunnel || !profile.RelayEnabled || !new P2PConfig { RelayUrl = profile.RelayUrl }.TryGetRelayUri(out Uri relay))
            {
                return;
            }

            tunnel = true;
            P2PLog.Sink = line => Log.Write("Sign-in: " + line);
            PeerTunnel.Start(new TunnelOptions
            {
                RelayUrl = relay,
                PairingKey = profile.PairingKey,
                MachineName = profile.MachineName,
                MessagePort = profile.TcpPort + 1,
                ClipboardPort = profile.TcpPort,
                DataDirectory = dataDirectory,
                PeerConnected = name => Dial(name, []),
            });
        }

        /// <summary>Keeps one connection to a PC, like the app does for every PC in its layout.</summary>
        private void Dial(string name, string[] addresses)
        {
            if (name.Equals(profile.MachineName, StringComparison.OrdinalIgnoreCase) || !dialling.TryAdd(name, true))
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    if (!IsConnected(name) && await TryConnect(name, addresses) is { } socket)
                    {
                        Run(socket, isClient: true);
                    }

                    await Pause(RetryEvery);
                }
            });
        }

        private bool IsConnected(string name) => connections.Keys.Any(c => c.PeerName.Equals(name, StringComparison.OrdinalIgnoreCase));

        private async Task<Socket> TryConnect(string name, string[] addresses)
        {
            if (PeerTunnel.TryGetTunnelAddress(name, out IPAddress tunnelAddress))
            {
                var tunnelled = NewSocket();
                try
                {
                    PeerTunnel.Connect(tunnelled, tunnelAddress, profile.TcpPort + 1);
                    return tunnelled;
                }
                catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException)
                {
                    tunnelled.Dispose();
                }
            }

            var candidates = new List<IPAddress>(addresses.Select(IPAddress.Parse));
            try
            {
                using var lookup = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                lookup.CancelAfter(ConnectTimeout);
                candidates.AddRange(await Dns.GetHostAddressesAsync(name, lookup.Token));
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException or ArgumentException)
            {
                // not on this network, or the network isn't up yet
            }

            foreach (IPAddress address in candidates.Distinct())
            {
                if (IPAddress.IsLoopback(address) && !addresses.Contains(address.ToString()))
                {
                    continue;
                }

                var socket = NewSocket();
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    timeout.CancelAfter(ConnectTimeout);
                    await socket.ConnectAsync(address, profile.TcpPort + 1, timeout.Token);
                    return socket;
                }
                catch (Exception e) when (e is SocketException or OperationCanceledException)
                {
                    socket.Dispose();
                }
            }

            return null;
        }

        /// <summary>IPv4 and IPv6, or only IPv4 where IPv6 is turned off.</summary>
        private static Socket NewSocket() => new(SocketType.Stream, ProtocolType.Tcp);

        /// <summary>One connection, from the encrypted handshake until it closes. Never throws.</summary>
        private void Run(Socket socket, bool isClient)
        {
            Connection connection = null;
            try
            {
                socket.NoDelay = true;
                socket.SendTimeout = 2000;

                // The app's own handshake: 10 s limit, and nothing is parsed before the pairing code is proven.
                AuthenticatedStream stream = AuthenticatedStream.Open(socket, isClient, isClipboard: false);
                connection = new Connection(stream);
                Send(connection, new DATA { Type = PackageType.Handshake, MachineName = profile.MachineName });
                socket.ReceiveTimeout = 10_000;
                DATA hello = MessageFrames.Read(stream, Encryption.MagicNumber);
                socket.ReceiveTimeout = 0;
                if (hello.Type != PackageType.Handshake || hello.Src is ID.NONE or ID.ALL || hello.Src == self || string.IsNullOrWhiteSpace(hello.MachineName))
                {
                    return;
                }

                connection.PeerName = hello.MachineName;
                connection.PeerId = hello.Src;
                connections[connection] = true;
                if (stop.IsCancellationRequested)
                {
                    return;
                }

                Log.Write($"Sign-in: connected to a paired PC ({(isClient ? "we called it" : "it called us")}).");
                Send(connection, Heartbeat());
                SendMonitors(connection);
                while (!stop.IsCancellationRequested)
                {
                    Handle(connection, MessageFrames.Read(stream, Encryption.MagicNumber));
                }
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidDataException or CryptographicException)
            {
                // closed, or not one of our PCs
            }
            catch (Exception e)
            {
                Log.Write($"Sign-in: connection failed: {e.GetType().Name}.");
            }
            finally
            {
                if (connection != null && connections.TryRemove(connection, out _))
                {
                    if (!stop.IsCancellationRequested)
                    {
                        Log.Write("Sign-in: a paired PC disconnected.");
                    }

                    // Let go of anything it was holding, unless it still has another connection.
                    if (!connections.Keys.Any(c => c.PeerId == connection.PeerId))
                    {
                        input.ReleaseAll();
                    }
                }

                connection?.Dispose();
                socket.Dispose();
            }
        }

        private void Handle(Connection from, DATA package)
        {
            switch (package.Type)
            {
                case PackageType.Keyboard or PackageType.Mouse when package.Des == self || package.Des == ID.ALL:
                    // One at a time and in order, whichever connection it came on.
                    lock (inputGate)
                    {
                        if (!IsNew(package))
                        {
                            return;
                        }

                        if (package.Type == PackageType.Keyboard)
                        {
                            input.Key(package.Kd);
                        }
                        else if (input.Mouse(package.Md) is { } moved)
                        {
                            LeaveAtEdge(from, moved.Dx, moved.Dy);
                        }
                    }

                    break;

                case PackageType.HideMouse:
                    input.ReleaseAll(); // the pointer moved on to another PC
                    break;

                case PackageType.Hello:
                    Send(from, Heartbeat());
                    break;
            }
        }

        /// <summary>A PC sends the same package on each of its connections to us. Only the first copy counts.</summary>
        private bool IsNew(DATA package)
        {
            var key = (package.Src, package.Id);
            if (!recent.Add(key))
            {
                return false;
            }

            recentOrder.Enqueue(key);
            if (recentOrder.Count > 256)
            {
                recent.Remove(recentOrder.Dequeue());
            }

            return true;
        }

        /// <summary>
        /// With "Move mouse relatively" the PC being controlled has to notice its own edges (otherwise the controlling
        /// PC does). Hand the pointer back when it's pushed out of the side the controlling PC is on.
        /// </summary>
        private void LeaveAtEdge(Connection from, int dx, int dy)
        {
            long now = Environment.TickCount64;
            if (now - lastEdgeSwitch < 500)
            {
                return;
            }

            IReadOnlyList<MonitorBounds> monitors = target.Monitors;
            if (monitors.Count == 0)
            {
                return;
            }

            (int x, int y) = target.Cursor;
            var area = new MonitorBounds(monitors.Min(m => m.Left), monitors.Min(m => m.Top), monitors.Max(m => m.Right), monitors.Max(m => m.Bottom), false);
            if (EdgeExit.Find(profile, from.PeerName, area, x, y, dx, dy) is not { } exit)
            {
                return;
            }

            lastEdgeSwitch = now;
            var package = new DATA { Type = PackageType.NextMachine, Des = from.PeerId };
            package.Md.X = exit.X;
            package.Md.Y = exit.Y;
            package.Md.WheelDelta = (int)from.PeerId;
            Send(from, package);
        }

        private async Task BeatLoop()
        {
            for (int i = 1; !stop.IsCancellationRequested; i++)
            {
                await Pause(MonitorsEvery);
                foreach (Connection connection in connections.Keys)
                {
                    SendMonitors(connection);
                    if (i % 2 == 0)
                    {
                        Send(connection, Heartbeat());
                    }
                }
            }
        }

        private DATA Heartbeat() => new() { Type = PackageType.Heartbeat, Des = ID.ALL, MachineName = profile.MachineName };

        /// <summary>Same packages as the app's ScreenLayout.BroadcastMonitors, so other PCs cross onto this one by their layout.</summary>
        private void SendMonitors(Connection to)
        {
            IReadOnlyList<MonitorBounds> monitors = target.Monitors;
            int count = Math.Min(monitors.Count, 16);
            for (int i = 0; i < count; i++)
            {
                MonitorBounds m = monitors[i];
                var package = new DATA { Type = PackageType.MonitorInfo, Des = ID.ALL };
                package.Md.X = (m.Left & 0xFFFF) | (m.Top << 16);
                package.Md.Y = (m.Right & 0xFFFF) | (m.Bottom << 16);
                package.Md.WheelDelta = i | (count << 8) | ((m.Primary ? 1 : 0) << 16);
                Send(to, package);
            }
        }

        private void Broadcast(DATA package)
        {
            foreach (Connection connection in connections.Keys)
            {
                Send(connection, package);
            }
        }

        private void Send(Connection to, DATA package)
        {
            package.Src = self;
            package.Id = Interlocked.Increment(ref packageId);
            byte[] frame = MessageFrames.Encode(package, Encryption.MagicNumber);
            try
            {
                to.Stream.Write(frame, 0, frame.Length);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
            {
                to.Dispose(); // its reader ends and cleans up
            }
        }

        private async Task Pause(TimeSpan time)
        {
            try
            {
                await Task.Delay(time, stop.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }

        private sealed class Connection(AuthenticatedStream stream) : IDisposable
        {
            internal AuthenticatedStream Stream { get; } = stream;

            internal string PeerName { get; set; } = string.Empty;

            internal ID PeerId { get; set; }

            public void Dispose() => Stream.Dispose();
        }
    }

    /// <summary>Finds where the pointer lands on the controlling PC when it leaves this one in relative mode.</summary>
    internal static class EdgeExit
    {
        private const int Near = 2; // pixels
        private const int Inset = 400; // of 65535, so it doesn't land on the edge and bounce back

        internal static (int X, int Y)? Find(SignInProfile profile, string controller, MonitorBounds area, int x, int y, int dx, int dy)
        {
            int me = IndexOf(profile, profile.MachineName), other = IndexOf(profile, controller);
            if (me < 0 || other < 0 || me == other)
            {
                return null;
            }

            int columns = profile.OneRow ? 4 : 2;
            int columnStep = Math.Sign((other % columns) - (me % columns)), rowStep = Math.Sign((other / columns) - (me / columns));
            int alongX = Scale(x, area.Left, area.Right), alongY = Scale(y, area.Top, area.Bottom);
            return columnStep switch
            {
                < 0 when dx < 0 && x < area.Left + Near => (65535 - Inset, alongY),
                > 0 when dx > 0 && x >= area.Right - Near => (Inset, alongY),
                _ => rowStep switch
                {
                    < 0 when dy < 0 && y < area.Top + Near => (alongX, 65535 - Inset),
                    > 0 when dy > 0 && y >= area.Bottom - Near => (alongX, Inset),
                    _ => null,
                },
            };
        }

        private static int IndexOf(SignInProfile profile, string name) => Array.FindIndex(profile.Layout, n => string.Equals(n?.Trim(), name, StringComparison.OrdinalIgnoreCase));

        private static int Scale(int value, int from, int to) => (int)Math.Clamp((value - (long)from) * 65535 / Math.Max(1, to - from), 0, 65535);
    }
}
