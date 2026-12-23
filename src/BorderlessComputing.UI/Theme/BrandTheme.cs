// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Windows;
using System.Windows.Media;
using BorderlessComputing.UI.Engine;
using Microsoft.Win32;

namespace BorderlessComputing.UI.Theme;

/// <summary>
/// Loads the brand theme once, application-wide, so every page and template can resolve it, and switches its colours:
/// dark or light, and how much of the window's own colour stays over the glass (the tint; 100 is solid).
/// The host app is WinForms, so create a quiet WPF Application if there isn't one yet.
/// </summary>
public static class BrandTheme
{
    public const int Solid = 100;
    public const int DefaultTint = 55;

    private static readonly Uri Source = Part("Brand");
    private static ResourceDictionary? palette;
    private static ResourceDictionary? window;
    private static AppTheme choice = AppTheme.Dark;
    private static int chosenTint = Solid;

    /// <summary>The colours changed. Raised on the UI thread.</summary>
    public static event Action? Changed;

    public static bool IsDark { get; private set; } = true;

    /// <summary>The tint in use: <see cref="Solid"/> whenever glass is off, including in Windows.</summary>
    public static int Tint { get; private set; } = Solid;

    public static bool IsGlass => Tint < Solid;

    public static void EnsureLoaded()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (!app.Resources.MergedDictionaries.Any(d => d.Source == Source))
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Source });
            palette = null;
            window = null;
            Refresh();
        }
    }

    public static void Apply(AppTheme theme, int tint)
    {
        choice = theme;
        chosenTint = Math.Clamp(tint, 0, Solid);
        Refresh();
    }

    /// <summary>Works out the colours again. Also call when Windows' own settings change.</summary>
    public static void Refresh()
    {
        bool contrast = SystemParameters.HighContrast;
        bool dark = choice switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => WindowsUsesDarkApps(),
        };
        int tint = !contrast && Personalize("EnableTransparency", 1) != 0 ? chosenTint : Solid;
        if (Application.Current is not { } app || (palette != null && window != null && dark == IsDark && tint == Tint))
        {
            return;
        }

        var parts = app.Resources.MergedDictionaries;
        if (palette == null || dark != IsDark)
        {
            // Add before removing, so no lookup ever finds nothing.
            var next = new ResourceDictionary { Source = Part(dark ? "Dark" : "Light") };
            parts.Add(next);
            if (palette != null)
            {
                parts.Remove(palette);
            }

            palette = next;
        }

        IsDark = dark;
        Tint = tint;
        ResourceDictionary tinted = WindowTint(dark, tint);
        parts.Add(tinted);
        if (window != null)
        {
            parts.Remove(window);
        }

        window = tinted;
        Changed?.Invoke();
    }

    public static bool WindowsUsesDarkApps() => Personalize("AppsUseLightTheme", 1) == 0;

    /// <summary>The colour laid over the glass. The page, with its long text, keeps a third more of it than the side rail.</summary>
    private static ResourceDictionary WindowTint(bool dark, int tint)
    {
        int page = tint + ((Solid - tint) * 35 / 100);
        var glow = new RadialGradientBrush
        {
            Center = new Point(0.15, 0),
            GradientOrigin = new Point(0.15, 0),
            RadiusX = 0.9,
            RadiusY = 0.8,
            GradientStops =
            {
                new GradientStop(WithAlpha(dark ? Color.FromRgb(0x2A, 0x16, 0x60) : Color.FromRgb(0xE4, 0xDA, 0xFF), page), 0),
                new GradientStop(WithAlpha(dark ? Color.FromRgb(0x0D, 0x0A, 0x24) : Color.FromRgb(0xF8, 0xF6, 0xFF), page), 1),
            },
        };
        var rail = new SolidColorBrush(WithAlpha(dark ? Color.FromRgb(0x09, 0x07, 0x1C) : Color.FromRgb(0xEE, 0xE9, 0xFC), tint));
        glow.Freeze();
        rail.Freeze();
        return new ResourceDictionary { ["PageTintBrush"] = glow, ["WindowTintBrush"] = rail };
    }

    private static Color WithAlpha(Color c, int percent) => Color.FromArgb((byte)(percent * 255 / Solid), c.R, c.G, c.B);

    private static Uri Part(string name) => new($"/BorderlessComputing.UI;component/Theme/{name}.xaml", UriKind.Relative);

    private static int Personalize(string name, int fallback)
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, fallback) is int value ? value : fallback;
        }
        catch (Exception e) when (e is System.Security.SecurityException or System.IO.IOException)
        {
            return fallback;
        }
    }
}
