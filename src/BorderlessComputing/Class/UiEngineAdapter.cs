// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

using BorderlessComputing.P2P;
using BorderlessComputing.UI.Engine;
using Microsoft.PowerToys.Settings.UI.Library;
using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Borderless Computing: connects the new UI (BorderlessComputing.UI) to MWB's engine. Every change goes through
    /// the same calls the original settings window (frmMatrix) used, so behaviour matches upstream.
    /// Always called on MWB's UI thread.
    /// </summary>
    internal sealed class UiEngineAdapter : IEngine
    {
        private static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BorderlessComputing");

        private static string P2PConfigPath => Path.Combine(DataDirectory, "p2p.json");

        private static long lastSnapshotErrorLog;

        // Borderless Computing: the UI shows "Engine not ready" when this throws, and swallowed the reason. Log it.
        public EngineSnapshot GetSnapshot()
        {
            try
            {
                return BuildSnapshot();
            }
            catch (Exception e)
            {
                if (Environment.TickCount64 - lastSnapshotErrorLog > 60_000)
                {
                    lastSnapshotErrorLog = Environment.TickCount64;
                    Logger.Log($"UI snapshot failed: {e}");
                }

                // v0.5.4: a type that failed to load stays broken for the whole run; a restart fixes it.
                if (UiHost.IsLoadFailure(e))
                {
                    UiHost.RestartAfterLoadFailure(e);
                }

                throw;
            }
        }

        private EngineSnapshot BuildSnapshot()
        {
            string me = Common.MachineName?.Trim() ?? string.Empty;
            string[] matrix = MachineStuff.MachineMatrix ?? Array.Empty<string>();
            TunnelStatus tunnel = PeerTunnel.GetStatus();

            var layout = new List<Device>();
            for (int i = 0; i < MachineStuff.MAX_MACHINE; i++)
            {
                string name = i < matrix.Length ? matrix[i]?.Trim() : null;
                layout.Add(string.IsNullOrEmpty(name) ? null : DescribeDevice(name, me, tunnel));
            }

            P2PConfig config = P2PConfig.Load(P2PConfigPath);
            var links = tunnel.Peers.Select(p => new PeerLinkInfo(p.Name, p.Path, p.Linked)).ToList();
            string problem = P2PIntegration.LocalProblem ?? tunnel.Problem;
            var internet = new InternetStatus(config.Enabled, config.EffectiveRelayUrl, tunnel.RelayConnected, problem ?? tunnel.NatSummary, links)
            {
                Problem = problem,
            };

            var inLayout = new HashSet<string>(layout.Where(d => d != null).Select(d => d.Name), StringComparer.OrdinalIgnoreCase);
            var available = tunnel.Peers.Where(p => p.Linked && !inLayout.Contains(p.Name)).Select(p => p.Name).ToList();
            return new EngineSnapshot(me, layout, Setting.Values.MatrixOneRow, ActiveMachineName(), ReadOptions(), internet, System.Windows.Forms.Application.ProductVersion)
            {
                Available = available,

                // Borderless Computing: the screen arrangement editor (issue #18).
                Screens = ScreenLayout.Snapshot().Select(p => new PcScreens(p.Name, p.Self, p.Offset.X, p.Offset.Y, p.Monitors.Select(m => new ScreenInfo(m.Left, m.Top, m.Width, m.Height, m.Primary)).ToList())).ToList(),
            };
        }

        public void SetScreenOffsets(IReadOnlyDictionary<string, (int X, int Y)> offsets) =>
            ScreenLayout.SetOffsets(offsets.ToDictionary(o => o.Key, o => new System.Drawing.Point(o.Value.X, o.Value.Y), StringComparer.OrdinalIgnoreCase));

        public void IdentifyScreens() => ScreenLayout.Identify();

        public void SetLayout(IReadOnlyList<string> slots, bool oneRow)
        {
            string[] st = new string[MachineStuff.MAX_MACHINE];
            for (int i = 0; i < st.Length; i++)
            {
                st[i] = i < slots.Count ? slots[i] ?? string.Empty : string.Empty;
            }

            MachineStuff.MachineMatrix = st;
            Setting.Values.MatrixOneRow = oneRow;
            MachineStuff.SendMachineMatrix();
            MachineStuff.UpdateClientSockets("Layout changed in the UI");
            Setting.Values.SaveSettings();
        }

        public void AddToLayout(string name, int slot)
        {
            P2PIntegration.SetIgnored(name, false);
            P2PIntegration.TryAddToLayout(name, slot);
            MachineStuff.UpdateClientSockets("Added from the UI");
        }

        // MWB's way of adding a PC on the same network, without the relay: upstream's ConnectToMachine steps, but keeping
        // the PCs already in the layout.
        public string AddByName(string name, int slot)
        {
            name = (name ?? string.Empty).Trim().TrimStart('\\').ToUpperInvariant();
            if (name.Length is 0 or > 32 || name.Any(c => char.IsWhiteSpace(c) || c is ',' or ':' or '/' or '\\'))
            {
                return "Enter the PC's name as its own Borderless Computing window shows it.";
            }

            if (name.Equals(Common.MachineName?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return "That's this PC. Enter the other PC's name.";
            }

            P2PIntegration.SetIgnored(name, false);
            if (!MachineStuff.InMachineMatrix(name) && !P2PIntegration.TryAddToLayout(name, slot))
            {
                return "The layout is full. Remove a PC first.";
            }

            _ = MachineStuff.MachinePool.LearnMachine(name);
            MachineStuff.UpdateMachinePoolStringSetting();
            SocketStuff.InvalidKeyFound = false;
            InitAndCleanup.ReopenSocketDueToReadError = true;
            Common.ReopenSockets(true);
            MachineStuff.SendMachineMatrix();
            Setting.Values.SaveSettings();
            return null;
        }

        public void RemoveFromLayout(string name)
        {
            P2PIntegration.SetIgnored(name, true);
            string[] current = MachineStuff.MachineMatrix ?? Array.Empty<string>();
            string[] st = new string[MachineStuff.MAX_MACHINE];
            for (int i = 0; i < st.Length; i++)
            {
                string slot = i < current.Length ? current[i]?.Trim() ?? string.Empty : string.Empty;
                st[i] = slot.Equals(name, StringComparison.OrdinalIgnoreCase) ? string.Empty : slot;
            }

            MachineStuff.MachineMatrix = st;
            MachineStuff.SendMachineMatrix();
        }

        public void SetOptions(EngineOptions o)
        {
            bool wrapChanged = Setting.Values.MatrixCircle != o.WrapMouse;
            Setting.Values.EasyMouse = (int)(o.EdgeSwitching switch
            {
                EdgeSwitching.Off => EasyMouseOption.Disable,
                EdgeSwitching.WithCtrl => EasyMouseOption.Ctrl,
                EdgeSwitching.WithShift => EasyMouseOption.Shift,
                _ => EasyMouseOption.Enable,
            });
            Setting.Values.MatrixCircle = o.WrapMouse;
            Setting.Values.HideMouse = o.HideMouseAtEdge;
            Setting.Values.BlockMouseAtCorners = o.BlockCorners;
            Setting.Values.MoveMouseRelatively = o.MoveRelatively;
            Setting.Values.RespectMouseCapture = o.RespectMouseCapture;
            Setting.Values.GamingMode = o.GamingMode;
            Setting.Values.SecureDesktopControl = o.SecureDesktopControl;
            Setting.Values.PlaySounds = o.PlaySounds;
            Setting.Values.SwitchGlow = o.SwitchGlow;
            Setting.Values.Theme = (int)o.Theme;
            Setting.Values.GlassTint = o.GlassTint;
            if (Setting.Values.ShareControllers != o.ShareControllers)
            {
                Setting.Values.ShareControllers = o.ShareControllers;
                GamepadShare.Restart();
            }

            Setting.Values.ShareClipboard = o.ShareClipboard;
            bool files = o.ShareClipboard && o.TransferFiles;
            if (Setting.Values.TransferFile != files)
            {
                Setting.Values.TransferFile = files;
                Clipboard.HasSwitchedMachineSinceLastCopy = true; // as upstream: offer what's already copied again
            }

            Setting.Values.DisableEasyMouseWhenForegroundWindowIsFullscreen = o.FullscreenKeepsMouse;
            Setting.Values.EasyMouseFullscreenSwitchBlockExcludedApps = Lines(o.FullscreenExceptions).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Setting.Values.ShowClipNetStatus = o.StatusMessages;
            Setting.Values.Name2IP = o.PcAddresses ?? string.Empty;
            if (o.SwitchKeys != ReadSwitchKeys())
            {
                Setting.Values.HotKeySwitchMachine = o.SwitchKeys switch
                {
                    SwitchKeys.Digits => '1',
                    SwitchKeys.Off => 0,
                    _ => (int)VK.F1,
                };
            }

            Setting.Values.BlockScreenSaver = o.BlockScreenSaver;
            Setting.Values.SameSubNetOnly = o.SameSubnetOnly;
            Setting.Values.ReverseLookup = o.ValidateRemoteIp;
            if (!(Setting.Values.DrawMouse = o.DrawMouseCursor))
            {
                CustomCursor.ShowFakeMouseCursor(int.MinValue, int.MinValue);
            }

            if (wrapChanged)
            {
                MachineStuff.SendMachineMatrix();
            }

            Setting.Values.SaveSettings(); // most setters above don't save by themselves
        }

        private static IEnumerable<string> Lines(string text) =>
            (text ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private static SwitchKeys ReadSwitchKeys() => Setting.Values.HotKeySwitchMachine switch
        {
            0 => SwitchKeys.Off,
            '1' => SwitchKeys.Digits,
            _ => SwitchKeys.FunctionKeys,
        };

        public string SetShortcut(ShortcutId id, KeyCombo keys)
        {
            var s = Setting.Values;
            HotkeySettings wanted = keys == null ? new HotkeySettings() : new HotkeySettings(keys.Win, keys.Ctrl, keys.Alt, keys.Shift, keys.Key);
            if (keys != null)
            {
                if (keys.Problem is string problem)
                {
                    return problem;
                }

                int first = s.HotKeySwitchMachine;
                if (first != 0 && keys.Ctrl && keys.Alt && !keys.Shift && !keys.Win && keys.Key >= first && keys.Key < first + MachineStuff.MAX_MACHINE)
                {
                    return "Those keys already go straight to a PC.";
                }

                var others = new[] { (ShortcutId.AllPcs, s.HotKeySwitch2AllPC), (ShortcutId.EdgeSwitching, s.HotKeyToggleEasyMouse), (ShortcutId.Lock, s.HotKeyLockMachine), (ShortcutId.Reconnect, s.HotKeyReconnect) };
                if (others.Any(o => o.Item1 != id && o.Item2 is { } used && used.Code == wanted.Code && used.Win == wanted.Win && used.Ctrl == wanted.Ctrl && used.Alt == wanted.Alt && used.Shift == wanted.Shift))
                {
                    return "Another shortcut already uses those keys.";
                }
            }

            switch (id)
            {
                case ShortcutId.AllPcs:
                    s.HotKeySwitch2AllPC = wanted;
                    break;
                case ShortcutId.EdgeSwitching:
                    s.HotKeyToggleEasyMouse = wanted;
                    break;
                case ShortcutId.Lock:
                    s.HotKeyLockMachine = wanted;
                    break;
                default:
                    s.HotKeyReconnect = wanted;
                    break;
            }

            s.SaveSettings();
            return null;
        }

        public void SetInternet(bool enabled, string relayUrl)
        {
            var config = P2PConfig.Load(P2PConfigPath);
            config.Enabled = enabled;
            config.RelayUrl = relayUrl ?? string.Empty;
            config.Save(P2PConfigPath);
            P2PIntegration.EnsureStarted(Common.Sk?.TcpPort ?? Setting.Values.TcpPort);
        }

        public string GetPairingKey() => Encryption.MyKey ?? string.Empty;

        public string GenerateNewPairingKey()
        {
            EnableInternet();
            string key = Encryption.CreateRandomKey();
            ApplyKey(key, generated: true);
            return key;
        }

        public string SetPairingKey(string key)
        {
            key = PairingCode.Normalize(key);
            if (!Encryption.IsKeyValid(key, out string error))
            {
                return "Codes are at least 16 characters. Check you've entered all of it.";
            }

            // PCs with the same code find each other through the relay, so make sure it's on.
            EnableInternet();
            ApplyKey(key, generated: false);
            return null;
        }

        private static void EnableInternet()
        {
            var config = P2PConfig.Load(P2PConfigPath);
            if (!config.Enabled)
            {
                config.Enabled = true;
                config.Save(P2PConfigPath);
            }
        }

        public void Reconnect()
        {
            Common.LastReconnectByHotKeyTime = Common.GetTick();
            InitAndCleanup.PleaseReopenSocket = InitAndCleanup.REOPEN_WHEN_HOTKEY;
        }

        // Borderless Computing: the window's sounds (v0.5.4).
        public void PlaySound(UiSound sound) => Sounds.Play(sound switch
        {
            UiSound.ToggleOn => SoundKind.ToggleOn,
            UiSound.ToggleOff => SoundKind.ToggleOff,
            UiSound.Success => SoundKind.Success,
            UiSound.Error => SoundKind.Error,
            _ => SoundKind.Click,
        });

        public void OpenLogsFolder()
        {
            string logs = Path.Combine(DataDirectory, "Logs");
            Directory.CreateDirectory(logs);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + logs + "\"") { UseShellExecute = true });
        }

        private static void ApplyKey(string key, bool generated)
        {
            // Same sequence as frmMatrix's new-key and OK handlers.
            Setting.Values.MyKey = key;
            Encryption.MyKey = key;
            Encryption.GeneratedKey = generated;
            SocketStuff.InvalidKeyFound = false;
            InitAndCleanup.ReopenSocketDueToReadError = true;
            Common.ReopenSockets(true);
        }

        internal static Device DescribeDevice(string name, string me, TunnelStatus tunnel)
        {
            if (name.Equals(me, StringComparison.OrdinalIgnoreCase))
            {
                return new Device(name, DeviceState.ThisPc, "Running here");
            }

            SocketStatus best = SocketStatus.NA;
            SocketStuff sk = Common.Sk;
            if (sk != null)
            {
                lock (sk.TcpSocketsLock)
                {
                    foreach (TcpSk t in sk.TcpSockets)
                    {
                        if (t != null && name.Equals(t.MachineName, StringComparison.OrdinalIgnoreCase) && Rank(t.Status) > Rank(best))
                        {
                            best = t.Status;
                        }
                    }
                }
            }

            var link = tunnel.Peers.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (best == SocketStatus.Connected)
            {
                return new Device(name, DeviceState.Connected, link is { Linked: true } ? link.Path : "Same network");
            }

            if (best is SocketStatus.Resolving or SocketStatus.Connecting or SocketStatus.Handshaking || link != null)
            {
                return new Device(name, DeviceState.Connecting, link?.Path ?? "Looking on this network");
            }

            return new Device(name, DeviceState.Offline, best == SocketStatus.InvalidKey ? "Pairing code doesn't match" : "Not found");
        }

        private static int Rank(SocketStatus status) => status switch
        {
            // A wrong code stays visible while the PC's other ports are tried (LanPorts).
            SocketStatus.Connected => 4,
            SocketStatus.Handshaking => 3,
            SocketStatus.InvalidKey => 2,
            SocketStatus.Connecting or SocketStatus.Resolving => 1,
            _ => 0,
        };

        private static string ActiveMachineName()
        {
            ID active = Common.DesMachineID;
            if (active is ID.NONE or ID.ALL)
            {
                return null;
            }

            var found = MachineStuff.MachinePool.TryFindMachineByID(active);
            return found.Count > 0 ? found[0].Name : null;
        }

        private static EngineOptions ReadOptions()
        {
            var s = Setting.Values;
            return new EngineOptions
            {
                EdgeSwitching = (EasyMouseOption)s.EasyMouse switch
                {
                    EasyMouseOption.Disable => EdgeSwitching.Off,
                    EasyMouseOption.Ctrl => EdgeSwitching.WithCtrl,
                    EasyMouseOption.Shift => EdgeSwitching.WithShift,
                    _ => EdgeSwitching.Always,
                },
                WrapMouse = s.MatrixCircle,
                HideMouseAtEdge = s.HideMouse,
                BlockCorners = s.BlockMouseAtCorners,
                MoveRelatively = s.MoveMouseRelatively,
                RespectMouseCapture = s.RespectMouseCapture,
                GamingMode = s.GamingMode,
                ShareControllers = s.ShareControllers,
                SecureDesktopControl = s.SecureDesktopControl,
                PlaySounds = s.PlaySounds,
                SwitchGlow = s.SwitchGlow,
                Theme = s.Theme is >= 0 and <= 2 ? (AppTheme)s.Theme : AppTheme.Windows,
                GlassTint = Math.Clamp(s.GlassTint, 0, 100),
                SecureDesktopProblem = s.SecureDesktopControl ? SecureDesktopClient.Problem : null,
                ControllersProblem = s.ShareControllers ? GamepadShare.Problem : null,
                ShareClipboard = s.ShareClipboard,
                TransferFiles = s.TransferFile,
                DrawMouseCursor = s.DrawMouse,
                BlockScreenSaver = s.BlockScreenSaver,
                SameSubnetOnly = s.SameSubNetOnly,
                ValidateRemoteIp = s.ReverseLookup,
                FullscreenKeepsMouse = s.DisableEasyMouseWhenForegroundWindowIsFullscreen,
                FullscreenExceptions = string.Join("\r\n", s.EasyMouseFullscreenSwitchBlockExcludedApps ?? []),
                StatusMessages = s.ShowClipNetStatus,
                PcAddresses = s.Name2IP ?? string.Empty,
                SwitchKeys = ReadSwitchKeys(),
                Shortcuts = new[]
                {
                    new Shortcut(ShortcutId.AllPcs, "Control all PCs at once", s.HotKeySwitch2AllPC?.ToString() ?? string.Empty),
                    new Shortcut(ShortcutId.EdgeSwitching, "Turn edge switching on or off", s.HotKeyToggleEasyMouse?.ToString() ?? string.Empty),
                    new Shortcut(ShortcutId.Lock, "Lock all PCs", s.HotKeyLockMachine?.ToString() ?? string.Empty),
                    new Shortcut(ShortcutId.Reconnect, "Reconnect", s.HotKeyReconnect?.ToString() ?? string.Empty),
                },
            };
        }
    }
}
