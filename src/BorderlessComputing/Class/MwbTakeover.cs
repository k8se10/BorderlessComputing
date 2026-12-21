// Copyright (c) Borderless Computing contributors.
// Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

using Microsoft.Win32;
using MouseWithoutBorders.Core;

// Borderless Computing: new file. The installer runs "BorderlessComputing.exe --replace-mwb" after installing.
// Borderless Computing replaces Mouse Without Borders, and the two fight over the same ports and input hooks
// (issue #10). This turns off PowerToys' Mouse Without Borders and removes the standalone Microsoft Garage one.
namespace MouseWithoutBorders.Class
{
    internal static class MwbTakeover
    {
        internal const string Arg = "--replace-mwb";

        private static readonly string[] PowerToysMwbProcesses =
            ["PowerToys.MouseWithoutBorders", "PowerToys.MouseWithoutBordersHelper"];

        internal static void Run(bool allowUninstallPrompt)
        {
            try
            {
                DisablePowerToysMwb();
            }
            catch (Exception e)
            {
                Logger.Log($"Replace MWB: PowerToys step failed: {e.GetType().Name}.");
            }

            try
            {
                RemoveGarageMwb(allowUninstallPrompt);
            }
            catch (Exception e)
            {
                Logger.Log($"Replace MWB: standalone MWB step failed: {e.GetType().Name}.");
            }
        }

        /// <summary>
        /// PowerToys keeps each module's on/off state in its settings.json and starts Mouse Without Borders whenever
        /// PowerToys starts. The runner also rewrites that file from memory, so it is stopped first, the module is
        /// turned off, and PowerToys is started again (its other tools come back as they were).
        /// </summary>
        private static void DisablePowerToysMwb()
        {
            string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "PowerToys", "settings.json");
            bool mwbRunning = PowerToysMwbProcesses.Any(n => Process.GetProcessesByName(n).Length > 0);
            JsonNode root = File.Exists(settingsPath) ? JsonNode.Parse(File.ReadAllText(settingsPath)) : null;
            bool enabled = root?["enabled"]?["MouseWithoutBorders"]?.GetValue<bool>() == true;

            if (!enabled && !mwbRunning)
            {
                Logger.Log("Replace MWB: PowerToys' Mouse Without Borders is not in use.");
                return;
            }

            string runnerPath = null;
            foreach (Process p in Process.GetProcessesByName("PowerToys"))
            {
                try
                {
                    runnerPath ??= p.MainModule?.FileName;
                    p.Kill();
                    p.WaitForExit(5000);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }

            foreach (string name in PowerToysMwbProcesses)
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        p.Kill();
                        p.WaitForExit(5000);
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                    }
                }
            }

            if (root?["enabled"] is JsonObject modules)
            {
                modules["MouseWithoutBorders"] = false;
                File.WriteAllText(settingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }

            Logger.Log("Replace MWB: turned off PowerToys' Mouse Without Borders.");

            if (runnerPath != null)
            {
                Process.Start(new ProcessStartInfo(runnerPath) { UseShellExecute = true })?.Dispose();
                Logger.Log("Replace MWB: restarted PowerToys.");
            }
        }

        /// <summary>
        /// The standalone Mouse Without Borders (Microsoft Garage) is a per-machine install with a service, so removing
        /// it needs admin rights: Windows asks once. It waits for this installer to finish first, since Windows
        /// Installer runs one install at a time.
        /// </summary>
        private static void RemoveGarageMwb(bool allowUninstallPrompt)
        {
            string productCode = FindGarageMwbProductCode();
            if (productCode == null)
            {
                Logger.Log("Replace MWB: standalone Mouse Without Borders is not installed.");
                return;
            }

            foreach (Process p in Process.GetProcessesByName("MouseWithoutBorders"))
            {
                try
                {
                    p.Kill();
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }

            if (!allowUninstallPrompt)
            {
                Logger.Log("Replace MWB: standalone Mouse Without Borders found; silent install, so it was stopped but not removed.");
                return;
            }

            WaitForInstallerIdle(TimeSpan.FromMinutes(3));

            try
            {
                using Process uninstall = Process.Start(new ProcessStartInfo("msiexec.exe", $"/x {productCode} /passive /norestart")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                });
                uninstall?.WaitForExit();
                Logger.Log($"Replace MWB: removed standalone Mouse Without Borders (exit {uninstall?.ExitCode}).");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Logger.Log("Replace MWB: removing standalone Mouse Without Borders was declined.");
            }
        }

        private static string FindGarageMwbProductCode()
        {
            const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using RegistryKey uninstall = baseKey.OpenSubKey(UninstallKey);
                if (uninstall == null)
                {
                    continue;
                }

                foreach (string sub in uninstall.GetSubKeyNames())
                {
                    using RegistryKey app = uninstall.OpenSubKey(sub);
                    string name = app?.GetValue("DisplayName") as string;
                    if (name == null || !name.StartsWith("Mouse without Borders", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Match code = Regex.Match(sub + " " + (app.GetValue("UninstallString") as string), @"\{[0-9A-Fa-f-]{36}\}");
                    if (code.Success)
                    {
                        return code.Value;
                    }
                }
            }

            return null;
        }

        private static void WaitForInstallerIdle(TimeSpan limit)
        {
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < limit)
            {
                if (!Mutex.TryOpenExisting(@"Global\_MSIExecute", out Mutex busy))
                {
                    return;
                }

                busy.Dispose();
                System.Threading.Thread.Sleep(1000);
            }
        }
    }
}
