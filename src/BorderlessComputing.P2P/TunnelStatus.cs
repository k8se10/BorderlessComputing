// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

namespace BorderlessComputing.P2P;

/// <summary>A snapshot of the P2P transport for display.</summary>
public sealed record TunnelStatus(bool Running, bool RelayConnected, string NatSummary, IReadOnlyList<TunnelPeerStatus> Peers)
{
    public static readonly TunnelStatus Off = new(false, false, "Internet connection is off.", []);
}

public sealed record TunnelPeerStatus(string Name, bool Linked, string Path);
