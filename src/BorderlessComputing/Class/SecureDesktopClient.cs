// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.ServiceProcess;
using System.Threading.Tasks;

using BorderlessComputing.SecureDesktop;
using MouseWithoutBorders.Core;

// Borderless Computing: new file. Service mode, rebuilt small. Windows doesn't let this app inject input into UAC prompts
// and the lock screen (the secure desktop), or into windows of programs running as administrator. The Borderless Computing
// Secure Desktop service (installed per machine by the setup) starts a helper that can, and input from the other PCs goes
// to it over a local pipe in those cases only. Everything else (network, UI, settings) stays in this normal-user app.
namespace MouseWithoutBorders.Class
{
    internal static class SecureDesktopClient
    {
        private const int RetryAfterMs = 2000;
        private const int KeepIdleMs = 60_000;
        private const int MaxWaiting = 256;
        private const int MaxWaitMs = 3000;

        private static readonly object Gate = new();
        private static readonly Queue<(byte[] Message, long At)> Waiting = new();
        private static readonly HeldInput Held = new();
        private static NamedPipeClientStream input;
        private static bool connecting;
        private static long notBefore;
        private static long lastNeeded;
        private static long installedCheckedAt;
        private static bool installed;
        private static bool loggedMissing;

        internal static bool Installed
        {
            get
            {
                long now = Environment.TickCount64;
                if (now - installedCheckedAt > 30_000 || installedCheckedAt == 0)
                {
                    installedCheckedAt = now;
                    try
                    {
                        installed = ServiceController.GetServices().Any(s => s.ServiceName == SecureDesktopProtocol.ServiceName);
                    }
                    catch (InvalidOperationException)
                    {
                        installed = false;
                    }
                }

                return installed;
            }
        }

        /// <summary>For the UI: why secure-desktop control can't work here, or null.</summary>
        internal static string Problem => Installed ? null : "The Secure Desktop service isn't installed, so UAC prompts, the lock screen and administrator windows can't be controlled from other PCs. Run the Borderless Computing setup to add it.";

        /// <summary>
        /// Called every 100 ms. Gets the helper ready as soon as a UAC prompt or the lock screen appears, and lets it go when
        /// it hasn't been needed for a while.
        /// </summary>
        internal static void Tick(bool myDesktopActive)
        {
            lock (Gate)
            {
                if (!myDesktopActive)
                {
                    lastNeeded = Environment.TickCount64;
                    StartConnecting();
                }
                else if (input != null && Held.Count == 0 && (!Setting.Values.SecureDesktopControl || Environment.TickCount64 - lastNeeded > KeepIdleMs))
                {
                    Disconnect("it isn't needed any more");
                }
            }
        }

        /// <summary>
        /// Passes one input event to the helper if this app can't inject it itself. While the helper is starting, events wait
        /// for it in order. False when the normal way should be used.
        /// </summary>
        internal static bool TryForward(NativeMethods.INPUT i)
        {
            byte[] message = i.type == 1
                ? SecureDesktopProtocol.EncodeKey((ushort)i.ki.wVk, (ushort)i.ki.wScan, (uint)i.ki.dwFlags)
                : SecureDesktopProtocol.EncodeMouse(i.mi.dx, i.mi.dy, i.mi.mouseData, (uint)i.mi.dwFlags);
            bool needed = Setting.Values.SecureDesktopControl && (!WinAPI.IsMyDesktopActive() || ElevatedWindow.IsInTheWay(mouse: i.type != 1));
            lock (Gate)
            {
                // What was pressed through the helper is released through it, wherever the focus is by then.
                if (!needed && !Held.Releases(message))
                {
                    return false;
                }

                lastNeeded = Environment.TickCount64;
                if (input != null)
                {
                    if (Write(message))
                    {
                        return true;
                    }

                    // The helper went away. Start it again now, and keep this event for it.
                    Disconnect("the helper closed");
                    notBefore = 0;
                }

                if (!StartConnecting())
                {
                    return false;
                }

                if (Waiting.Count < MaxWaiting)
                {
                    Waiting.Enqueue((message, Environment.TickCount64));
                }

                return true;
            }
        }

        // Call with Gate held. True if a connection is being made.
        private static bool StartConnecting()
        {
            if (connecting)
            {
                return true;
            }

            if (input != null || !Setting.Values.SecureDesktopControl || Environment.TickCount64 < notBefore)
            {
                return false;
            }

            if (!Installed)
            {
                if (!loggedMissing)
                {
                    loggedMissing = true;
                    Logger.Log("A UAC prompt, the lock screen or an administrator window needs input, but the Secure Desktop service isn't installed.");
                }

                return false;
            }

            connecting = true;
            _ = Task.Run(Connect);
            return true;
        }

