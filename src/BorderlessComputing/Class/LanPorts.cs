// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Linq;

namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Borderless Computing: which port another PC on the local network listens on. A PC whose normal ports are taken by
    /// another app moves up in steps of 100 (P2PIntegration.ChooseTcpPort). Upstream dialled this PC's own port, so two PCs
    /// on different ports never connected. Ports here are MWB's base port: clipboard on it, messages on the next one.
    /// </summary>
    internal static class LanPorts
    {
        internal const int Step = 100;
        internal const int Count = 10;

        private static readonly object Gate = new();
        private static readonly Dictionary<string, int> Known = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> Attempts = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<(string Machine, int Port)> Refused = new();

        /// <summary>
        /// Every port to try, most likely first: the one that worked, otherwise the lowest that hasn't turned out to be
        /// something else. Then the rest from the bottom up (a dropped connection can look like something else).
        /// </summary>
        internal static IReadOnlyList<int> Candidates(string machine, int basePort)
        {
            string key = Key(machine);
            lock (Gate)
            {
                IEnumerable<int> all = Enumerable.Range(0, Count).Select(i => basePort + (i * Step)).Where(p => p > 0 && p < 65535);
                int first = Known.TryGetValue(key, out int known) ? known : all.OrderBy(p => Refused.Contains((key, p)) ? 1 : 0).First();
                return all.Where(p => p != first).Prepend(first).ToList();
            }
        }

        /// <summary>The port for the next attempt: the likeliest one every other time, the others in turn in between.</summary>
        internal static int Next(string machine, string address, int basePort)
        {
            IReadOnlyList<int> ports = Candidates(machine, basePort);
            string key = Key(machine) + "|" + address;
            lock (Gate)
            {
                int attempt = Attempts.GetValueOrDefault(key);
                Attempts[key] = attempt + 1;
                return attempt % 2 == 0 || ports.Count == 1 ? ports[0] : ports[1 + (attempt / 2 % (ports.Count - 1))];
            }
        }

        /// <summary>The PC proved it has our code on this port.</summary>
        internal static void Worked(string machine, int port)
        {
            string key = Key(machine);
            lock (Gate)
            {
                Known[key] = port;
                Refused.Remove((key, port));
                foreach (string attempt in Attempts.Keys.Where(k => k.StartsWith(key + "|", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    Attempts.Remove(attempt);
                }
            }
        }

        /// <summary>Something answered on this port that isn't our app with our code. True the first time.</summary>
        internal static bool NotOurs(string machine, int port)
        {
            string key = Key(machine);
            lock (Gate)
            {
                if (Known.TryGetValue(key, out int known) && known == port)
                {
                    Known.Remove(key);
                }

                return Refused.Add((key, port));
            }
        }

        /// <summary>The sockets were reopened (a new code, for example): give every port another chance.</summary>
        internal static void Forgive()
        {
            lock (Gate)
            {
                Refused.Clear();
                Attempts.Clear();
            }
        }

        private static string Key(string machine) => (machine ?? string.Empty).Trim().ToUpperInvariant();
    }
}
