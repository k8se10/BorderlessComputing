// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Diagnostics;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MouseWithoutBorders.Class;

namespace BorderlessComputing.Tests;

[TestClass]
public class ElevatedWindowTests
{
    [TestMethod]
    public void ThisProgramIsNotInItsOwnWay() => Assert.IsFalse(ElevatedWindow.Check((uint)Environment.ProcessId));

    [TestMethod]
    public void ASystemProcessHasMoreRights()
    {
        int session = Process.GetCurrentProcess().SessionId;
        Process winlogon = Process.GetProcessesByName("winlogon").FirstOrDefault(p => p.SessionId == session);
        if (winlogon == null)
        {
            Assert.Inconclusive("No winlogon in this session.");
        }

        Assert.IsTrue(ElevatedWindow.Check((uint)winlogon.Id));
    }

    [TestMethod]
    public void ExplorerDoesNot()
    {
        int session = Process.GetCurrentProcess().SessionId;
        Process explorer = Process.GetProcessesByName("explorer").FirstOrDefault(p => p.SessionId == session);
        if (explorer == null)
        {
            Assert.Inconclusive("Explorer isn't running in this session.");
        }

        Assert.IsFalse(ElevatedWindow.Check((uint)explorer.Id));
    }

    [TestMethod]
    public void AMissingProcessDoesNot() => Assert.IsFalse(ElevatedWindow.Check(0xFFFFFFF0));
}
