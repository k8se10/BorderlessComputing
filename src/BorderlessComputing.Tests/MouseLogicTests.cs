// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using MouseWithoutBorders.Class;

namespace BorderlessComputing.Tests;

[TestClass]
public class HoldStateTests
{
    private const nint Game = 1, Desktop = 2;

    [TestMethod]
    public void AFlickeringPointerDoesNotFlipTheAnswer()
    {
        // What the drawn pointer did to a game: hidden, shown, hidden, shown, on every check.
        var hold = new HoldState();
        Assert.IsTrue(hold.Update(0, Game, true));
        for (int i = 1; i < 100; i++)
        {
            Assert.IsTrue(hold.Update(i * 40, Game, i % 2 == 0), $"let go at check {i}");
        }
    }

    [TestMethod]
    public void LettingGoTakesAMoment()
    {
        var hold = new HoldState();
        hold.Update(0, Game, true);
        Assert.IsTrue(hold.Update(1000, Game, false));
        Assert.IsTrue(hold.Update(1200, Game, false));
        Assert.IsFalse(hold.Update(1250, Game, false));
    }

    [TestMethod]
    public void AltTabLetsGoAtOnce()
    {
        var hold = new HoldState();
        hold.Update(0, Game, true);
        Assert.IsFalse(hold.Update(40, Desktop, false));
    }
}

[TestClass]
public class RecentreDetectorTests
{
    [TestMethod]
    public void AGameThatRecentresIsNoticedAndHeld()
    {
        var d = new RecentreDetector();
        long now = 0;
        int x = 960;
        for (int i = 0; i < 20 && !d.Held; i++)
        {
            d.Sample(960, 540, now += 16);
            d.Sent(x += 25, 540);
        }

        Assert.IsTrue(d.Held);

        // Movement only from here on: 250 packets a second into a game drawing 30 frames a second.
        for (int i = 1; i <= 500; i++)
        {
            d.SentRelative(6, 0);
            d.Sample(960 + (i % 8 * 6), 540, now += 4);
            Assert.IsTrue(d.Held, $"let go after {i} moves");
        }
    }

    [TestMethod]
    public void AMenuReleasesIt()
    {
        var d = new RecentreDetector();
        long now = 0;
        for (int i = 1; i < 20; i++)
        {
            d.Sample(960, 540, now += 16);
            d.Sent(960 + (i * 25), 540);
        }

        Assert.IsTrue(d.Held);
        for (int i = 1; i <= RecentreDetector.QuietMovesToRelease; i++)
        {
            d.SentRelative(5, 0);
            d.Sample(960 + (i * 5), 540, now += 4);
        }

        Assert.IsFalse(d.Held);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(6)]
    public void OrdinaryUseIsNotAGame(int packetsLate)
    {
        // Injected movement can take a few packets to show.
        var d = new RecentreDetector();
        var sent = new List<(int X, int Y)> { (100, 100) };
        for (int i = 0; i < 2000; i++)
        {
            (int px, int py) = sent[Math.Max(0, sent.Count - 1 - packetsLate)];
            d.Sample(px, py, i * 4);
            var next = (X: 960 + (int)(800 * Math.Sin(i / 40.0)), Y: 540 + (int)(400 * Math.Cos(i / 23.0)));
            sent.Add(next);
            d.Sent(next.X, next.Y);
            Assert.IsFalse(d.Held, $"packet {i}");
        }
    }
}

[TestClass]
public class MoveMergeTests
{
    [TestMethod]
    public void RelativeMovementIsNeverLost()
    {
        var random = new Random(7);
        int x = MoveMerge.Encode(0), y = MoveMerge.Encode(0), sumX = 0, sumY = 0;
        for (int i = 0; i < 1000; i++)
        {
            int dx = random.Next(-40, 41), dy = random.Next(-40, 41);
            sumX += dx;
            sumY += dy;
            Assert.IsTrue(MoveMerge.TryMerge(ref x, ref y, MoveMerge.Encode(dx), MoveMerge.Encode(dy)));
        }

        Assert.AreEqual((sumX, sumY), (MoveMerge.Decode(x), MoveMerge.Decode(y)));
        Assert.IsTrue(MoveMerge.IsRelative(x, y));
    }

    [TestMethod]
    public void TheNewestPositionWinsAndKindsDoNotMix()
    {
        int x = 100, y = 200;
        Assert.IsTrue(MoveMerge.TryMerge(ref x, ref y, 65535, 0));
        Assert.AreEqual((65535, 0), (x, y));
        Assert.IsFalse(MoveMerge.TryMerge(ref x, ref y, MoveMerge.Encode(1), MoveMerge.Encode(1)));
        Assert.AreEqual((65535, 0), (x, y));
    }
}
