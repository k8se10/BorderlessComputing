// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

using MouseWithoutBorders.Core;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

using Thread = System.Threading.Thread;

// Borderless Computing: new file. Controller sharing: a controller plugged into one PC works on whichever PC is active
// (the one the keyboard and mouse are on), with no unplugging, like the mouse and keyboard themselves.
//
// - The real controller stays on its PC and is read in shared mode (XInput, ~500 times a second).
// - Every PC that uses it has a virtual Xbox 360 controller (ViGEmBus) that stays plugged in. Only the active PC's
//   copy moves; the others rest at neutral. Switching moves nothing, so games never see a controller unplug.
// - On the controller's own PC, HidHide hides the real one from games (this app is allow-listed), and a local virtual
//   copy is fed while this PC is active. Without HidHide, games here also see the real controller.
// - Rumble goes back to the real controller.
// - Never strand input: when the active PC changes, the previous one gets a neutral state, and a remote copy that
//   hears nothing for 1.5 s returns to neutral by itself.
//
// Wire format (all small packets): GamepadActive Md.X = active machine ID, sent to all PCs.
// GamepadState Md.X = slot | buttons << 8 | left trigger << 24, Md.Y = LX | LY << 16, Md.WheelDelta = RX | RY << 16,
// Md.dwFlags = right trigger. GamepadRumble Md.X = slot, Md.Y = large motor, Md.WheelDelta = small motor (0-255).
namespace MouseWithoutBorders.Class
{
    internal static class GamepadShare
    {
        private const int MaxPads = 4;
        private const int PollMs = 2;
        private const long MinSendIntervalMs = 4;
        private const long KeepAliveMs = 100;
        private const long RemoteTimeoutMs = 1500;
        private const long ReannounceMs = 2000;

        private static readonly object Gate = new();
        private static readonly ConcurrentDictionary<(uint Src, int Slot), RemotePad> RemotePads = new();
        private static readonly PadState[] LastSent = new PadState[MaxPads];
        private static readonly long[] LastSentAt = new long[MaxPads];
        private static readonly Mirror[] Mirrors = new Mirror[MaxPads];
        private static readonly HashSet<string> OwnDevices = new(StringComparer.OrdinalIgnoreCase);

        private static Thread worker;
        private static volatile bool running;
        private static ViGEmClient client;
        private static bool hiding;
        private static volatile uint active;
        private static volatile bool announcePending;
        private static volatile bool activeIsOurs;
        private static long lastAnnounce;
        private static ID sentTo = ID.NONE;

        /// <summary>Why sharing can't fully work on this PC, in plain words for the UI, or null.</summary>
        internal static string Problem { get; private set; }

        internal static void EnsureStarted()
        {
            lock (Gate)
            {
                if (running || !Setting.Values.ShareControllers)
                {
                    return;
                }

                running = true;
                active = (uint)Common.MachineID;
                worker = new Thread(Run) { IsBackground = true, Name = "Borderless Computing controller sharing", Priority = ThreadPriority.AboveNormal };
                worker.Start();
            }
        }

        internal static void Stop()
        {
            Thread t;
            lock (Gate)
            {
                if (!running)
                {
                    return;
                }

                running = false;
                t = worker;
            }

            t?.Join(5000);
        }

        /// <summary>The setting changed: stop, and start again if it's on.</summary>
        internal static void Restart()
        {
            new Thread(() =>
            {
                Stop();
                Problem = null;
                EnsureStarted();
            }) { IsBackground = true }.Start();
        }

        /// <summary>This PC switched the active PC (or became active). Cheap: the worker thread announces it.</summary>
        internal static void NoteLocalSwitch(ID machine)
        {
            active = (uint)machine;
            activeIsOurs = true;
            announcePending = true;
        }

        internal static void OnActiveAnnounced(ID from, ID machine)
        {
            if (machine is ID.NONE)
            {
                return;
            }

            active = (uint)machine;
            activeIsOurs = false;
        }

