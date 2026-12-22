// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

using MouseWithoutBorders.Core;

using Thread = System.Threading.Thread;

// Borderless Computing: new file. Keeps the low-level keyboard and mouse hooks fast.
// Upstream sent each key and mouse packet from inside the hook (SkSend: a lock plus a socket write). Over the internet
// tunnel that write can stall, and the controller-sharing thread sends through the same lock. A hook that misses
// Windows' deadline is silently removed by Windows, after which every key (Win, Alt+Tab, Ctrl) acted on the local PC.
// The hooks now only queue packets; one sender thread delivers them in order. A watchdog reinstalls the hooks if
// Windows removed them anyway.
namespace MouseWithoutBorders.Class
{
    internal static class HookSender
    {
        private static readonly BlockingCollection<DATA> Queue = new(new ConcurrentQueue<DATA>(), 8192);
        private static readonly object StartGate = new();
        private static Thread sender;
        private static long dropped;

        /// <summary>Called from the hook: snapshot the package and return immediately.</summary>
        internal static void Enqueue(DATA package)
        {
            EnsureSender();
            if (!Queue.TryAdd(new DATA(package.Bytes)))
            {
                if (dropped++ % 500 == 0)
                {
                    Logger.Log("Input queue full (the connection is stalled); dropping input until it recovers.");
                }
            }
        }

        private static void EnsureSender()
        {
            if (sender != null)
            {
                return;
            }

            lock (StartGate)
            {
                if (sender != null)
                {
                    return;
                }

                sender = new Thread(Run) { IsBackground = true, Name = "Borderless Computing input sender", Priority = System.Threading.ThreadPriority.Highest };
                sender.Start();
            }
        }

        private static void Run()
        {
            foreach (DATA package in Queue.GetConsumingEnumerable())
            {
                try
                {
                    Common.SkSend(package, null);

                    // Upstream paused 10 ms after button and key releases (inside the hook); keep that here.
                    if ((package.Type == PackageType.Mouse && package.Md.dwFlags is WM.WM_LBUTTONUP or WM.WM_RBUTTONUP)
                        || (package.Type == PackageType.Keyboard && package.Kd.dwFlags is WM.WM_KEYUP or WM.WM_SYSKEYUP))
                    {
                        Thread.Sleep(10);
                    }
                }
                catch (Exception e)
                {
                    Logger.Log(e);
                }
            }
        }

        // ---- Watchdog: reinstall the hooks if Windows removed them ----
        private static uint lastInputTick;
        private static ulong lastHookCalls;
        private static int silentChecks;

        /// <summary>Called about once a second (UI timer). Cheap.</summary>
        internal static void CheckHooks()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref info) || Common.Hook == null || !WinAPI.IsMyDesktopActive())
            {
                return;
            }

            ulong calls = Event.InputEventCount;
            bool inputHappened = info.dwTime != lastInputTick;
            bool hookCalled = calls != lastHookCalls;
            lastInputTick = info.dwTime;
            lastHookCalls = calls;

            silentChecks = inputHappened && !hookCalled ? silentChecks + 1 : 0;
            if (silentChecks >= 2)
            {
                silentChecks = 0;
                Logger.Log("Windows removed the keyboard/mouse hooks (input arrived but the hooks weren't called). Reinstalling them.");
                Common.DoSomethingInTheInputCallbackThread(() =>
                {
                    Common.Hook?.Stop();
                    Common.Hook = null;
                    Common.InputCallbackForm?.InstallKeyboardAndMouseHook();
                });
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    }
}
