// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace BorderlessComputing.P2P;

internal static class CandidateType
{
    public const string Host = "host";
    public const string ServerReflexive = "srflx";
}

/// <summary>An address a peer might be reachable at. Sent to the other peer in the authenticated offer/answer.</summary>
internal sealed record Candidate(string Type, string Endpoint)
{
    public IPEndPoint? Parse() => IPEndPoint.TryParse(Endpoint, out var ep) ? ep : null;
}

/// <summary>
/// How this side's NAT maps ports, learned by asking the STUN server on two different ports.
/// Independent mapping ("cone") is punchable directly. Dependent mapping ("symmetric") needs the other side
/// to predict our next port from <see cref="Mapped"/> and <see cref="PortDelta"/>.
/// </summary>
internal sealed record NatInfo(bool Known, bool MappingIndependent, string? Mapped, int PortDelta);

internal sealed record PeerAddresses(List<Candidate> Candidates, NatInfo Nat, string? CertificateHash = null);

internal static class CandidateGatherer
{
    public const string StunHost = "stun.cloudflare.com";

    public static async Task<PeerAddresses> GatherAsync(PunchSocket socket, CancellationToken cancellationToken)
    {
        var candidates = new List<Candidate>();
        foreach (var address in LocalAddresses())
        {
            if (address.AddressFamily == AddressFamily.InterNetworkV6 && !socket.SupportsIPv6)
            {
                continue;
            }

            candidates.Add(new Candidate(CandidateType.Host, new IPEndPoint(address, socket.LocalPort).ToString()));
        }

        NatInfo nat = new(false, false, null, 0);
        try
        {
            IPAddress[] servers = await Dns.GetHostAddressesAsync(StunHost, cancellationToken).ConfigureAwait(false);
            IPAddress? v4 = servers.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (v4 != null)
            {
                var first = await socket.QueryStunAsync(new IPEndPoint(v4, 3478), TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
                var second = await socket.QueryStunAsync(new IPEndPoint(v4, 443), TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
                if (first != null)
                {
                    AddUnique(candidates, new Candidate(CandidateType.ServerReflexive, first.ToString()));
                }

                if (second != null)
                {
                    AddUnique(candidates, new Candidate(CandidateType.ServerReflexive, second.ToString()));
                }

                if (first != null && second != null)
                {
                    bool independent = first.Equals(second);
                    nat = new NatInfo(true, independent, second.ToString(), second.Port - first.Port);
                }
                else if (first != null)
                {
                    nat = new NatInfo(false, true, first.ToString(), 0);
                }
            }

            IPAddress? v6 = servers.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6);
            if (v6 != null && socket.SupportsIPv6 && candidates.Any(c => c.Type == CandidateType.Host && c.Parse()?.AddressFamily == AddressFamily.InterNetworkV6))
            {
                var mapped6 = await socket.QueryStunAsync(new IPEndPoint(v6, 3478), TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
                if (mapped6 != null)
                {
                    AddUnique(candidates, new Candidate(CandidateType.ServerReflexive, mapped6.ToString()));
                }
            }
        }
        catch (SocketException e)
        {
            P2PLog.Info($"STUN lookup failed: {e.SocketErrorCode}. Only local addresses will be offered.");
        }

        P2PLog.Info($"Gathered {candidates.Count} candidates. NAT mapping: {(nat.Known ? (nat.MappingIndependent ? "independent (cone)" : $"dependent (symmetric, delta {nat.PortDelta})") : "unknown")}.");
        return new PeerAddresses(candidates, nat);
    }

    /// <summary>Where to send punches for a peer: its candidates, plus predicted ports if its NAT is symmetric.</summary>
    public static List<IPEndPoint> PunchTargets(PeerAddresses peer, int maxPredicted = 160)
    {
        var targets = new List<IPEndPoint>();
        foreach (var candidate in peer.Candidates)
        {
            if (candidate.Parse() is { } ep && !targets.Contains(ep))
            {
                targets.Add(ep);
            }
        }

        if (peer.Nat is { Known: true, MappingIndependent: false, Mapped: not null } && IPEndPoint.TryParse(peer.Nat.Mapped, out var last))
        {
            // A symmetric NAT gives each new destination a new port, usually stepping by a fixed delta.
            // The peer's mapping towards us is likely a few steps past the last one STUN saw.
            int delta = peer.Nat.PortDelta is 0 or > 64 or < -64 ? 1 : peer.Nat.PortDelta;
            var predicted = new List<int>();
            for (int step = 1; step <= 32; step++)
            {
                predicted.Add(last.Port + (delta * step));
            }

            for (int offset = -16; offset <= 112 && predicted.Count < maxPredicted; offset++)
            {
                predicted.Add(last.Port + offset);
            }

            foreach (int port in predicted.Distinct().Where(p => p is > 1024 and <= 65535).Take(maxPredicted))
            {
                var ep = new IPEndPoint(last.Address, port);
                if (!targets.Contains(ep))
                {
                    targets.Add(ep);
                }
            }
        }

        return targets;
    }

    /// <summary>Lower is better. Same-LAN first, then IPv6, then public IPv4 mappings, then guesses.</summary>
    public static int Rank(IPEndPoint endpoint, PeerAddresses peer)
    {
        var candidate = peer.Candidates.FirstOrDefault(c => c.Parse()?.Equals(endpoint) == true);
        bool v6 = endpoint.AddressFamily == AddressFamily.InterNetworkV6;
        return candidate?.Type switch
        {
            CandidateType.Host when !v6 => 0,
            CandidateType.Host => 1,
            CandidateType.ServerReflexive when v6 => 2,
            CandidateType.ServerReflexive => 3,
            _ => 4, // Learned from the peer's own packet or a predicted port.
        };
    }

    internal static IEnumerable<IPAddress> LocalAddresses()
    {
        NetworkInterface[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            yield break;
        }

        foreach (var nic in interfaces)
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                var address = unicast.Address;
                if (IPAddress.IsLoopback(address)
                    || address.IsIPv6LinkLocal
                    || address.IsIPv6Multicast
                    || (address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is [169, 254, ..]))
                {
                    continue;
                }

                yield return address;
            }
        }
    }

    private static void AddUnique(List<Candidate> candidates, Candidate candidate)
    {
        if (!candidates.Any(c => c.Endpoint == candidate.Endpoint))
        {
            candidates.Add(candidate);
        }
    }
}
