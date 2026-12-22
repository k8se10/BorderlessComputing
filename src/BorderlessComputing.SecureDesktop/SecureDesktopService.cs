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
    /// LocalSystem service. Its only job: when the signed-in user's Borderless Computing asks (a UAC prompt or the lock
    /// screen is showing), start the helper on that session's secure desktop. Requests are only accepted from processes
    /// in the active console session, never over the network.
    /// </summary>
    internal sealed class SecureDesktopService : ServiceBase
    {
        private readonly CancellationTokenSource stop = new();
        private Thread worker;

        public SecureDesktopService()
        {
            ServiceName = SecureDesktopProtocol.ServiceName;
            CanStop = true;
        }

        protected override void OnStart(string[] args)
        {
            Log.Write("Service started.");
            worker = new Thread(Listen) { IsBackground = true, Name = "control pipe" };
            worker.Start();
        }

        protected override void OnStop()
        {
            stop.Cancel();
            worker?.Join(3000);
            Log.Write("Service stopped.");
        }

        private void Listen()
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using NamedPipeServerStream pipe = NamedPipeServerStreamAcl.Create(
                        SecureDesktopProtocol.ControlPipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 16, 16, ControlPipeSecurity());
                    pipe.WaitForConnectionAsync(stop.Token).GetAwaiter().GetResult();
                    Handle(pipe);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Log.Write($"Control pipe error: {e.GetType().Name}: {e.Message}");
                    Thread.Sleep(500);
                }
            }
        }

        private static void Handle(NamedPipeServerStream pipe)
        {
            int command = pipe.ReadByte();
            int session = Native.SessionOfPipeClient(pipe.SafePipeHandle);
            int console = Native.ActiveConsoleSession;
            if ((command != SecureDesktopProtocol.StartHelper && command != SecureDesktopProtocol.SendSas) || session < 0 || session != console)
            {
                Log.Write($"Refused a request (command {command}, session {session}, console {console}).");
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

            bool ok = HelperRunning(session) || StartHelper(session);
            pipe.WriteByte(ok ? (byte)1 : (byte)0);
        }

        private static int SasPolicy()
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
            return key?.GetValue("SoftwareSASGeneration") is int v ? v : -1;
        }

        private static bool HelperRunning(int session)
        {
            string name = Path.GetFileNameWithoutExtension(Environment.ProcessPath);
            return Process.GetProcessesByName(name).Any(p => p.SessionId == session && p.Id != Environment.ProcessId);
        }

        private static bool StartHelper(int session)
        {
            string sid = Native.SessionUserSid(session);
            if (sid == null)
            {
                Log.Write($"No signed-in user in session {session}.");
                return false;
            }

            string command = $"\"{Environment.ProcessPath}\" --helper {session} {sid}";
            bool started = Native.StartAsSystemOnDesktop(command, "winlogon", session);
            Log.Write(started ? $"Helper started on the secure desktop of session {session}." : $"Couldn't start the helper in session {session}.");
            return started;
        }

        private static PipeSecurity ControlPipeSecurity()
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return security;
        }
    }
}