        /// <summary>A controller plugged into another PC: drive our virtual copy of it.</summary>
        internal static void OnRemoteState(ID from, MOUSEDATA md)
        {
            if (!running)
            {
                return;
            }

            int slot = md.X & 0xFF;
            if (slot >= MaxPads)
            {
                return;
            }

            var state = new PadState
            {
                Buttons = (ushort)((md.X >> 8) & 0xFFFF),
                LeftTrigger = (byte)((md.X >> 24) & 0xFF),
                RightTrigger = (byte)(md.dwFlags & 0xFF),
                LX = (short)(md.Y & 0xFFFF),
                LY = (short)((md.Y >> 16) & 0xFFFF),
                RX = (short)(md.WheelDelta & 0xFFFF),
                RY = (short)((md.WheelDelta >> 16) & 0xFFFF),
            };

            RemotePad pad = RemotePads.GetOrAdd(((uint)from, slot), _ => new RemotePad { Source = from, Slot = slot });
            pad.LastHeard = Common.GetTick();
            pad.Latest = state;
            if (pad.Target != null)
            {
                pad.Submit(state);
            }
        }

        /// <summary>A game on another PC set rumble on our controller.</summary>
        internal static void OnRumble(MOUSEDATA md)
        {
            int slot = md.X & 0xFF;
            if (slot < MaxPads)
            {
                SetRumble(slot, (byte)md.Y, (byte)md.WheelDelta);
            }
        }

        private static void Run()
        {
            _ = TimeBeginPeriod(1);
            try
            {
                if (!Init())
                {
                    return;
                }

                while (running)
                {
                    Tick();
                    Thread.Sleep(PollMs);
                }
            }
            catch (Exception e)
            {
                Logger.Log($"Controller sharing stopped: {e.GetType().Name}: {e.Message}");
                Problem = "Controller sharing stopped after an error. Check the log in About.";
            }
            finally
            {
                Shutdown();
                _ = TimeEndPeriod(1);
            }
        }

        private static bool Init()
        {
            HidHideControl.Restore(); // leftovers from a crash
            try
            {
                client = new ViGEmClient();
            }
            catch (Exception e)
            {
                Logger.Log($"Controller sharing is off: ViGEmBus isn't available ({e.GetType().Name}).");
                Problem = "ViGEmBus isn't installed, so controllers can't be shared with or from this PC. Install it with the Borderless Computing setup.";
                running = false;
                return false;
            }

            hiding = HidHideControl.Available;
            Problem = hiding ? null : "HidHide isn't installed, so while another PC uses a controller plugged in here, games on this PC see it too. Install it with the Borderless Computing setup.";
            Logger.Log($"Controller sharing is on{(hiding ? " (with HidHide)" : " (HidHide not installed: games here also see shared controllers)")}.");
            return true;
        }

        private static void Tick()
        {
            long now = Common.GetTick();

            // 1. Tell the other PCs which PC is active (on change, and now and then if we set it).
            if (announcePending || (activeIsOurs && now - lastAnnounce > ReannounceMs))
            {
                announcePending = false;
                lastAnnounce = now;
                var package = new DATA { Type = PackageType.GamepadActive, Des = ID.ALL };
                package.Md.X = (int)active;
                Common.SkSend(package, null);
            }

            ID target = (ID)active;
            bool localActive = target == Common.MachineID || target is ID.ALL or ID.NONE;

            // 2. Our own controllers: read them and send them where they belong.
            HashSet<int> ownSlots = OwnSlots();
            for (int slot = 0; slot < MaxPads; slot++)
            {
                if (ownSlots.Contains(slot))
                {
                    continue;
                }

                if (XInputGetState((uint)slot, out XINPUT_STATE raw) != 0)
                {
                    if (Mirrors[slot] != null)
                    {
                        Mirrors[slot].Submit(default);
                    }

                    continue;
                }

                PadState state = PadState.From(raw.Gamepad);
                if (hiding && Mirrors[slot] == null)
                {
                    Mirrors[slot] = CreateMirror(slot);
                    HideRealControllers();

                    // The new virtual controller now holds an XInput slot too: start the next pass with it known as ours.
                    return;
                }

                Mirrors[slot]?.Submit(localActive ? state : default);

                if (!localActive && (!state.Equals(LastSent[slot]) || now - LastSentAt[slot] >= KeepAliveMs) && now - LastSentAt[slot] >= MinSendIntervalMs)
                {
                    Send(target, slot, state);
                    sentTo = target;
                }
            }

            // 3. The active PC moved away from a PC we were feeding: leave it at neutral (never strand input).
            if (sentTo != ID.NONE && (localActive || sentTo != target))
            {
                for (int slot = 0; slot < MaxPads; slot++)
                {
                    Send(sentTo, slot, default);
                }

                sentTo = ID.NONE;
            }

            // 4. Controllers from other PCs: create virtual copies, and rest any that went quiet.
            foreach (RemotePad pad in RemotePads.Values)
            {
                if (pad.Target == null)
                {
                    pad.Target = CreateTarget(out _);
                    pad.Target.FeedbackReceived += (_, e) => SendRumble(pad.Source, pad.Slot, e.LargeMotor, e.SmallMotor);
                    pad.Submit(pad.Latest);
                    Logger.Log($"Controller sharing: added a virtual controller for controller {pad.Slot + 1} of PC {(uint)pad.Source}.");
                }
                else if (now - pad.LastHeard > RemoteTimeoutMs && !pad.LastSubmitted.Equals(default(PadState)))
                {
                    pad.Submit(default);
                }
            }
        }

