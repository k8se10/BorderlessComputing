// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

// Borderless Computing: watches what the user would notice (which PC is active, which PCs are connected) and turns
// it into sounds, the switch glow and the tray icon state (v0.5.4). It runs on its own background thread and only
// reads state that MWB already keeps, so the input hooks and the socket threads do no extra work.
using System;
using System.Collections.Generic;
using System.Threading;

using BorderlessComputing.P2P;
using BorderlessComputing.UI.Engine;
using MouseWithoutBorders.Core;

using Thread = System.Threading.Thread;

namespace MouseWithoutBorders.Class
{
    internal static class Feedback
    {
        private const int ConnectionPollMs = 500;
        private const int SettleMs = 3000; // A PC must stay gone (or back) this long before it gets a sound.

        private static readonly Dictionary<string, (bool Connected, long Since, bool? Announced)> Peers = new(StringComparer.OrdinalIgnoreCase);
        private static Thread thread;
        private static long controlArrivedAt;

        /// <summary>1-4: the layout slot of the PC being controlled from here; 0 when it's this PC.</summary>
        internal static volatile int ActiveSlot;

        /// <summary>The name of the PC being controlled from here, or null when it's this PC.</summary>
        internal static volatile string ActiveName;

        /// <summary>True while a PC in the layout is still being reached.</summary>
        internal static volatile bool AnyConnecting;

        internal static void EnsureStarted()
        {
            if (thread != null || Common.RunOnLogonDesktop || Common.RunOnScrSaverDesktop)
            {
                return;
            }

            thread = new Thread(Run) { IsBackground = true, Name = "BC feedback", Priority = ThreadPriority.BelowNormal };
            thread.Start();
        }

        /// <summary>Another PC switched to this one (PackageType.MachineSwitched). Called on a socket thread: cheap.</summary>
        internal static void ControlArrived() => Interlocked.Exchange(ref controlArrivedAt, Environment.TickCount64);

        /// <summary>The clipboard or a file arrived from another PC.</summary>
        internal static void ClipboardArrived(bool file)
        {
            // Text and images are pushed to every PC when you copy; only sound where you are. Files are always for here.
            if (file || Common.DesMachineID == Common.MachineID)
            {
                Sounds.Play(file ? SoundKind.File : SoundKind.Clipboard);
            }
        }

        private static void Run()
        {
            ID lastActive = Common.DesMachineID;
            long nextConnectionPoll = 0;
            long lastArrival = 0;
            while (true)
            {
                try
                {
                    Thread.Sleep(15);
                    long now = Environment.TickCount64;

                    // Another PC handed control to this one.
                    long arrived = Interlocked.Read(ref controlArrivedAt);
                    if (arrived != lastArrival)
                    {
                        lastArrival = arrived;
                        SwitchCue.ShowSoon();
                    }

                    // The PC this one controls changed: the pointer crossed (or a hotkey switched).
                    ID active = Common.DesMachineID;
                    if (active != lastActive)
                    {
                        bool backHere = active == Common.MachineID;
                        bool byRemote = backHere && now - arrived < 400; // Another PC took us over: it plays its own tick.
                        if (!byRemote && active != ID.ALL && lastActive != ID.ALL)
                        {
                            Sounds.Play(SoundKind.Switch);
                        }

                        if (backHere && !byRemote && lastActive != ID.ALL)
                        {
                            SwitchCue.ShowSoon();
                        }

                        lastActive = active;
                        UpdateActive(active);
                    }

                    if (now >= nextConnectionPoll)
                    {
                        nextConnectionPoll = now + ConnectionPollMs;
                        PollConnections(now);
                        UpdateActive(active);
                    }
                }
                catch (Exception e)
                {
                    Logger.Log($"Feedback: {e.Message}");
                    Thread.Sleep(1000);
                }
            }
        }

        private static void UpdateActive(ID active)
        {
            if (active == Common.MachineID || active == ID.ALL || active == ID.NONE)
            {
                ActiveSlot = 0;
                ActiveName = null;
                return;
            }

            string name = MachineStuff.NameFromID(active);
            string[] matrix = MachineStuff.MachineMatrix ?? Array.Empty<string>();
            int slot = 0;
            for (int i = 0; i < matrix.Length; i++)
            {
                if (name != null && name.Equals(matrix[i]?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    slot = i + 1;
                }
            }

            ActiveSlot = slot;
            ActiveName = name;
        }

        private static void PollConnections(long now)
        {
            string me = Common.MachineName?.Trim() ?? string.Empty;
            string[] matrix = MachineStuff.MachineMatrix ?? Array.Empty<string>();
            TunnelStatus tunnel = PeerTunnel.GetStatus();
            bool connecting = false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in matrix)
            {
                string name = raw?.Trim();
                if (string.IsNullOrEmpty(name) || name.Equals(me, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                seen.Add(name);
                DeviceState state = UiEngineAdapter.DescribeDevice(name, me, tunnel).State;
                connecting |= state == DeviceState.Connecting;
                bool up = state == DeviceState.Connected;
                if (!Peers.TryGetValue(name, out var p))
                {
                    // First sight: a PC that's down counts as already announced (no sound); one that's up gets
                    // its "connected" sound once it has stayed up briefly.
                    Peers[name] = (up, now, up ? null : false);
                    continue;
                }

                if (p.Connected != up)
                {
                    Peers[name] = (up, now, p.Announced);
                    continue;
                }

                // Only a settled change from what was last played makes a sound, so a link that drops and comes
                // straight back (a reconnect) stays quiet.
                if (p.Announced != up && now - p.Since >= (up ? 600 : SettleMs))
                {
                    Sounds.Play(up ? SoundKind.Connected : SoundKind.Disconnected);
                    Peers[name] = (up, p.Since, up);
                }
            }

            foreach (string gone in new List<string>(Peers.Keys))
            {
                if (!seen.Contains(gone))
                {
                    Peers.Remove(gone);
                }
            }

            AnyConnecting = connecting;
        }
    }
}
