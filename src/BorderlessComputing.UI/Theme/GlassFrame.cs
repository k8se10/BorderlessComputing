// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace BorderlessComputing.UI.Theme;

/// <summary>
/// Real transparency for a window that draws its own title bar: Windows blurs what's behind it (acrylic) and the theme's
/// tinted surfaces lie on top. Needs Windows 11 22H2; on anything else, and with glass off, the window is solid.
/// </summary>
internal sealed class GlassFrame
{
    private const int WmSettingChange = 0x001A;
    private const int WmNcActivate = 0x0086;
    private const int WmSysCommand = 0x0112;
    private const int ScKeyMenu = 0xF100;
    private const int GwlStyle = -16;
    private const long WsSysMenu = 0x00080000;
    private const int DwmDarkFrame = 20;
    private const int DwmCorners = 33;
    private const int DwmBorderColor = 34;
    private const int DwmBackdrop = 38;
    private const int NoBackdrop = 1;
    private const int Acrylic = 3;

    private readonly Window window;
    private readonly nint handle;

    private GlassFrame(Window window)
    {
        this.window = window;
        handle = new WindowInteropHelper(window).Handle;
    }

    /// <summary>Call from OnSourceInitialized.</summary>
    public static void Attach(Window window)
    {
        var frame = new GlassFrame(window);
        HwndSource.FromHwnd(frame.handle)?.AddHook(frame.OnMessage);

        // With glass, Windows would draw its own title bar buttons behind ours. Without this style it doesn't, but the
        // window menu (Alt+Space, right-click) must be made first or it can't be shown any more.
        _ = GetSystemMenu(frame.handle, false);
        _ = SetWindowLongPtr(frame.handle, GwlStyle, GetWindowLongPtr(frame.handle, GwlStyle) & ~(nint)WsSysMenu);

        window.Activated += (_, _) => frame.StayLit();
        window.Deactivated += (_, _) => frame.StayLit();
        BrandTheme.Changed += frame.Update;
        window.Closed += (_, _) => BrandTheme.Changed -= frame.Update;
        frame.Update();
    }

    private void Update()
    {
        bool glass = BrandTheme.IsGlass;
        int backdrop = glass ? Acrylic : NoBackdrop;
        glass = DwmSetWindowAttribute(handle, DwmBackdrop, ref backdrop, sizeof(int)) >= 0 && glass;

        int round = 2, dark = BrandTheme.IsDark ? 1 : 0;
        int border = BrandTheme.IsDark ? 0x0062242C : 0x00E8D2D0; // 0x00BBGGRR
        _ = DwmSetWindowAttribute(handle, DwmCorners, ref round, sizeof(int));
        _ = DwmSetWindowAttribute(handle, DwmDarkFrame, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, DwmBorderColor, ref border, sizeof(int));

        if (WindowChrome.GetWindowChrome(window) is { } chrome)
        {
            var updated = (WindowChrome)chrome.CloneCurrentValue();
            updated.GlassFrameThickness = glass ? new Thickness(-1) : new Thickness(0);
            WindowChrome.SetWindowChrome(window, updated);
        }

        // Behind everything: nothing where Windows draws the glass, otherwise the theme's own colour.
        Color under = BrandTheme.IsDark ? Color.FromRgb(0x0D, 0x0A, 0x24) : Color.FromRgb(0xF8, 0xF6, 0xFF);
        window.Background = glass ? Brushes.Transparent : new SolidColorBrush(under);
        if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target)
        {
            target.BackgroundColor = glass ? Colors.Transparent : under;
        }

        StayLit();
    }

    /// <summary>Windows turns acrylic into a flat colour in windows it thinks are inactive, so say this one is active.</summary>
    private void StayLit()
    {
        if (BrandTheme.IsGlass)
        {
            window.Dispatcher.BeginInvoke(() => _ = SendMessage(handle, WmNcActivate, 1, -1));
        }
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WmSettingChange)
        {
            // Light or dark mode, transparency effects or a contrast theme may have changed.
            window.Dispatcher.BeginInvoke(BrandTheme.Refresh);
        }
        else if (message == WmSysCommand && (wParam & 0xFFF0) == ScKeyMenu && lParam == ' ')
        {
            Point corner = window.PointToScreen(new Point(0, 0));
            if (PresentationSource.FromVisual(window)?.CompositionTarget is { } target)
            {
                corner = target.TransformFromDevice.Transform(corner);
            }

            SystemCommands.ShowSystemMenu(window, corner);
            handled = true;
        }

        return 0;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern nint GetSystemMenu(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool revert);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
}
