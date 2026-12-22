// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Runs as SYSTEM on the secure desktop (UAC prompt, lock screen) while it's showing. Accepts one connection at a
    /// time from the signed-in user, in the same session, and injects the fixed-size mouse and keyboard messages it
    /// receives, after checking every flag against an allow-list. Exits about a second after the secure desktop
    /// closes, and after 30 minutes at most.
    /// </summary>
    internal static class Helper
    {
        private static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(30);
        private const int GoneAfterMs = 1200;

        internal static int Run(int session, string userSid)
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            if (!me.IsSystem || Process.GetCurrentProcess().SessionId != session)
            {
                return 3;
            }

            SecurityIdentifier user;
            try
            {
                user = new SecurityIdentifier(userSid);
            }
            catch (ArgumentException)
            {
                return 4;
            }

            using var done = new CancellationTokenSource();
            var watchdog = new Thread(() => Watch(done)) { IsBackground = true, Name = "watchdog" };
            watchdog.Start();
            Log.Write($"Helper running in session {session}.");

            int injected = 0;
            while (!done.IsCancellationRequested)
            {
                try
                {
                    using NamedPipeServerStream pipe = NamedPipeServerStreamAcl.Create(
                        SecureDesktopProtocol.InputPipe(session), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 0, InputPipeSecurity(user));
                    pipe.WaitForConnectionAsync(done.Token).GetAwaiter().GetResult();
                    if (Native.SessionOfPipeClient(pipe.SafePipeHandle) != session)
                    {
                        Log.Write("Refused a connection from another session.");
                        continue;
                    }

                    var message = new byte[SecureDesktopProtocol.MessageSize];
                    while (!done.IsCancellationRequested)
                    {
                        pipe.ReadExactlyAsync(message, done.Token).AsTask().GetAwaiter().GetResult();
                        if (Inject(message))
                        {
                            injected++;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (EndOfStreamException)
                {
                    // the app disconnected; wait for it to come back until the secure desktop closes
                }
                catch (IOException e)
                {
                    Log.Write($"Input pipe error: {e.Message}");
                }
            }

            Log.Write($"Helper exiting after {injected} input events.");
            return 0;
        }

        private static bool Inject(byte[] m)
        {
            switch (m[0])
            {
                case SecureDesktopProtocol.Keyboard:
                    {
                        ushort vk = BitConverter.ToUInt16(m, 1);
                        ushort scan = BitConverter.ToUInt16(m, 3);
                        uint flags = BitConverter.ToUInt32(m, 5);
                        return (flags & ~SecureDesktopProtocol.KeyFlagsAllowed) == 0 && vk <= 0xFE && Native.SendKey(vk, scan, flags);
                    }

                case SecureDesktopProtocol.Mouse:
                    {
                        int dx = BitConverter.ToInt32(m, 1);
                        int dy = BitConverter.ToInt32(m, 5);
                        int data = BitConverter.ToInt32(m, 9);
                        uint flags = BitConverter.ToUInt32(m, 13);
                        return (flags & ~SecureDesktopProtocol.MouseFlagsAllowed) == 0 && Native.SendMouse(dx, dy, data, flags);
                    }

                default:
                    return false;
            }
        }

        private static void Watch(CancellationTokenSource done)
        {
            var life = Stopwatch.StartNew();
            var away = new Stopwatch();
            while (!done.IsCancellationRequested)
            {
                bool secure = string.Equals(Native.InputDesktopName(), "Winlogon", StringComparison.OrdinalIgnoreCase);
                if (secure)
                {
                    away.Reset();
                }
                else if (!away.IsRunning)
                {
                    away.Start();
                }

                if (away.ElapsedMilliseconds > GoneAfterMs || life.Elapsed > MaxLifetime)
                {
                    done.Cancel();
                    return;
                }

                Thread.Sleep(200);
            }
        }

        private static PipeSecurity InputPipeSecurity(SecurityIdentifier user)
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.Write | PipeAccessRights.ReadAttributes | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize, AccessControlType.Allow));
            return security;
        }
    }
}
