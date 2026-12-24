// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

using Microsoft.Win32;
using MouseWithoutBorders.Core;

// Borderless Computing: new file. Drives HidHide (MIT, Nefarius Software Solutions) through its CLI so a shared
// controller can be hidden from games on its own PC while Borderless Computing (allow-listed) still reads it.
// Everything it changes is recorded in hidhide.json and undone on exit, on the next start after a crash, and by the
// uninstaller ("--restore-hidhide"), so a controller can never stay hidden. Other apps' HidHide settings (for
// example DSX's) are left as they are.
namespace MouseWithoutBorders.Class
{
    internal static class HidHideControl
    {
        internal const string RestoreArg = "--restore-hidhide";

        private static readonly string StatePath = Path.Combine(P2PIntegration.DataDirectory, "hidhide.json");
        private static string cli;

        internal static bool Available => (cli ??= FindCli()) != null;

        /// <summary>Present HID devices HidHide classes as gaming devices: (instance path, usage).</summary>
        internal static List<string> GamingDeviceInstances()
        {
            var result = new List<string>();
            string json = Run("--dev-gaming");
            if (string.IsNullOrWhiteSpace(json))
            {
                return result;
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(json);
                foreach (JsonElement group in doc.RootElement.EnumerateArray())
                {
                    if (!group.TryGetProperty("devices", out JsonElement devices))
                    {
                        continue;
                    }

                    foreach (JsonElement d in devices.EnumerateArray())
                    {
                        if (d.TryGetProperty("present", out JsonElement present) && present.GetBoolean()
                            && d.TryGetProperty("deviceInstancePath", out JsonElement path))
                        {
                            result.Add(path.GetString());
                        }
                    }
                }
            }
            catch (JsonException)
            {
                Logger.Log("HidHide: couldn't read its device list.");
            }

            return result;
        }

        /// <summary>
        /// A controller's HID device plus every parent that is the same controller (same VID/PID), up to its XInput
        /// (XUSB) device. XInput reads the XUSB device, so hiding only the HID side wouldn't hide it from XInput games.
        /// For a wired Xbox 360-style pad: HID\VID_045E&amp;PID_028E&amp;IG_00 -> USB\VID_045E&amp;PID_028E&amp;IG_00 -> USB\VID_045E&amp;PID_028E.
        /// </summary>
        internal static List<string> ControllerChain(string instance)
        {
            var chain = new List<string> { instance };
            var match = System.Text.RegularExpressions.Regex.Match(instance, @"VID_[0-9A-F]{4}&PID_[0-9A-F]{4}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            string current = instance;
            for (int i = 0; i < 4 && match.Success; i++)
            {
                string parent = ParentInstance(current);
                if (parent == null || !parent.Contains(match.Value, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                chain.Add(parent);
                current = parent;
            }

            return chain;
        }

        /// <summary>The parent device's instance path, or null.</summary>
        internal static string ParentInstance(string instance)
        {
            if (CM_Locate_DevNodeW(out uint node, instance, 0) != 0 || CM_Get_Parent(out uint parent, node, 0) != 0)
            {
                return null;
            }

            var sb = new StringBuilder(512);
            return CM_Get_Device_IDW(parent, sb, sb.Capacity, 0) == 0 ? sb.ToString() : null;
        }

        /// <summary>Hides these devices from every app except Borderless Computing, and records what changed.</summary>
        internal static void Hide(IEnumerable<string> instances)
        {
            State state = Load();
            var args = new List<string>();
            bool registeredHere = state.AppRegistered && string.Equals(state.AppPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
            if (!registeredHere && !Run("--app-list").Contains(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            {
                args.Add("--app-reg");
                args.Add(Environment.ProcessPath);
                state.AppRegistered = true;
                state.AppPath = Environment.ProcessPath; // the app moved to Program Files; unregister what was registered
            }

            string alreadyHidden = Run("--dev-list");
            foreach (string instance in instances.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (alreadyHidden.Contains(instance, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                args.Add("--dev-hide");
                args.Add(instance);
                state.Hidden.Add(instance);
            }

            if (!state.CloakTurnedOn && Run("--cloak-state").Contains("--cloak-off", StringComparison.Ordinal))
            {
                args.Add("--cloak-on");
                state.CloakTurnedOn = true;
            }

            if (args.Count > 0)
            {
                Save(state);
                Run(args.ToArray());
                Logger.Log($"HidHide: hid {state.Hidden.Count} controller device(s) from games on this PC.");
            }
        }

        /// <summary>Undoes everything recorded in hidhide.json (after a normal exit, a crash, or on uninstall).</summary>
        internal static void Restore()
        {
            State state = Load();
            if (state.Hidden.Count == 0 && !state.AppRegistered && !state.CloakTurnedOn)
            {
                return;
            }

            if (Available)
            {
                var args = new List<string>();
                foreach (string instance in state.Hidden)
                {
                    args.Add("--dev-unhide");
                    args.Add(instance);
                }

                if (state.AppRegistered)
                {
                    args.Add("--app-unreg");
                    args.Add(state.AppPath ?? Environment.ProcessPath);
                }

                if (state.CloakTurnedOn)
                {
                    args.Add("--cloak-off");
                }

                Run(args.ToArray());
                Logger.Log($"HidHide: restored ({state.Hidden.Count} controller device(s) visible to games again).");
            }

            try
            {
                File.Delete(StatePath);
            }
            catch (IOException)
            {
            }
        }

        private static string Run(params string[] args)
        {
            if (!Available)
            {
                return string.Empty;
            }

            try
            {
                var psi = new ProcessStartInfo(cli)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (string a in args)
                {
                    psi.ArgumentList.Add(a);
                }

                using Process p = Process.Start(psi);
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(15000);
                return output;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                Logger.Log($"HidHide: CLI failed ({e.GetType().Name}).");
                return string.Empty;
            }
        }

        private static string FindCli()
        {
            const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using RegistryKey uninstall = baseKey.OpenSubKey(UninstallKey);
                foreach (string sub in uninstall?.GetSubKeyNames() ?? [])
                {
                    using RegistryKey app = uninstall.OpenSubKey(sub);
                    if (string.Equals(app?.GetValue("DisplayName") as string, "HidHide", StringComparison.OrdinalIgnoreCase)
                        && app.GetValue("InstallLocation") is string location)
                    {
                        string path = Path.Combine(location, "x64", "HidHideCLI.exe");
                        if (File.Exists(path))
                        {
                            return path;
                        }
                    }
                }
            }

            string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nefarius Software Solutions", "HidHide", "x64", "HidHideCLI.exe");
            return File.Exists(fallback) ? fallback : null;
        }

        private static State Load()
        {
            try
            {
                return File.Exists(StatePath) ? JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath)) ?? new State() : new State();
            }
            catch (Exception e) when (e is IOException or JsonException)
            {
                return new State();
            }
        }

        private static void Save(State state)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
            File.WriteAllText(StatePath, JsonSerializer.Serialize(state));
        }

        private sealed class State
        {
            public List<string> Hidden { get; set; } = [];

            public bool AppRegistered { get; set; }

            public string AppPath { get; set; }

            public bool CloakTurnedOn { get; set; }
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, int flags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint parent, uint devInst, int flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_IDW(uint devInst, StringBuilder buffer, int length, int flags);
    }
}
