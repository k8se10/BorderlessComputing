// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Windows.Input;
using System.Windows.Threading;
using BorderlessComputing.UI.Engine;

namespace BorderlessComputing.UI.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    private string version = string.Empty;

    public AboutViewModel(IEngine engine) => OpenLogsCommand = new RelayCommand(engine.OpenLogsFolder);

    public string Version
    {
        get => version;
        set => Set(ref version, value);
    }

    public ICommand OpenLogsCommand { get; }
}

/// <summary>The window's view model: navigation, the status chip, and a light poll of the engine.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly IEngine engine;
    private readonly DispatcherTimer timer;
    private object currentPage;
    private int selectedIndex;
    private string statusText = string.Empty;
    private string thisMachine = string.Empty;
    private bool allConnected;
    private string statusDetail = "Peer-to-peer";

    public MainViewModel(IEngine engine, bool live = true)
    {
        this.engine = engine;
        Devices = new DevicesViewModel(engine);
        Connection = new ConnectionViewModel(engine);
        Settings = new SettingsViewModel(engine);
        About = new AboutViewModel(engine);
        currentPage = Devices;
        Refresh();

        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => Refresh();
        if (live)
        {
            timer.Start();
        }
    }

    public DevicesViewModel Devices { get; }

    public ConnectionViewModel Connection { get; }

    public SettingsViewModel Settings { get; }

    public AboutViewModel About { get; }

    public object CurrentPage
    {
        get => currentPage;
        private set => Set(ref currentPage, value);
    }

    /// <summary>0 Devices, 1 Connection, 2 Settings, 3 About.</summary>
    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            if (Set(ref selectedIndex, value))
            {
                CurrentPage = value switch
                {
                    1 => Connection,
                    2 => Settings,
                    3 => About,
                    _ => Devices,
                };
            }
        }
    }

    /// <summary>This PC's name, for the title bar.</summary>
    public string ThisMachine
    {
        get => thisMachine;
        private set => Set(ref thisMachine, value);
    }

    public string StatusText
    {
        get => statusText;
        private set => Set(ref statusText, value);
    }

    /// <summary>Second line of the status chip, e.g. "Peer-to-peer" or "Peer-to-peer · Gaming mode".</summary>
    public string StatusDetail
    {
        get => statusDetail;
        private set => Set(ref statusDetail, value);
    }

    public bool AllConnected
    {
        get => allConnected;
        private set => Set(ref allConnected, value);
    }

    public void Stop()
    {
        timer.Stop();
        Settings.Flush();
    }

    /// <summary>v0.5.4: the window's click and toggle sounds.</summary>
    public void PlaySound(UiSound sound) => engine.PlaySound(sound);

    /// <summary>"0.5.0-beta" becomes "0.5.0 Beta".</summary>
    internal static string FormatVersion(string version)
    {
        int dash = version.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0 || dash == version.Length - 1)
        {
            return version;
        }

        string label = version[(dash + 1)..];
        return version[..dash] + " " + char.ToUpperInvariant(label[0]) + label[1..];
    }

    public void Refresh()
    {
        EngineSnapshot snapshot;
        try
        {
            snapshot = engine.GetSnapshot();
        }
        catch (Exception)
        {
            StatusText = "Engine not ready";
            return;
        }

        ThisMachine = snapshot.ThisMachine;
        Devices.Update(snapshot);
        Connection.Update(snapshot);
        Settings.Update(snapshot);
        About.Version = FormatVersion(snapshot.Version);

        var others = snapshot.Layout.Where(d => d != null && d.State != DeviceState.ThisPc).ToList();
        int connected = others.Count(d => d!.State == DeviceState.Connected);
        AllConnected = others.Count > 0 && connected == others.Count;
        StatusDetail = snapshot.Options.GamingMode && snapshot.Options.RespectMouseCapture ? "Peer-to-peer · Gaming mode" : "Peer-to-peer";
        StatusText = others.Count == 0 ? "No other PCs yet"
            : connected == 0 ? "Waiting for your PCs"
            : $"{connected} {(connected == 1 ? "PC" : "PCs")} connected";
    }
}
