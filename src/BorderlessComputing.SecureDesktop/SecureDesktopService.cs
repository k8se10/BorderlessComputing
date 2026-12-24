// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// LocalSystem service with two jobs. When the signed-in user's Borderless Computing asks (a UAC prompt, the lock screen
    /// or an administrator window needs input), it starts the helper in that session. While nobody is signed in, it runs
    /// the sign-in agent there (see <see cref="SignInSupervisor"/>). The service itself never uses the network; requests are
    /// only accepted from the installed app (see <see cref="AppCheck"/>) in the active console session.
    /// </summary>
    internal sealed class SecureDesktopService : ServiceBase
    {
        private readonly CancellationTokenSource stop = new();
        private readonly ProfileStore store = ProfileStore.ForThisPC();
        private readonly SignInSupervisor signIn;
        private Thread worker;
        private Thread supervisor;
        private Process helper;
        private int helperSession;

        public SecureDesktopService()
        {
            ServiceName = SecureDesktopProtocol.ServiceName;
            CanStop = true;
            CanShutdown = true;
            CanHandleSessionChangeEvent = true;
            signIn = new SignInSupervisor(store, stop.Token);
        }

        protected override void OnStart(string[] args)
        {
            Log.Write("Service started.");
            worker = new Thread(Listen) { IsBackground = true, Name = "control pipe" };
            worker.Start();
            supervisor = new Thread(signIn.Loop) { IsBackground = true, Name = "sign-in" };
            supervisor.Start();
        }

        protected override void OnSessionChange(SessionChangeDescription change) => signIn.Wake();

        protected override void OnShutdown() => OnStop();

        protected override void OnStop()
        {
            stop.Cancel();
            worker?.Join(3000);
            supervisor?.Join(10_000);
            StopHelper(); // it would keep this program's file in use during an upgrade
            Log.Write("Service stopped.");
        }

        private void Listen()
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using NamedPipeServerStream pipe = NamedPipeServerStreamAcl.Create(
                        SecureDesktopProtocol.ControlPipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 16, 16, ControlPipeSecurity());
                    pipe.WaitForConnectionAsync(stop.Token).GetAwaiter().GetResult();
                    Handle(pipe);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e) when (e is OperationCanceledException or EndOfStreamException)
                {
                    // the client gave up or sent too little; serve the next one
                }
                catch (Exception e)
                {
                    Log.Write($"Control pipe error: {e.GetType().Name}: {e.Message}");
                    Thread.Sleep(500);
                }
            }
        }

        private void Handle(NamedPipeServerStream pipe)
        {
            // Requests are answered one at a time, so a client that connects and says nothing mustn't hold up the rest.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(3000);
            int command = Read(pipe, 1, timeout.Token)[0];
            int session = Native.SessionOfPipeClient(pipe.SafePipeHandle);
            int console = Native.ActiveConsoleSession;
            if ((command != SecureDesktopProtocol.StartHelper && command != SecureDesktopProtocol.SendSas && command != SecureDesktopProtocol.SetProfile) || session < 0 || session != console)
            {
                Log.Write($"Refused a request (command {command}, session {session}, console {console}).");
                pipe.WriteByte(0);
                return;
            }

            // The sign-in agent, which this service started, may only ask for Ctrl+Alt+Del. Everything else is for the app.
            int agent = signIn.AgentPid;
            bool fromAgent = agent != 0 && command == SecureDesktopProtocol.SendSas && Native.PidOfPipeClient(pipe.SafePipeHandle) == agent;
            string user = Native.SessionUserSid(session);
            string problem = null;
            if (!fromAgent && !AppCheck.IsApp(pipe, session, user, out problem))
            {
                Log.Write($"Refused a request (command {command}): {problem}.");
                pipe.WriteByte(0);
                return;
            }

            if (command == SecureDesktopProtocol.SendSas)
            {
                // v0.5.4: Windows silently ignores SendSAS from a service unless SoftwareSASGeneration allows services
                // (1 = services, 3 = services and Ease of Access apps). Say so instead of reporting success.
                int policy = SasPolicy();
                if (policy is not (1 or 3))
                {
                    Log.Write($"Refused Ctrl+Alt+Del: the SoftwareSASGeneration policy is {(policy < 0 ? "not set" : policy.ToString(System.Globalization.CultureInfo.InvariantCulture))}, so Windows would ignore it. Reinstall to set it.");
                    pipe.WriteByte(2);
                    return;
                }

                // Ctrl+Alt+Del can't be injected as keystrokes; only a service can raise it.
                Native.SendSAS(false);
                Log.Write($"Raised Ctrl+Alt+Del in session {session} (Ctrl+Alt+End from another PC).");
                pipe.WriteByte(1);
                return;
            }

            if (command == SecureDesktopProtocol.SetProfile)
            {
                pipe.WriteByte(SetProfile(pipe, user, timeout.Token) ? (byte)1 : (byte)0);
                return;
            }

            bool ok = HelperRunning(session) || StartHelper(session, user);
            pipe.WriteByte(ok ? (byte)1 : (byte)0);
        }

        private static int SasPolicy()
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
            return key?.GetValue("SoftwareSASGeneration") is int v ? v : -1;
        }

        private static byte[] Read(NamedPipeServerStream pipe, int count, CancellationToken cancel)
        {
            var buffer = new byte[count];
            pipe.ReadExactlyAsync(buffer, cancel).AsTask().GetAwaiter().GetResult();
            return buffer;
        }

        /// <summary>The app's pairing code, layout or switch changed. Checked before it's stored; never logged.</summary>
        private bool SetProfile(NamedPipeServerStream pipe, string user, CancellationToken cancel)
        {
            int length = BitConverter.ToInt32(Read(pipe, 4, cancel));
            if (length is <= 0 or > SignInProfile.MaxBytes)
            {
                Log.Write("Sign-in: refused a profile (bad size).");
                return false;
            }

            SignInProfile profile = SignInProfile.Parse(Read(pipe, length, cancel), out string problem);
            if (profile == null)
            {
                Log.Write($"Sign-in: refused a profile ({problem}).");
                return false;
            }

            // On a shared PC, one user mustn't be able to point the sign-in screen at their own PCs for everyone.
            SignInProfile stored = store.Load(out _);
            if (!string.IsNullOrEmpty(stored?.OwnerSid) && !stored.OwnerSid.Equals(user, StringComparison.OrdinalIgnoreCase))
            {
                Log.Write("Sign-in: refused a profile (another user of this PC set it up).");
                return false;
            }

            if (profile.Enabled)
            {
                profile.OwnerSid = user;
                store.Save(profile);
                Log.Write("Sign-in: profile updated.");
            }
            else
            {
                store.Delete();
                Log.Write("Sign-in: turned off; stored profile deleted.");
            }

            signIn.Wake();
            return true;
        }

        /// <summary>The helper this service started itself. Never found by name: any program can call itself that.</summary>
        private bool HelperRunning(int session) => helper is { HasExited: false } && helperSession == session;

        private bool StartHelper(int session, string sid)
        {
            StopHelper();
            string command = $"\"{Environment.ProcessPath}\" --helper {session} {sid}";
            if (!Native.StartAsSystemOnDesktop(command, "winlogon", session, out int pid))
            {
                Log.Write($"Couldn't start the helper in session {session}.");
                return false;
            }

            try
            {
                helper = Process.GetProcessById(pid);
                _ = helper.SafeHandle; // opens it now, so the ID can't come to mean another process
                helperSession = session;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Log.Write($"The helper ended right away ({e.GetType().Name}).");
                helper = null;
                return false;
            }

            Log.Write($"Helper started in session {session}.");
            return true;
        }

        private void StopHelper()
        {
            Process old = helper;
            helper = null;
            if (old == null)
            {
                return;
            }

            try
            {
                if (!old.HasExited)
                {
                    old.Kill();
                    old.WaitForExit(2000);
                }
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }

            old.Dispose();
        }

        private static PipeSecurity ControlPipeSecurity()
        {
            var security = new PipeSecurity();
            security.SetOwner(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)); // what the app checks
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return security;
        }
    }
}
