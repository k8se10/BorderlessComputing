// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.ServiceProcess;
using System.Threading.Tasks;

using BorderlessComputing.SecureDesktop;
using MouseWithoutBorders.Core;

// Borderless Computing: new file. Service mode, rebuilt small. While a UAC prompt or the lock screen is showing (the
// secure desktop), Windows doesn't let this app inject input. The Borderless Computing Secure Desktop service (installed
// per machine by the setup) starts a helper there, and input from the other PCs goes to it over a local pipe instead.
// Everything else (network, UI, settings) stays in this normal-user app.
namespace MouseWithoutBorders.Class
{
    internal static class SecureDesktopClient
    {
        private static readonly object Gate = new();
        private static NamedPipeClientStream input;
        private static volatile bool connecting;
        private static long lastAttempt;
        private static long installedCheckedAt;
        private static bool installed;
        private static bool loggedMissing;

        /// <summary>True while input is being passed to the secure-desktop helper.</summary>
        internal static bool Active => System.Threading.Volatile.Read(ref input) != null;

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
        internal static string Problem => Installed ? null : "The Secure Desktop service isn't installed, so UAC prompts and the lock screen can't be controlled from other PCs. Run the Borderless Computing setup to add it.";

        /// <summary>Called every 100 ms while another desktop (UAC prompt, lock screen) is active.</summary>
        internal static void OnSecureDesktop()
        {
            if (Active || connecting || !Setting.Values.SecureDesktopControl || Environment.TickCount64 - lastAttempt < 2000)
            {
                return;
            }

            if (!Installed)
            {
                if (!loggedMissing)
                {
                    loggedMissing = true;
                    Logger.Log("Secure desktop is active, but the Secure Desktop service isn't installed.");
                }

                return;
            }

            connecting = true;
            lastAttempt = Environment.TickCount64;
            _ = Task.Run(Connect);
        }

        /// <summary>Called when this app's desktop is active again.</summary>
        internal static void OnDesktopBack()
        {
            if (Active)
            {
                Disconnect("the secure desktop closed");
            }
        }

        /// <summary>Passes one input event to the helper. False when not active or on failure (then upstream's path runs).</summary>
        internal static bool TryForward(NativeMethods.INPUT i)
        {
            NamedPipeClientStream pipe = System.Threading.Volatile.Read(ref input);
            if (pipe == null)
            {
                return false;
            }

            byte[] message = i.type == 1
                ? SecureDesktopProtocol.EncodeKey((ushort)i.ki.wVk, (ushort)i.ki.wScan, (uint)i.ki.dwFlags)
                : SecureDesktopProtocol.EncodeMouse(i.mi.dx, i.mi.dy, i.mi.mouseData, (uint)i.mi.dwFlags);
            try
            {
                lock (Gate)
                {
                    pipe.Write(message, 0, message.Length);
                }

                return true;
            }
            catch (IOException)
            {
                Disconnect("the helper closed");
                return false;
            }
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
                    using var control = new NamedPipeClientStream(".", SecureDesktopProtocol.ControlPipe, PipeDirection.InOut);
                    control.Connect(2000);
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

        private static void Connect()
        {
            try
            {
                using (var control = new NamedPipeClientStream(".", SecureDesktopProtocol.ControlPipe, PipeDirection.InOut))
                {
                    control.Connect(2000);
                    control.WriteByte(SecureDesktopProtocol.StartHelper);
                    if (control.ReadByte() != 1)
                    {
                        Logger.Log("Secure desktop: the service couldn't start its helper.");
                        return;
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
                        lock (Gate)
                        {
                            input = pipe;
                        }

                        Logger.Log("Secure desktop: input from other PCs now goes to the UAC prompt or lock screen.");
                        return;
                    }
                    catch (Exception e) when (e is System.TimeoutException or IOException or UnauthorizedAccessException)
                    {
                        lastError = e.GetType().Name;
                        pipe.Dispose();
                    }
                }

                Logger.Log($"Secure desktop: couldn't reach the helper ({lastError}).");
            }
            catch (Exception e) when (e is System.TimeoutException or IOException or UnauthorizedAccessException)
            {
                Logger.Log($"Secure desktop: couldn't reach the service ({e.GetType().Name}).");
            }
            finally
            {
                connecting = false;
            }
        }

        private static void Disconnect(string why)
        {
            NamedPipeClientStream old;
            lock (Gate)
            {
                old = input;
                input = null;
            }

            if (old != null)
            {
                old.Dispose();
                Logger.Log($"Secure desktop: back to normal ({why}).");
            }
        }
    }
}
