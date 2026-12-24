// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Drawing;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MouseWithoutBorders.Class;

namespace BorderlessComputing.Tests;

[TestClass]
public class LanPortsTests
{
    [TestMethod]
    public void TheNormalPortComesFirstAndEveryOtherTime()
    {
        int[] tried = Enumerable.Range(0, 6).Select(_ => LanPorts.Next("first", "10.0.0.2", 15100)).ToArray();
        CollectionAssert.AreEqual(new[] { 15100, 15200, 15100, 15300, 15100, 15400 }, tried);
    }

    [TestMethod]
    public void EveryPortIsTriedInTheEnd()
    {
        var tried = Enumerable.Range(0, 40).Select(_ => LanPorts.Next("every", "10.0.0.2", 15100)).ToHashSet();
        Assert.IsTrue(Enumerable.Range(0, LanPorts.Count).All(i => tried.Contains(15100 + (i * LanPorts.Step))));
    }

    [TestMethod]
    public void ThePortThatWorkedIsRememberedWhateverTheNamesCase()
    {
        LanPorts.Worked("Office-PC", 15200);
        Assert.AreEqual(15200, LanPorts.Candidates("OFFICE-PC ", 15100)[0]);
        Assert.AreEqual(15200, LanPorts.Next("office-pc", "10.0.0.3", 15100));
        Assert.AreEqual(15100, LanPorts.Candidates("another-pc", 15100)[0]);
    }

    [TestMethod]
    public void APortThatIsntOursLosesFirstPlaceAndIsReportedOnce()
    {
        Assert.IsTrue(LanPorts.NotOurs("powertoys-pc", 15100));
        Assert.IsFalse(LanPorts.NotOurs("powertoys-pc", 15100));
        Assert.AreEqual(15200, LanPorts.Candidates("powertoys-pc", 15100)[0]);
        Assert.AreEqual(15100, LanPorts.Candidates("powertoys-pc", 15100)[1]);
    }

    [TestMethod]
    public void NoPortPastTheEnd() => Assert.IsTrue(LanPorts.Candidates("high", 65400).All(p => p + 1 <= 65535));
}

[TestClass]
public class PairingCodeTests
{
    [TestMethod]
    public void OurCodesForgiveCaseSpacesAndDashes() => Assert.AreEqual("HK7PQ2VBM9XRT4NB", PairingCode.Normalize(" hk7p-q2vb  m9xr-t4nb "));

    [TestMethod]
    [DataRow("mysecretpassword1")]
    [DataRow("abcdefghijklmnop")] // 16 letters, but i, l and o are never in our codes
    [DataRow("aB3$-xY9!kLm2#Qw")]
    public void OtherKeysStayAsEntered(string key) => Assert.AreEqual(key, PairingCode.Normalize(key));
}

[TestClass]
public class GridPlacementTests
{
    private static readonly Rectangle Small = new(0, 0, 1920, 1080);
    private static readonly Rectangle Large = Rectangle.FromLTRB(-2560, -200, 1920, 1440);

    private static Rectangle Place(Rectangle box, Point? offset) => new(box.X + offset!.Value.X, box.Y + offset.Value.Y, box.Width, box.Height);

    [TestMethod]
    public void OneRowIsSideBySide()
    {
        Rectangle?[] boxes = [Small, null, Large, Small];
        Point?[] at = GridPlacement.Offsets(boxes, oneRow: true);
        Assert.IsNull(at[1]);
        Assert.AreEqual(new Rectangle(0, 0, 1920, 1080), Place(Small, at[0]));
        Assert.AreEqual(1920, Place(Large, at[2]).Left);
        Assert.AreEqual(0, Place(Large, at[2]).Top);
        Assert.AreEqual(Place(Large, at[2]).Right, Place(Small, at[3]).Left);
    }

    [TestMethod]
    public void TwoRowsTouchAndDontOverlap()
    {
        Rectangle[] boxes = [Small, Large, Large, Small];
        Point?[] at = GridPlacement.Offsets(boxes.Select(b => (Rectangle?)b).ToArray(), oneRow: false);
        Rectangle[] placed = boxes.Select((b, i) => Place(b, at[i])).ToArray();
        Assert.AreEqual(placed[0].Right, placed[1].Left);
        Assert.AreEqual(placed[2].Right, placed[3].Left);
        Assert.AreEqual(placed[0].Bottom, placed[2].Top);
        Assert.AreEqual(placed[1].Bottom, placed[3].Top);
        for (int i = 0; i < 4; i++)
        {
            for (int j = i + 1; j < 4; j++)
            {
                Assert.IsFalse(placed[i].IntersectsWith(placed[j]), $"{i} and {j} overlap");
            }
        }
    }
}
