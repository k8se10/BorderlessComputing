// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BorderlessComputing.UI.Engine;
using BorderlessComputing.UI.Theme;
using BorderlessComputing.UI.ViewModels;
using BorderlessComputing.UI.Views;

namespace BorderlessComputing.UI.Preview;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        if (args.Length >= 2 && args[0] == "--render")
        {
            return Render(args[1], args.Contains("--light"), args.SkipWhile(a => a != "--tint").Skip(1).Select(int.Parse).FirstOrDefault(BrandTheme.DefaultTint));
        }

        var window = new MainWindow(new MainViewModel(new FakeEngine()));
        return app.Run(window);
    }

    /// <summary>Renders each page offscreen to PNG so the design can be reviewed without clicking through it.</summary>
    /// <remarks>
    /// Windows' acrylic isn't part of what WPF draws, so a blurred picture stands in for the desktop behind the window.
    /// "--light" and "--tint 0-100" choose the look.
    /// </remarks>
    private static int Render(string folder, bool light, int tint)
    {
        Directory.CreateDirectory(folder);
        var engine = new FakeEngine();
        engine.SetOptions(engine.GetSnapshot().Options with { Theme = light ? AppTheme.Light : AppTheme.Dark, GlassTint = tint });
        var vm = new MainViewModel(engine, live: false);
        var window = new MainWindow(vm, animate: false)
        {
            Width = 1160,
            Height = 760,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        window.Show();
        string[] names = ["devices", "connection", "settings", "about"];
        for (int i = 0; i < names.Length; i++)
        {
            window.ShowPage(i);
            Pump(TimeSpan.FromMilliseconds(900));
            SaveShot(window, Path.Combine(folder, $"{i + 1}-{names[i]}.png"));
            Console.WriteLine($"Rendered {names[i]}");
        }

        // The remove confirmation, as it looks when you click a card's x.
        window.ShowPage(0);
        Pump(TimeSpan.FromMilliseconds(400));
        vm.Devices.RequestRemove(vm.Devices.Slots[2]);
        Pump(TimeSpan.FromMilliseconds(600));
        SaveShot(window, Path.Combine(folder, "5-remove-confirm.png"));
        Console.WriteLine("Rendered remove-confirm");

        vm.Devices.CancelRemoveCommand.Execute(null);
        Pump(TimeSpan.FromMilliseconds(300));
        vm.Devices.OpenAdd(vm.Devices.Slots[3]);
        Pump(TimeSpan.FromMilliseconds(700));
        SaveShot(window, Path.Combine(folder, "6-add-pc.png"));
        Console.WriteLine("Rendered add-pc");

        // The rest of the Settings page.
        vm.Devices.CloseAddCommand.Execute(null);
        window.ShowPage(2);
        Pump(TimeSpan.FromMilliseconds(400));
        if (FindScroller(window) is { } scroller)
        {
            for (int part = 1; scroller.VerticalOffset < scroller.ScrollableHeight - 1; part++)
            {
                scroller.ScrollToVerticalOffset(scroller.VerticalOffset + (scroller.ViewportHeight * 0.9));
                Pump(TimeSpan.FromMilliseconds(400));
                SaveShot(window, Path.Combine(folder, $"7-settings-{part}.png"));
                Console.WriteLine($"Rendered settings part {part}");
            }
        }

        window.Close();
        return 0;
    }

    private static ScrollViewer? FindScroller(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScroller(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>A desktop as acrylic would show it: a few big soft colours.</summary>
    private static DrawingVisual Desktop(double width, double height)
    {
        var visual = new DrawingVisual();
        using DrawingContext dc = visual.RenderOpen();
        var area = new Rect(0, 0, width, height);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1B, 0x4F, 0x8A), Color.FromRgb(0x5A, 0x2A, 0x86), 35), null, area);
        foreach ((double x, double y, double size, Color c) in new[]
        {
            (0.12, 0.75, 0.45, Color.FromRgb(0x18, 0xB4, 0xC8)), (0.72, 0.18, 0.5, Color.FromRgb(0xE0, 0x5A, 0x9C)),
            (0.95, 0.85, 0.45, Color.FromRgb(0xF2, 0x9A, 0x3C)), (0.42, 0.45, 0.35, Color.FromRgb(0x5A, 0x7C, 0xE8)),
        })
        {
            var soft = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
            dc.DrawEllipse(soft, null, new Point(x * width, y * height), size * width, size * width);
        }

        return visual;
    }

    private static void SaveShot(Window window, string path)
    {
        var root = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(Desktop(root.ActualWidth, root.ActualHeight));
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void Pump(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