        private static void Send(ID to, int slot, PadState s)
        {
            var package = new DATA { Type = PackageType.GamepadState, Des = to };
            package.Md.X = slot | (s.Buttons << 8) | (s.LeftTrigger << 24);
            package.Md.Y = (ushort)s.LX | (s.LY << 16);
            package.Md.WheelDelta = (ushort)s.RX | (s.RY << 16);
            package.Md.dwFlags = s.RightTrigger;
            Common.SkSend(package, null);
            LastSent[slot] = s;
            LastSentAt[slot] = Common.GetTick();
        }

        private static void SendRumble(ID to, int slot, byte large, byte small)
        {
            var package = new DATA { Type = PackageType.GamepadRumble, Des = to };
            package.Md.X = slot;
            package.Md.Y = large;
            package.Md.WheelDelta = small;
            Common.SkSend(package, null);
        }

        private static void SetRumble(int slot, byte large, byte small)
        {
            var vibration = new XINPUT_VIBRATION { LeftMotorSpeed = (ushort)(large * 257), RightMotorSpeed = (ushort)(small * 257) };
            _ = XInputSetState((uint)slot, ref vibration);
        }

        private static Mirror CreateMirror(int physicalSlot)
        {
            var mirror = new Mirror { Target = CreateTarget(out int userIndex) };
            mirror.Target.FeedbackReceived += (_, e) => SetRumble(physicalSlot, e.LargeMotor, e.SmallMotor);
            Logger.Log($"Controller sharing: controller {physicalSlot + 1} found; games on this PC use its virtual copy (slot {userIndex + 1}).");
            return mirror;
        }

        /// <summary>Connects a virtual Xbox 360 controller and records its devices as ours (never hidden).</summary>
        private static IXbox360Controller CreateTarget(out int userIndex)
        {
            List<string> before = hiding ? HidHideControl.GamingDeviceInstances() : [];
            IXbox360Controller target = client.CreateXbox360Controller();
            target.AutoSubmitReport = false;
            target.Connect();

            userIndex = -1;
            for (int i = 0; i < 100 && userIndex < 0; i++)
            {
                try
                {
                    userIndex = target.UserIndex;
                }
                catch (Exception)
                {
                    Thread.Sleep(10);
                }
            }

            if (hiding)
            {
                for (int i = 0; i < 20; i++)
                {
                    List<string> added = HidHideControl.GamingDeviceInstances().Except(before, StringComparer.OrdinalIgnoreCase).ToList();
                    if (added.Count > 0)
                    {
                        foreach (string instance in added)
                        {
                            OwnDevices.UnionWith(HidHideControl.ControllerChain(instance));
                        }

                        break;
                    }

                    Thread.Sleep(50);
                }
            }

            OwnTargets.Add(target);
            if (userIndex is >= 0 and < MaxPads)
            {
                OwnSlotSet.Add(userIndex);
            }
            else
            {
                Logger.Log("Controller sharing: a virtual controller got no XInput slot (all 4 are in use).");
            }

            return target;
        }

        private static readonly List<IXbox360Controller> OwnTargets = [];

