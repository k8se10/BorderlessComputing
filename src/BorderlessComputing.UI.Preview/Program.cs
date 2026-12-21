// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BorderlessComputing.UI.Engine;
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
            return Render(args[1]);
        }

        var window = new MainWindow(new MainViewModel(new FakeEngine()));
        return app.Run(window);
    }

    /// <summary>Renders each page offscreen to PNG so the design can be reviewed without clicking through it.</summary>
    private static int Render(string folder)
    {
        Directory.CreateDirectory(folder);
        var vm = new MainViewModel(new FakeEngine(), live: false);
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
            var root = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(folder, $"{i + 1}-{names[i]}.png"));
            encoder.Save(stream);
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

        window.Close();
        return 0;
    }

    private static void SaveShot(Window window, string path)
    {
        var root = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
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
