// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net;
using System.Text;

namespace BorderlessComputing.P2P.Tests;

[TestClass]
public sealed class StunTests
{
    [TestMethod]
    [DataRow("203.0.113.9", 54321)]
    [DataRow("2001:db8::1234", 3478)]
    public void BindingResponseRoundTrips(string ip, int port)
    {
        Stun.BuildBindingRequest(out byte[] transactionId);
        var mapped = new IPEndPoint(IPAddress.Parse(ip), port);
        byte[] response = Stun.BuildBindingResponse(transactionId, mapped);

        Assert.IsTrue(Stun.IsStun(response));
        Assert.IsTrue(Stun.TryParseBindingResponse(response, transactionId, out var parsed));
        Assert.AreEqual(mapped, parsed);
    }

    [TestMethod]
    public void RejectsWrongTransactionAndGarbage()
    {
        Stun.BuildBindingRequest(out byte[] transactionId);
        byte[] response = Stun.BuildBindingResponse(transactionId, new IPEndPoint(IPAddress.Loopback, 1));
        Assert.IsFalse(Stun.TryParseBindingResponse(response, new byte[12], out _));
        Assert.IsFalse(Stun.IsStun(Encoding.ASCII.GetBytes("BCP1 not a stun message")));
    }
}

[TestClass]
public sealed class SignalEnvelopeTests
{
    private static readonly byte[] Key = PairingSecrets.FromPairingKey("correct horse battery staple").SignalKey;

    [TestMethod]
    public void VerifiesAndReadsBody()
    {
        var envelope = SignalEnvelope.Create(Key, "device-a-000000000", "device-b-000000000", "offer", "s1", new { Value = 42 });
        Assert.IsTrue(envelope.Verify(Key, "device-a-000000000", "device-b-000000000", new ReplayGuard(), DateTimeOffset.UtcNow));
        StringAssert.Contains(envelope.Body, "42");
    }

    [TestMethod]
    public void RejectsTamperingWrongKeyWrongPeersReplayAndStale()
    {
        var now = DateTimeOffset.UtcNow;
        var envelope = SignalEnvelope.Create(Key, "device-a-000000000", "device-b-000000000", "offer", "s1", new { Value = 1 });
        var otherKey = PairingSecrets.FromPairingKey("a different pairing key").SignalKey;

        Assert.IsFalse(envelope.Verify(otherKey, "device-a-000000000", "device-b-000000000", new ReplayGuard(), now), "wrong key");
        Assert.IsFalse(envelope.Verify(Key, "device-c-000000000", "device-b-000000000", new ReplayGuard(), now), "spoofed sender");
        Assert.IsFalse(envelope.Verify(Key, "device-a-000000000", "device-b-000000000", new ReplayGuard(), now.AddMinutes(5)), "stale");

        var guard = new ReplayGuard();
        Assert.IsTrue(envelope.Verify(Key, "device-a-000000000", "device-b-000000000", guard, now));
        Assert.IsFalse(envelope.Verify(Key, "device-a-000000000", "device-b-000000000", guard, now), "replay");

        envelope.Body = envelope.Body.Replace("1", "2", StringComparison.Ordinal);
        Assert.IsFalse(envelope.Verify(Key, "device-a-000000000", "device-b-000000000", new ReplayGuard(), now), "tampered");
    }
}

[TestClass]
public sealed class PairingAndPunchTests
{
    [TestMethod]
    public void RoomIdIsStableHexAndKeyDependent()
    {
        var a = PairingSecrets.FromPairingKey("pairing-key-one");
        var b = PairingSecrets.FromPairingKey("pairing-key-one");
        var c = PairingSecrets.FromPairingKey("pairing-key-two");
        Assert.AreEqual(a.RoomId, b.RoomId);
        Assert.AreNotEqual(a.RoomId, c.RoomId);
        Assert.AreEqual(64, a.RoomId.Length);
        Assert.IsTrue(a.RoomId.All(ch => ch is (>= '0' and <= '9') or (>= 'a' and <= 'f')));
    }

    [TestMethod]
    public void PunchPacketsAuthenticate()
    {
        byte[] key = new byte[32];
        byte[] otherKey = Enumerable.Repeat((byte)7, 32).ToArray();
        byte[] session = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        byte[] packet = HolePuncher.BuildPacket(key, session, 1);

        Assert.IsTrue(HolePuncher.TryReadPacket(key, session, packet, out byte type));
        Assert.AreEqual(1, type);
        Assert.IsFalse(HolePuncher.TryReadPacket(otherKey, session, packet, out _));
        Assert.IsFalse(HolePuncher.TryReadPacket(key, new byte[16], packet, out _));
        packet[^1] ^= 1;
        Assert.IsFalse(HolePuncher.TryReadPacket(key, session, packet, out _));
    }

    [TestMethod]
    public void PredictsPortsForSymmetricNat()
    {
        var peer = new PeerAddresses(
            [new Candidate(CandidateType.ServerReflexive, "198.51.100.5:40002")],
            new NatInfo(Known: true, MappingIndependent: false, Mapped: "198.51.100.5:40002", PortDelta: 2));
        var targets = CandidateGatherer.PunchTargets(peer);

        CollectionAssert.Contains(targets, new IPEndPoint(IPAddress.Parse("198.51.100.5"), 40004));
        CollectionAssert.Contains(targets, new IPEndPoint(IPAddress.Parse("198.51.100.5"), 40064));
        Assert.IsTrue(targets.Count <= 161);
        Assert.IsTrue(targets.All(t => t.Address.Equals(IPAddress.Parse("198.51.100.5"))));
    }

    [TestMethod]
    public void ConeNatGetsNoPredictions()
    {
        var peer = new PeerAddresses(
            [new Candidate(CandidateType.Host, "192.168.1.20:5000"), new Candidate(CandidateType.ServerReflexive, "198.51.100.5:6000")],
            new NatInfo(true, true, "198.51.100.5:6000", 0));
        Assert.AreEqual(2, CandidateGatherer.PunchTargets(peer).Count);
        Assert.AreEqual(0, CandidateGatherer.Rank(new IPEndPoint(IPAddress.Parse("192.168.1.20"), 5000), peer));
        Assert.AreEqual(3, CandidateGatherer.Rank(new IPEndPoint(IPAddress.Parse("198.51.100.5"), 6000), peer));
    }

    [TestMethod]
    public void TunnelAddressesAreRecognised()
    {
        Assert.IsTrue(PeerTunnel.IsTunnelAddress(IPAddress.Parse("127.77.0.1")));
        Assert.IsTrue(PeerTunnel.IsTunnelAddress(IPAddress.Parse("::ffff:127.77.0.1")), "dual-stack listeners report mapped addresses");
        Assert.IsFalse(PeerTunnel.IsTunnelAddress(IPAddress.Parse("127.0.0.1")));
        Assert.IsFalse(PeerTunnel.IsTunnelAddress(IPAddress.Parse("192.168.1.1")));
    }
}
