// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using BorderlessComputing.P2P;
using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Borderless Computing: starts and stops the internet (P2P) transport alongside MWB's own sockets.
    /// Peers reached this way are dialled through <see cref="PeerTunnel"/>. Everything else is upstream MWB.
    /// </summary>
    internal static class P2PIntegration
    {
        internal static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BorderlessComputing");

        internal static string ConfigPath => Path.Combine(DataDirectory, "p2p.json");

        /// <summary>A problem on this PC that stops the internet link from working, for the UI. Null when fine.</summary>
        internal static string LocalProblem { get; set; }

        /// <summary>
        /// MWB's ports (base and base+1) can be taken by another app, typically PowerToys' Mouse Without Borders.
        /// Upstream then retried forever and never opened its sockets, so nothing connected. Pick the next free pair
        /// instead (step 100). Tunnelled peers don't need matching ports: each side bridges to its own.
        /// </summary>
        internal static int ChooseTcpPort(int preferred)
        {
            // Chosen once per run. When MWB reopens its own sockets (after a UAC prompt, a network change, sleep), its
            // just-closed connections can linger on the port for a while; re-choosing then moved to another port and
            // restarted the internet link, dropping every PC again.
            if (chosenPort != 0 && chosenBase == preferred)
            {
                return chosenPort;
            }

            chosenBase = preferred;
            chosenPort = Choose(preferred);
            return chosenPort;
        }

        private static int chosenPort;
        private static int chosenBase;

        private static int Choose(int preferred)
        {
            for (int i = 0; i < 10; i++)
            {
                int port = preferred + (i * 100);
                if (port + 1 > 65535)
                {
                    break;
                }

                if (IsPortFree(port) && IsPortFree(port + 1))
                {
                    if (i > 0)
                    {
                        Logger.Log($"Ports {preferred}/{preferred + 1} are in use by another app. Using {port}/{port + 1}.");
                    }

                    return port;
                }
            }

            return preferred;
        }

        private static bool IsPortFree(int port)
        {
            try
            {
                var listener = System.Net.Sockets.TcpListener.Create(port);
                // Not exclusive: an exclusive bind also fails on our own lingering (TIME_WAIT) connections. Another
                // app listening on the port still makes a normal bind fail.
                listener.Server.ExclusiveAddressUse = false;
                listener.Start();
                listener.Stop();
                return true;
            }
            catch (System.Net.Sockets.SocketException)
            {
                return false;
            }
        }

        private static bool unobservedHooked;

        /// <summary>Called after MWB (re)opens its sockets. Cheap when nothing changed.</summary>
        internal static void EnsureStarted(int tcpPort)
        {
            string pairingKey = Encryption.MyKey;
            string machineName = Common.MachineName;

            // Key stretching and certificate loading take a moment. Keep them off the UI thread.
            _ = Task.Run(() =>
            {
                try
                {
                    P2PLog.Sink = line => Logger.Log(line);
                    if (!unobservedHooked)
                    {
                        unobservedHooked = true;
                        TaskScheduler.UnobservedTaskException += (_, e) => Logger.Log($"Background task failed: {e.Exception.GetBaseException().GetType().Name}: {e.Exception.GetBaseException().Message}");
                    }

                    P2PConfig config = P2PConfig.Load(ConfigPath);
                    if (string.IsNullOrWhiteSpace(pairingKey) || !config.TryGetRelayUri(out Uri relay))
                    {
                        PeerTunnel.Stop();
                        return;
                    }

                    PeerTunnel.Start(new TunnelOptions
                    {
                        RelayUrl = relay,
                        PairingKey = pairingKey,
                        MachineName = machineName,
                        MessagePort = tcpPort + 1,
                        ClipboardPort = tcpPort,
                        DataDirectory = DataDirectory,

                        // A new direct link to a PC with the same code: put it in the layout (unless the user
                        // removed it) so MWB dials it. MWB only connects to PCs listed in its layout.
                        PeerConnected = name => Common.DoSomethingInUIThread(() => OnPeerLinked(name)),
                    });
                }
                catch (Exception e)
                {
                    Logger.Log(e);
                }
            });
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> SeenOnLan = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// A PC with our code connected over the local network (it added us by name). Put it in the layout here too, as for
        /// internet links, so nobody has to set up both PCs. Once per run, so removing it isn't undone by its next heartbeat.
        /// </summary>
        internal static void OnLanPeer(string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || Common.RunOnLogonDesktop || Common.RunOnScrSaverDesktop
                || name.Equals(Common.MachineName?.Trim(), StringComparison.OrdinalIgnoreCase)
                || !SeenOnLan.TryAdd(name, true) || MachineStuff.InMachineMatrix(name))
            {
                return;
            }

            Common.DoSomethingInUIThread(() => OnPeerLinked(name));
        }

        private static void OnPeerLinked(string name)
        {
            try
            {
                if (!P2PConfig.Load(ConfigPath).IsIgnored(name) && TryAddToLayout(name, -1))
                {
                    Logger.Log($"Added {Logger.MaskName(name)} to the layout: it linked with the same code.");
                }

                MachineStuff.UpdateClientSockets("P2P link up");
            }
            catch (Exception e)
            {
                Logger.Log(e);
            }
        }

        /// <summary>
        /// Puts a PC in the layout: in the given spot if it's free, otherwise the first free spot. Also makes sure
        /// this PC is in the layout. Returns false if it's already there or the layout is full. UI thread only.
        /// </summary>
        internal static bool TryAddToLayout(string name, int preferredSlot)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string[] slots = new string[MachineStuff.MAX_MACHINE];
            string[] current = MachineStuff.MachineMatrix ?? Array.Empty<string>();
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = i < current.Length ? current[i]?.Trim() ?? string.Empty : string.Empty;
            }

            bool changed = false;
            string me = Common.MachineName?.Trim() ?? string.Empty;
            if (me.Length > 0 && !Array.Exists(slots, s => s.Equals(me, StringComparison.OrdinalIgnoreCase)))
            {
                int free = Array.FindIndex(slots, string.IsNullOrEmpty);
                if (free >= 0)
                {
                    slots[free] = me;
                    changed = true;
                }
            }

            bool added = false;
            if (!Array.Exists(slots, s => s.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                int slot = preferredSlot >= 0 && preferredSlot < slots.Length && string.IsNullOrEmpty(slots[preferredSlot])
                    ? preferredSlot
                    : Array.FindIndex(slots, string.IsNullOrEmpty);
                if (slot >= 0)
                {
                    slots[slot] = name;
                    added = changed = true;
                }
            }

            if (changed)
            {
                MachineStuff.MachineMatrix = slots;
                MachineStuff.SendMachineMatrix();
            }

            return added;
        }

        /// <summary>Removes or restores a PC from the "don't add automatically" list.</summary>
        internal static void SetIgnored(string name, bool ignored)
        {
            var config = P2PConfig.Load(ConfigPath);
            config.IgnoredPeers.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
            if (ignored)
            {
                config.IgnoredPeers.Add(name);
            }

            config.Save(ConfigPath);
        }

        internal static void Stop()
        {
            try
            {
                PeerTunnel.Stop();
            }
            catch (Exception e)
            {
                Logger.Log(e);
            }
        }
    }
}
