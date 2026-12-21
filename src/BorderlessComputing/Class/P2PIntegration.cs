// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.IO;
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
        private static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BorderlessComputing");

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
                    P2PConfig config = P2PConfig.Load(Path.Combine(DataDirectory, "p2p.json"));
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

                        // A new direct link: let MWB dial any machine in its matrix that isn't connected yet.
                        PeerConnected = _ => MachineStuff.UpdateClientSockets("P2P link up"),
                    });
                }
                catch (Exception e)
                {
                    Logger.Log(e);
                }
            });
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
