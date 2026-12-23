// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Diagnostics;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Runs in the service. Keeps the sign-in agent running exactly while the PC's screen is at the sign-in screen with
    /// nobody signed in: from boot until the first sign-in, and again after signing out or "Switch user".
    /// </summary>
    internal sealed class SignInSupervisor
    {
        private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(2);

        private readonly ProfileStore store;
        private readonly CancellationToken stop;
        private readonly AutoResetEvent wake = new(false);
        private Process agent;
        private EventWaitHandle stopEvent;
        private int agentSession;
        private long agentStartedAt;
        private long notBefore;
        private int quickExits;

        internal SignInSupervisor(ProfileStore store, CancellationToken stop)
        {
            this.store = store;
            this.stop = stop;
        }

        /// <summary>The running agent's process ID, or 0. It's the same program as the lock-screen helper.</summary>
        internal int AgentPid { get; private set; }

        /// <summary>Something changed (someone signed in or out, new profile): check now.</summary>
        internal void Wake() => wake.Set();

        internal void Loop()
        {
            var handles = new[] { stop.WaitHandle, wake };
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    Check();
                }
                catch (Exception e)
                {
                    Log.Write($"Sign-in: check failed: {e.GetType().Name}: {e.Message}");
                }

                WaitHandle.WaitAny(handles, CheckEvery);
            }

            StopAgent("the service is stopping");
        }

        private void Check()
        {
            int session = Native.ActiveConsoleSession;
            bool nobody = session > 0 && Native.NobodySignedIn(session);
            if (agent != null)
            {
                if (agent.HasExited)
                {
                    int code = agent.ExitCode;
                    bool quick = Environment.TickCount64 - agentStartedAt < 10_000;
                    quickExits = quick ? quickExits + 1 : 0;
                    notBefore = Environment.TickCount64 + (Math.Min(60, 2 << Math.Min(quickExits, 5)) * 1000);
                    Log.Write($"Sign-in: agent ended by itself (code {code}).");
                    Forget();
                }
                else if (!nobody || session != agentSession)
                {
                    StopAgent(nobody ? "the screen moved to another session" : "someone signed in");
                    notBefore = 0;
                    quickExits = 0;
                }
                else if (!store.Exists)
                {
                    StopAgent("it was turned off");
                }
            }

            if (agent == null && nobody && store.Exists && Environment.TickCount64 >= notBefore)
            {
                StartAgent(session);
            }
        }

        private void StartAgent(int session)
        {
            // An unguessable name, so no other program can create or signal it first.
            string name = $@"Global\BorderlessComputing.SignIn.{Guid.NewGuid():N}";
            stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, name);
            string command = $"\"{Environment.ProcessPath}\" --sign-in {session} {Environment.ProcessId} {name}";
            if (!Native.StartAsSystemOnDesktop(command, "winlogon", session, out int pid))
            {
                Forget();
                notBefore = Environment.TickCount64 + 5000;
                return;
            }

            try
            {
                agent = Process.GetProcessById(pid);

                // Opens the process now, so its exit code can be read later.
                _ = agent.SafeHandle;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Log.Write($"Sign-in: the agent ended right away ({e.GetType().Name}).");
                Forget();
                notBefore = Environment.TickCount64 + 5000;
                return;
            }

            AgentPid = pid;
            agentSession = session;
            agentStartedAt = Environment.TickCount64;
            Log.Write($"Sign-in: nobody is signed in; agent started in session {session}.");
        }

        private void StopAgent(string why)
        {
            if (agent == null)
            {
                return;
            }

            Log.Write($"Sign-in: stopping the agent ({why}).");
            stopEvent.Set();
            try
            {
                if (!agent.WaitForExit(8000))
                {
                    // It frees the port first thing, but never leave it running next to the app.
                    agent.Kill();
                    agent.WaitForExit(1000);
                }
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }

            Forget();
        }

        private void Forget()
        {
            AgentPid = 0;
            agent?.Dispose();
            agent = null;
            stopEvent?.Dispose();
            stopEvent = null;
        }
    }
}