        // Call with Gate held.
        private static bool Write(byte[] message)
        {
            try
            {
                input.Write(message, 0, message.Length);
                Held.Track(message);
                return true;
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
                return false;
            }
        }

        // Call with Gate held.
        private static void Disconnect(string why)
        {
            if (input == null)
            {
                return;
            }

            input.Dispose();
            input = null;
            Held.TakeReleases(); // the helper releases them itself
            Logger.Log($"Secure desktop: disconnected from the helper ({why}).");
        }

        private static void Connect()
        {
            NamedPipeClientStream pipe = null;
            string problem;
            try
            {
                pipe = OpenHelper(out problem);
            }
            catch (Exception e) when (e is System.TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                problem = $"couldn't reach the service ({e.GetType().Name})";
            }

            lock (Gate)
            {
                connecting = false;
                input = pipe;
                if (pipe == null)
                {
                    notBefore = Environment.TickCount64 + RetryAfterMs;
                    Waiting.Clear();
                    Logger.Log($"Secure desktop: {problem}.");
                    return;
                }

                Logger.Log("Secure desktop: connected to the helper for a UAC prompt, the lock screen or an administrator window.");
                while (Waiting.TryDequeue(out (byte[] Message, long At) next))
                {
                    // A press that waited too long could land on something else by now. Releases always go through.
                    if ((Environment.TickCount64 - next.At < MaxWaitMs || Held.Releases(next.Message)) && !Write(next.Message))
                    {
                        Waiting.Clear();
                        Disconnect("the helper closed");
                        notBefore = Environment.TickCount64 + RetryAfterMs;
                        return;
                    }
                }
            }
        }

        private static NamedPipeClientStream OpenHelper(out string problem)
        {
            using (NamedPipeClientStream control = OpenControl(out problem))
            {
                if (control == null)
                {
                    return null;
                }

                control.WriteByte(SecureDesktopProtocol.StartHelper);
                if (control.ReadByte() != 1)
                {
                    problem = "the service refused to start its helper (it only works for the installed app; see its log in Program Files)";
                    return null;
                }
            }

            int session = Common.CurrentProcess.SessionId;
            string lastError = "timed out";
            for (int i = 0; i < 20; i++)
            {
                var pipe = new NamedPipeClientStream(".", SecureDesktopProtocol.InputPipe(session), PipeDirection.Out);
                try
                {
                    pipe.Connect(250);

                    // Passwords can go through here. Never send anything to a pipe that isn't the helper's.
                    if (SecureDesktopProtocol.IsSystemPipe(pipe, session))
                    {
                        problem = null;
                        return pipe;
                    }

                    lastError = "another program has taken its pipe name";
                }
                catch (Exception e) when (e is System.TimeoutException or IOException or UnauthorizedAccessException)
                {
                    lastError = e.GetType().Name;
                }

                pipe.Dispose();
                System.Threading.Thread.Sleep(50);
            }

            problem = $"couldn't reach the helper ({lastError})";
            return null;
        }

        /// <summary>A connection to the service itself, or null if another program took its pipe name.</summary>
        internal static NamedPipeClientStream OpenControl(out string problem)
        {
            problem = null;
            var control = new NamedPipeClientStream(".", SecureDesktopProtocol.ControlPipe, PipeDirection.InOut);
            try
            {
                control.Connect(2000);
                if (SecureDesktopProtocol.IsSystemPipe(control, 0))
                {
                    return control;
                }
            }
            catch
            {
                control.Dispose();
                throw;
            }

            control.Dispose();
            problem = "the pipe doesn't belong to the service";
            return null;
        }

        /// <summary>Ctrl+Alt+End from another PC: ask the service to raise Ctrl+Alt+Del here.</summary>
        internal static void RequestCtrlAltDel()
        {
            if (!Installed)
            {
                Logger.Log("Ctrl+Alt+End: the Secure Desktop service isn't installed, so Ctrl+Alt+Del can't be raised here.");
                return;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    using NamedPipeClientStream control = OpenControl(out string problem);
                    if (control == null)
                    {
                        Logger.Log($"Ctrl+Alt+End: {problem}.");
                        return;
                    }

                    control.WriteByte(SecureDesktopProtocol.SendSas);
                    Logger.Log(control.ReadByte() switch
                    {
                        1 => "Ctrl+Alt+End: raised Ctrl+Alt+Del.",
                        2 => "Ctrl+Alt+End: Windows' SoftwareSASGeneration policy doesn't allow it on this PC. Reinstall Borderless Computing to set it (see its log in Program Files).",
                        _ => "Ctrl+Alt+End: the service refused.",
                    });
                }
                catch (Exception e) when (e is System.TimeoutException or IOException or UnauthorizedAccessException)
                {
                    Logger.Log($"Ctrl+Alt+End: couldn't reach the service ({e.GetType().Name}).");
                }
            });
        }
    }
}
