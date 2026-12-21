// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Windows;

namespace BorderlessComputing.UI.Theme;

/// <summary>
/// Loads the brand theme once, application-wide, so every page and template can resolve it.
/// The host app is WinForms, so create a quiet WPF Application if there isn't one yet.
/// </summary>
public static class BrandTheme
{
    private static readonly Uri Source = new("/BorderlessComputing.UI;component/Theme/Brand.xaml", UriKind.Relative);

    public static void EnsureLoaded()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (!app.Resources.MergedDictionaries.Any(d => d.Source == Source))
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Source });
        }
    }
}
