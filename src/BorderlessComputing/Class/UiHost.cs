// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;

using BorderlessComputing.UI.ViewModels;
using BorderlessComputing.UI.Views;
using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    /// <summary>Borderless Computing: opens the new WPF window from MWB's WinForms UI thread.</summary>
    internal static class UiHost
    {
        private static MainWindow window;

        internal const int DevicesPage = 0;
        internal const int ConnectionPage = 1;
        internal const int AboutPage = 3;

        internal static void Show(int page = DevicesPage)
        {
            Common.DoSomethingInUIThread(() =>
            {
                try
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
                catch (Exception e)
                {
                    Logger.Log(e);
                }
            });
        }
    }
}
