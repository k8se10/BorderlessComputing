// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

using BorderlessComputing.UI.ViewModels;
using BorderlessComputing.UI.Views;
using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    /// <summary>Borderless Computing: opens the new WPF window from MWB's WinForms UI thread.</summary>
    internal static class UiHost
    {
        private static MainWindow window;
        private static bool restarting;

        internal const int DevicesPage = 0;
        internal const int ConnectionPage = 1;
        internal const int AboutPage = 3;

        internal static void Show(int page = DevicesPage)
        {
            Common.DoSomethingInUIThread(() =>
            {
                try
                {
                    // WPF types live only in ShowWindow, so a failure to load WPF happens inside this try. (When they
                    // were in this lambda, .NET failed while compiling it, before the try ran: an unhandled error.)
                    ShowWindow(page);
                }
                catch (Exception e) when (e is FileNotFoundException or FileLoadException)
                {
                    // Seen right after an upgrade: the app was started while Windows Installer was still replacing
                    // files, WPF failed to load once, and .NET remembers that failure for the life of the process.
                    Logger.Log($"Couldn't load the window ({e.GetType().Name}: {e.Message}). Restarting the app.");
                    RestartWithWindow();
                }
                catch (Exception e)
                {
                    Logger.Log(e);
                }
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ShowWindow(int page)
        {
            if (window == null)
            {
                window = new MainWindow(new MainViewModel(new UiEngineAdapter()));
                System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(window);
                window.Closed += (_, _) => window = null;
                window.Show();
            }
            else if (window.WindowState == System.Windows.WindowState.Minimized)
            {
                window.WindowState = System.Windows.WindowState.Normal;
            }

            window.ShowPage(page);
            window.Activate();
        }

        /// <summary>Starts a fresh copy (after this one has exited, so it isn't refused as a second instance) and quits.</summary>
        internal const string RestartedArg = "--restarted";

        /// <summary>
        /// v0.5.4: part of the app failed to load (seen after upgrades, see Program.WaitForWindowsInstaller). Restart once;
        /// a copy that was itself restarted for this doesn't try again, so a really missing file can't loop.
        /// </summary>
        internal static void RestartAfterLoadFailure(Exception e)
        {
            if (restarting || Environment.GetCommandLineArgs().Contains(RestartedArg))
            {
                return;
            }

            Logger.Log($"Part of the app failed to load ({e.GetType().Name}). Restarting the app once.");
            RestartWithWindow();
        }

        internal static bool IsLoadFailure(Exception e)
        {
            for (Exception x = e; x != null; x = x.InnerException)
            {
                if (x is FileNotFoundException or FileLoadException)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RestartWithWindow()
        {
            if (restarting || Environment.GetCommandLineArgs().Contains(RestartedArg))
            {
                return;
            }

            restarting = true;
            try
            {
                string exe = Environment.ProcessPath;
                var psi = new ProcessStartInfo("cmd.exe")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                psi.ArgumentList.Add("/c");
                psi.ArgumentList.Add($"ping -n 3 127.0.0.1 >nul & start \"\" \"{exe}\" {Program.ShowArg} {RestartedArg}");
                Process.Start(psi)?.Dispose();
                Common.MainForm?.Quit(false, false);
            }
            catch (Exception e)
            {
                Logger.Log(e);
            }
        }
    }
}
