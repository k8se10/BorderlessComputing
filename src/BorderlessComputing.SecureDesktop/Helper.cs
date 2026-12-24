// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Runs as SYSTEM in the signed-in user's session while the app needs it: for UAC prompts, the lock screen, and windows
    /// of programs running as administrator, where Windows blocks input from a normal program like the app. It follows
    /// whichever desktop has input. Accepts one connection at a time, only from the installed app, and injects the
    /// fixed-size mouse and keyboard messages it receives after checking every flag against an allow-list. Exits soon
    /// after the app disconnects, releasing anything still held.
    /// </summary>
    internal static class Helper
    {
        private static readonly TimeSpan WaitForApp = TimeSpan.FromSeconds(10);
        private const int CheckDesktopEveryMs = 20;
        private const int MaxPipeErrors = 20;

        private static readonly HeldInput Held = new();
        private static long desktopCheckedAt;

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

            Log.Write($"Helper running in session {session}.");
            int injected = 0, errors = 0;
            while (errors < MaxPipeErrors)
            {
                using var wait = new CancellationTokenSource(WaitForApp);
                try
                {
                    // FirstPipeInstance: fail if another program already took the name, instead of sharing it.
                    using NamedPipeServerStream pipe = NamedPipeServerStreamAcl.Create(
                        SecureDesktopProtocol.InputPipe(session), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 0, InputPipeSecurity(user));
                    pipe.WaitForConnectionAsync(wait.Token).GetAwaiter().GetResult();
                    if (!AppCheck.IsApp(pipe, session, userSid, out string problem))
                    {
                        Log.Write($"Refused an input connection: {problem}.");
                        errors++;
                        continue;
                    }

                    errors = 0;
                    var message = new byte[SecureDesktopProtocol.MessageSize];
                    while (true)
                    {
                        pipe.ReadExactlyAsync(message).AsTask().GetAwaiter().GetResult();
                        if (Inject(message))
                        {
                            injected++;
                            Held.Track(message);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break; // nobody connected in time
                }
                catch (EndOfStreamException)
                {
                    ReleaseHeld(); // the app disconnected; wait a moment in case it comes back
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    ReleaseHeld();
                    errors++;
                    Log.Write($"Input pipe error: {e.GetType().Name}: {e.Message}");
                    Thread.Sleep(250);
                }
            }

            Log.Write($"Helper exiting after {injected} input events.");
            return 0;
        }

        private static void ReleaseHeld()
        {
            List<byte[]> releases = Held.TakeReleases();
            foreach (byte[] m in releases)
            {
                Inject(m);
            }

            if (releases.Count > 0)
            {
                Log.Write($"Released {releases.Count} held keys or buttons.");
            }
        }

        private static bool Inject(byte[] m)
        {
            long now = Environment.TickCount64;
            if (now - desktopCheckedAt >= CheckDesktopEveryMs)
            {
                desktopCheckedAt = now;
                Native.FollowInputDesktop();
            }

            if (Send(m, out bool allowed) || !allowed)
            {
                return allowed;
            }

            // The desktop changed since the last check (a prompt opened or closed): catch up and try once more.
            Native.FollowInputDesktop();
            return Send(m, out _);
        }

        private static bool Send(byte[] m, out bool allowed)
        {
            allowed = false;
            switch (m[0])
            {
                case SecureDesktopProtocol.Keyboard:
                    {
                        ushort vk = BitConverter.ToUInt16(m, 1);
                        ushort scan = BitConverter.ToUInt16(m, 3);
                        uint flags = BitConverter.ToUInt32(m, 5);
                        allowed = (flags & ~SecureDesktopProtocol.KeyFlagsAllowed) == 0 && vk <= 0xFE;
                        return allowed && Native.SendKey(vk, scan, flags);
                    }

                case SecureDesktopProtocol.Mouse:
                    {
                        int dx = BitConverter.ToInt32(m, 1);
                        int dy = BitConverter.ToInt32(m, 5);
                        int data = BitConverter.ToInt32(m, 9);
                        uint flags = BitConverter.ToUInt32(m, 13);
                        allowed = (flags & ~SecureDesktopProtocol.MouseFlagsAllowed) == 0;
                        return allowed && Native.SendMouse(dx, dy, data, flags);
                    }

                default:
                    return false;
            }
        }

        private static PipeSecurity InputPipeSecurity(SecurityIdentifier user)
        {
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var security = new PipeSecurity();
            security.SetOwner(system); // what the app checks before it sends anything
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(system, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.Write | PipeAccessRights.ReadAttributes | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize, AccessControlType.Allow));
            return security;
        }
    }
}
