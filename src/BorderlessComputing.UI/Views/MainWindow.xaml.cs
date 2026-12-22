// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BorderlessComputing.UI.Engine;
using BorderlessComputing.UI.Theme;
using BorderlessComputing.UI.ViewModels;

namespace BorderlessComputing.UI.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel;
    private readonly bool animate;

    public MainWindow(MainViewModel viewModel, bool animate = true)
    {
        this.viewModel = viewModel;
        this.animate = animate;
        BrandTheme.EnsureLoaded();
        InitializeComponent();
        DataContext = viewModel;
        viewModel.PropertyChanged += OnViewModelChanged;
        Loaded += (_, _) =>
        {
            MoveNavIndicator(animated: false);
            UpdateStatusColour();
            if (animate)
            {
                StartStatusPulse();
                AnimatePageIn();
            }
        };
        StateChanged += (_, _) =>
        {
            // A maximised custom-chrome window overhangs the screen by its resize border.
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? char.ConvertFromUtf32(0xE923) : char.ConvertFromUtf32(0xE922);
        };
        Closed += (_, _) => viewModel.Stop();

        // v0.5.4: a sound for every click. ButtonBase.Click only fires for the user's own clicks and key presses,
        // so a switch that moves because another PC synced a setting stays quiet.
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnAnyClick), handledEventsToo: true);
    }

    private void OnAnyClick(object sender, RoutedEventArgs e)
    {
        viewModel.PlaySound(e.OriginalSource switch
        {
            CheckBox box => box.IsChecked == true ? UiSound.ToggleOn : UiSound.ToggleOff,
            _ => UiSound.Click,
        });
    }

    /// <summary>Selects a page by index (0 Devices, 1 Connection, 2 Settings, 3 About).</summary>
    public void ShowPage(int index)
    {
        if (NavList.Children[index] is RadioButton radio)
        {
            radio.IsChecked = true;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;

        // Windows 11: rounded corners, dark frame, and a border in the brand stroke colour.
        int round = 2;
        int dark = 1;
        int border = 0x0062242C; // COLORREF (0x00BBGGRR) of #2C2462
        _ = DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && int.TryParse(tag, out int index))
        {
            viewModel.SelectedIndex = index;
            MoveNavIndicator(animated: animate && IsLoaded);
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPage) && animate)
        {
            AnimatePageIn();
        }
        else if (e.PropertyName == nameof(MainViewModel.AllConnected))
        {
            UpdateStatusColour(animated: animate);
        }
        else if (e.PropertyName == nameof(MainViewModel.StatusText) && animate && IsLoaded)
        {
            // The new status rises in.
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            StatusTextBlock.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            StatusTextShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        }
    }

    private void UpdateStatusColour(bool animated = false)
    {
        var brush = (SolidColorBrush)FindResource(viewModel.AllConnected ? "SuccessBrush" : "WarningBrush");
        if (!animated || StatusDot.Fill is not SolidColorBrush)
        {
            StatusDot.Fill = brush;
            StatusHalo.Fill = brush;
            return;
        }

        // Fade to the new colour (fresh brushes: the theme's are frozen).
        foreach (var ellipse in new[] { StatusDot, StatusHalo })
        {
            var from = ((SolidColorBrush)ellipse.Fill).Color;
            var fill = new SolidColorBrush(from);
            ellipse.Fill = fill;
            fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(brush.Color, TimeSpan.FromMilliseconds(450)));
        }
    }

    private void MoveNavIndicator(bool animated)
    {
        if (NavList.Children[viewModel.SelectedIndex] is not FrameworkElement item || !item.IsLoaded)
        {
            return;
        }

        double y = item.TranslatePoint(new Point(0, 0), NavList).Y;
        if (!animated)
        {
            NavIndicatorShift.Y = y;
            return;
        }

        NavIndicatorShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private void AnimatePageIn()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        PageShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
    }

    private void StartStatusPulse()
    {
        var duration = TimeSpan.FromMilliseconds(1800);
        var grow = new DoubleAnimation(1, 2.6, duration) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        StatusHaloScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        StatusHaloScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        StatusHalo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.55, 0, duration) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
