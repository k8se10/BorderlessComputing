// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Diagnostics;
using System.IO.Pipes;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// The agent's process: runs as SYSTEM on the sign-in screen's desktop, started by the service while nobody is
    /// signed in. It stops when the service signals it (someone signed in) or when the service is gone.
    /// </summary>
    internal static class SignInHost
    {
        internal static int Run(int session, int servicePid, string stopEventName)
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            using var current = Process.GetCurrentProcess();
            if (!me.IsSystem || current.SessionId != session)
            {
                return 3;
            }

            if (!EventWaitHandle.TryOpenExisting(stopEventName, out EventWaitHandle stopEvent))
            {
                return 4;
            }

            using (stopEvent)
            {
                Process service;
                try
                {
                    service = Process.GetProcessById(servicePid);
                }
                catch (ArgumentException)
                {
                    return 5;
                }

                using (service)
                {
                    ProfileStore store = ProfileStore.ForThisPC();
                    SignInProfile profile = store.Load(out string problem);
                    if (profile is not { Enabled: true })
                    {
                        Log.Write($"Sign-in: no usable profile ({problem ?? "turned off"}).");
                        return 6;
                    }

                    Native.UsePhysicalPixels();
                    using var agent = new SignInAgent(profile, new ThisPC(), store.DirectoryPath);
                    agent.Start();
                    Log.Write($"Sign-in: agent running in session {session}.");
                    while (!stopEvent.WaitOne(1000) && !service.HasExited)
                    {
                    }

                    agent.Dispose();
                    Log.Write($"Sign-in: agent stopping after {agent.Injected} input events.");
                }
            }

            return 0;
        }

        private sealed class ThisPC : IInputTarget
        {
            public bool Key(ushort vk, uint flags) => Native.SendKey(vk, Native.ScanCode(vk), flags);

            public bool Mouse(int dx, int dy, int data, uint flags) => Native.SendMouse(dx, dy, data, flags);

            public (int X, int Y) Cursor => Native.Cursor;

            public IReadOnlyList<MonitorBounds> Monitors => Native.Monitors();

            /// <summary>Only the service itself may raise Ctrl+Alt+Del.</summary>
            public void RequestCtrlAltDel() => Task.Run(() =>
            {
                try
                {
                    using var control = new NamedPipeClientStream(".", SecureDesktopProtocol.ControlPipe, PipeDirection.InOut);
                    control.Connect(2000);
                    control.WriteByte(SecureDesktopProtocol.SendSas);
                    if (control.ReadByte() != 1)
                    {
                        Log.Write("Sign-in: the service refused to raise Ctrl+Alt+Del.");
                    }
                }
                catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
                {
                    Log.Write($"Sign-in: couldn't raise Ctrl+Alt+Del ({e.GetType().Name}).");
                }
            });
        }
    }
}
