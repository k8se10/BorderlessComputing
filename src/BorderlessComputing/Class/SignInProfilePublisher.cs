// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

using BorderlessComputing.P2P;
using BorderlessComputing.SecureDesktop;
using MouseWithoutBorders.Core;

// Borderless Computing: new file. This app only runs while its user is signed in, so before the first sign-in after a
// boot nothing here can connect. The Secure Desktop service runs a small agent then (see SignInSupervisor). This hands
// the service what the agent needs (pairing code, PC name and ID, layout, relay), at start and whenever it changes.
namespace MouseWithoutBorders.Class
{
    internal static class SignInProfilePublisher
    {
        private const long CheckEveryMs = 5000;
        private const long RetryAfterMs = 30_000;

        private static long nextCheck;
        private static int busy;
        private static byte[] lastSent;
        private static string lastProblem;

        /// <summary>Called about once a second from the UI timer. Cheap when nothing changed.</summary>
        internal static void Tick()
        {
            long now = Environment.TickCount64;
            if (now < nextCheck || busy != 0)
            {
                return;
            }

            nextCheck = now + CheckEveryMs;
            SignInProfile profile = Build();
            if (profile == null)
            {
                return;
            }

            busy = 1;
            _ = Task.Run(() =>
            {
                try
                {
                    AddConnectionSettings(profile);
                    Publish(profile);
                }
                catch (Exception e)
                {
                    Report($"couldn't update it ({e.GetType().Name})");
                    nextCheck = Environment.TickCount64 + RetryAfterMs;
                }
                finally
                {
                    System.Threading.Volatile.Write(ref busy, 0);
                }
            });
        }

        /// <summary>The current settings, or null while there's no usable pairing code yet.</summary>
        private static SignInProfile Build()
        {
            if (!Setting.Values.SecureDesktopControl)
            {
                return new SignInProfile { Enabled = false };
            }

            string key = Encryption.MyKey;
            if (Encryption.KeyCorrupted || string.IsNullOrWhiteSpace(key) || key.Length < SignInProfile.MinKeyLength || string.IsNullOrWhiteSpace(Common.MachineName))
            {
                return null;
            }

            return new SignInProfile
            {
                Enabled = true,
                PairingKey = key,
                MachineName = Common.MachineName.Trim(),
                MachineId = (uint)Common.MachineID,
                TcpPort = Setting.Values.TcpPort,
                OneRow = Setting.Values.MatrixOneRow,
                Layout = (MachineStuff.MachineMatrix ?? []).Take(MachineStuff.MAX_MACHINE).Select(n => n?.Trim() ?? string.Empty).ToArray(),
            };
        }

        private static void AddConnectionSettings(SignInProfile profile)
        {
            if (!profile.Enabled)
            {
                return;
            }

            P2PConfig config = P2PConfig.Load(P2PIntegration.ConfigPath);
            profile.RelayEnabled = config.TryGetRelayUri(out Uri relay);
            profile.RelayUrl = profile.RelayEnabled ? relay.AbsoluteUri : string.Empty;

            string[][] mappings = SocketStuff.GetName2IpMappingLines(Setting.Values.Name2IpPolicyList, Setting.Values.Name2IP)
                .Select(line => line.Split(SocketStuff.BlankSeparator, StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length >= 2 && IPAddress.TryParse(parts[1], out _))
                .ToArray();
            foreach (string name in profile.Layout.Where(n => n.Length > 0 && !n.Equals(profile.MachineName, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                profile.Peers.Add(new SignInPeer
                {
                    Name = name,
                    Addresses = mappings.Where(m => m[0].Equals(name, StringComparison.OrdinalIgnoreCase)).Select(m => m[1]).Distinct().Take(8).ToArray(),
                });
            }
        }

        private static void Publish(SignInProfile profile)
        {
            byte[] json = profile.Serialize();
            if (lastSent != null && json.AsSpan().SequenceEqual(lastSent))
            {
                return;
            }

            if (!SecureDesktopClient.Installed)
            {
                Report("the Secure Desktop service isn't installed");
                nextCheck = Environment.TickCount64 + RetryAfterMs;
                return;
            }

            using var control = new NamedPipeClientStream(".", SecureDesktopProtocol.ControlPipe, PipeDirection.InOut);
            control.Connect(2000);

            // Only hand the pairing code to the service, not to another program that took its pipe name.
            if (!SecureDesktopProtocol.IsServicePipe(control.SafePipeHandle))
            {
                Report("the pipe doesn't belong to the service");
                nextCheck = Environment.TickCount64 + RetryAfterMs;
                return;
            }

            var message = new byte[5 + json.Length];
            message[0] = SecureDesktopProtocol.SetProfile;
            BitConverter.TryWriteBytes(message.AsSpan(1), json.Length);
            json.CopyTo(message, 5);
            control.Write(message, 0, message.Length);
            if (control.ReadByte() != 1)
            {
                // A service from an older version, or this session isn't on the PC's screen right now.
                Report("the service refused it");
                nextCheck = Environment.TickCount64 + RetryAfterMs;
                return;
            }

            lastSent = json;
            lastProblem = null;
            Logger.Log(profile.Enabled ? "Sign-in screen: this PC can be signed in to from your other PCs." : "Sign-in screen: control from other PCs is off.");
        }

        private static void Report(string problem)
        {
            if (problem != lastProblem)
            {
                lastProblem = problem;
                Logger.Log($"Sign-in screen: not set up: {problem}.");
            }
        }
    }
}