        // XInput slots taken by our own virtual controllers, recorded as each one is created (never read them as real ones).
        private static readonly HashSet<int> OwnSlotSet = [];

        private static HashSet<int> OwnSlots() => OwnSlotSet;

        /// <summary>Hides every real XInput controller (and its XUSB device) from games here; never our own virtual ones.</summary>
        private static void HideRealControllers()
        {
            var hide = new List<string>();
            foreach (string instance in HidHideControl.GamingDeviceInstances())
            {
                if (OwnDevices.Contains(instance) || !instance.Contains("IG_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                hide.AddRange(HidHideControl.ControllerChain(instance).Where(d => !OwnDevices.Contains(d)));
            }

            if (hide.Count > 0)
            {
                HidHideControl.Hide(hide);
            }
        }

        private static void Shutdown()
        {
            if (sentTo != ID.NONE)
            {
                for (int slot = 0; slot < MaxPads; slot++)
                {
                    Send(sentTo, slot, default);
                }

                sentTo = ID.NONE;
            }

            foreach (IXbox360Controller t in OwnTargets)
            {
                try
                {
                    t.Disconnect();
                }
                catch (Exception)
                {
                }
            }

            OwnTargets.Clear();
            OwnSlotSet.Clear();
            OwnDevices.Clear();
            RemotePads.Clear();
            Array.Clear(Mirrors);
            client?.Dispose();
            client = null;
            if (hiding)
            {
                HidHideControl.Restore();
            }

            Logger.Log("Controller sharing stopped.");
        }

        private struct PadState : IEquatable<PadState>
        {
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short LX;
            public short LY;
            public short RX;
            public short RY;

            public static PadState From(XINPUT_GAMEPAD g) => new()
            {
                Buttons = g.Buttons,
                LeftTrigger = g.LeftTrigger,
                RightTrigger = g.RightTrigger,
                LX = g.ThumbLX,
                LY = g.ThumbLY,
                RX = g.ThumbRX,
                RY = g.ThumbRY,
            };

            public readonly bool Equals(PadState o) => Buttons == o.Buttons && LeftTrigger == o.LeftTrigger && RightTrigger == o.RightTrigger
                && LX == o.LX && LY == o.LY && RX == o.RX && RY == o.RY;

            public override readonly bool Equals(object obj) => obj is PadState o && Equals(o);

            public override readonly int GetHashCode() => HashCode.Combine(Buttons, LeftTrigger, RightTrigger, LX, LY, RX, RY);
        }

        private class Mirror
        {
            public IXbox360Controller Target;
            public PadState LastSubmitted;
            private bool submittedOnce;

            public void Submit(PadState s)
            {
                if (Target == null || (submittedOnce && s.Equals(LastSubmitted)))
                {
                    return;
                }

                lock (this)
                {
                    Target.SetButtonsFull(s.Buttons);
                    Target.SetSliderValue(Xbox360Slider.LeftTrigger, s.LeftTrigger);
                    Target.SetSliderValue(Xbox360Slider.RightTrigger, s.RightTrigger);
                    Target.SetAxisValue(Xbox360Axis.LeftThumbX, s.LX);
                    Target.SetAxisValue(Xbox360Axis.LeftThumbY, s.LY);
                    Target.SetAxisValue(Xbox360Axis.RightThumbX, s.RX);
                    Target.SetAxisValue(Xbox360Axis.RightThumbY, s.RY);
                    Target.SubmitReport();
                    LastSubmitted = s;
                    submittedOnce = true;
                }
            }
        }

        private sealed class RemotePad : Mirror
        {
            public ID Source;
            public int Slot;
            public long LastHeard;
            public PadState Latest;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_GAMEPAD
        {
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short ThumbLX;
            public short ThumbLY;
            public short ThumbRX;
            public short ThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint PacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_VIBRATION
        {
            public ushort LeftMotorSpeed;
            public ushort RightMotorSpeed;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState(uint userIndex, out XINPUT_STATE state);

        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
        private static extern uint XInputSetState(uint userIndex, ref XINPUT_VIBRATION vibration);

        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint TimeBeginPeriod(uint period);

        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint TimeEndPeriod(uint period);
    }
}
