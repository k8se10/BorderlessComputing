// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using MouseWithoutBorders.Class;

using static MouseWithoutBorders.Class.ScreenWrap;

namespace BorderlessComputing.Tests;

[TestClass]
public class ScreenWrapTests
{
    // The arrangement in the README's screenshot: three screens on the desktop, SIM-PC to the right, the laptop below.
    private static readonly Area[] Readme =
    [
        new("DESKTOP", 0, 0, 2560, 1440), new("DESKTOP", 2560, 360, 4480, 1440), new("DESKTOP", 447, 1440, 3007, 3040),
        new("SIM-PC", 4480, 360, 6400, 1440), new("LAPTOP", 447, 3040, 2367, 4240),
    ];

    private static (string Pc, long X, long Y)? Wrap(Area[] screens, string from, long x, long y, int sx, int sy) =>
        TryWrap(screens, from, x, y, sx, sy, out Area target, out long toX, out long toY) ? (target.Pc, toX, toY) : null;

    [TestMethod]
    public void PastTheLastPcIsTheFirst() => Assert.AreEqual(("DESKTOP", 0L, 800L), Wrap(Readme, "SIM-PC", 6399, 800, 1, 0));

    [TestMethod]
    public void AndBackAgain() => Assert.AreEqual(("SIM-PC", 6399L, 800L), Wrap(Readme, "desktop", 0, 800, -1, 0));

    [TestMethod]
    public void TopAndBottomWrapToo()
    {
        Assert.AreEqual(("DESKTOP", 1000L, 0L), Wrap(Readme, "LAPTOP", 1000, 4239, 0, 1));
        Assert.AreEqual(("LAPTOP", 1000L, 4239L), Wrap(Readme, "DESKTOP", 1000, 0, 0, -1));
    }

    [TestMethod]
    public void AShorterFarScreenIsEnteredAtItsNearestPoint() => Assert.AreEqual(("SIM-PC", 6399L, 360L), Wrap(Readme, "DESKTOP", 0, 50, -1, 0));

    [TestMethod]
    public void AScreenFurtherThatWayStopsIt()
    {
        // The right side of the desktop's first screen, above where its second one starts.
        Assert.IsNull(Wrap(Readme, "DESKTOP", 2559, 100, 1, 0));

        // A gap between two PCs: only the outer sides wrap.
        Area[] gap = [new("A", 0, 0, 1000, 1000), new("B", 1500, 0, 2500, 1000)];
        Assert.IsNull(Wrap(gap, "A", 999, 500, 1, 0));
        Assert.AreEqual(("B", 2499L, 500L), Wrap(gap, "A", 0, 500, -1, 0));
    }

    [TestMethod]
    public void NeverOntoTheSamePc()
    {
        Assert.IsNull(Wrap(Readme, "DESKTOP", 447, 2000, -1, 0));
        Area[] between = [new("A", 0, 0, 1000, 1000), new("B", 1000, 0, 2000, 1000), new("A", 2000, 0, 3000, 1000)];
        Assert.IsNull(Wrap(between, "A", 2999, 500, 1, 0));
        Assert.IsNull(Wrap([new("A", 0, 0, 1000, 1000)], "A", 0, 500, -1, 0));
    }

    [TestMethod]
    public void APointJustPastTheEdgeStillCounts() => Assert.AreEqual(("DESKTOP", 0L, 800L), Wrap(Readme, "SIM-PC", 6400, 800, 1, 0));

    [TestMethod]
    public void LandingIsAlwaysOnAScreenOfAnotherPc()
    {
        var random = new Random(3);
        for (int round = 0; round < 5000; round++)
        {
            var screens = Enumerable.Range(0, random.Next(1, 7)).Select(i =>
            {
                long l = random.Next(-4000, 4000), t = random.Next(-4000, 4000);
                return new Area("PC" + random.Next(4), l, t, l + random.Next(200, 3000), t + random.Next(200, 3000));
            }).ToArray();
            Area at = screens[random.Next(screens.Length)];
            (int sx, int sy) = random.Next(4) switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) };
            if (Wrap(screens, at.Pc, random.NextInt64(at.Left, at.Right), random.NextInt64(at.Top, at.Bottom), sx, sy) is var (pc, x, y))
            {
                Assert.AreNotEqual(at.Pc, pc);
                Assert.IsTrue(screens.Any(s => s.Pc == pc && x >= s.Left && x < s.Right && y >= s.Top && y < s.Bottom));
            }
        }
    }
}
