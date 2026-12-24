// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.IO.Pipes;
using System.Security.Principal;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BorderlessComputing.SecureDesktop.Tests;

[TestClass]
public class HelperTests
{
    private const string App = @"C:\Program Files\Borderless Computing\App\BorderlessComputing.exe";
    private const string User = "S-1-5-21-1-2-3-1001";

    [TestMethod]
    public void AppIsNextToTheService() =>
        Assert.AreEqual(App, AppCheck.AppPath(@"C:\Program Files\Borderless Computing\Secure Desktop\"));

    [TestMethod]
    public void OnlyTheInstalledAppRunByTheSignedInUserIsAccepted()
    {
        Assert.IsNull(AppCheck.Judge(App.ToUpperInvariant(), User, App, User));
        Assert.IsNotNull(AppCheck.Judge(@"C:\Users\me\BorderlessComputing.exe", User, App, User));
        Assert.IsNotNull(AppCheck.Judge(App, "S-1-5-21-1-2-3-1002", App, User));
        Assert.IsNotNull(AppCheck.Judge(App, null, App, null));
    }

    [TestMethod]
    public void DescribesARunningProcess()
    {
        Assert.IsTrue(Native.TryDescribeProcess(Environment.ProcessId, out string path, out string sid));
        Assert.AreEqual(Environment.ProcessPath, path, ignoreCase: true);
        Assert.AreEqual(WindowsIdentity.GetCurrent().User!.Value, sid);
    }

    /// <summary>A program run by the user can take the helper's pipe name first; the app must notice.</summary>
    [TestMethod]
    public void APipeMadeByANormalProgramIsNotTrusted()
    {
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator))
        {
            Assert.Inconclusive("Running as administrator, whose pipes are trusted.");
        }

        string name = "bc-test-" + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        Task accepted = server.WaitForConnectionAsync();
        using var client = new NamedPipeClientStream(".", name, PipeDirection.Out);
        client.Connect(2000);
        accepted.Wait(2000);
        Assert.IsFalse(SecureDesktopProtocol.IsSystemPipe(client, System.Diagnostics.Process.GetCurrentProcess().SessionId));
    }

    [TestMethod]
    public void HeldInputIsReleased()
    {
        var held = new HeldInput();
        held.Track(SecureDesktopProtocol.EncodeKey(0x41, 0x1E, 0));
        held.Track(SecureDesktopProtocol.EncodeMouse(0, 0, 0, 0x0002));
        held.Track(SecureDesktopProtocol.EncodeMouse(0, 0, 2, 0x0080));
        held.Track(SecureDesktopProtocol.EncodeMouse(5, 5, 0, 0x0001));
        Assert.AreEqual(3, held.Count);
        Assert.IsFalse(held.Releases(SecureDesktopProtocol.EncodeKey(0x42, 0x30, 2)));
        Assert.IsFalse(held.Releases(SecureDesktopProtocol.EncodeMouse(0, 0, 1, 0x0100)));
        Assert.IsTrue(held.Releases(SecureDesktopProtocol.EncodeKey(0x41, 0x1E, 2)));
        Assert.IsTrue(held.Track(SecureDesktopProtocol.EncodeKey(0x41, 0x1E, 2)));

        List<byte[]> releases = held.TakeReleases();
        Assert.AreEqual(0, held.Count);
        CollectionAssert.AreEquivalent(new uint[] { 0x0004, 0x0100 }, releases.Select(m => BitConverter.ToUInt32(m, 13)).ToArray());
        Assert.AreEqual(2, BitConverter.ToInt32(releases.Single(m => BitConverter.ToUInt32(m, 13) == 0x0100), 9));
    }
}
