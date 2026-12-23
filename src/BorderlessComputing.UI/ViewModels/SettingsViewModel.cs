// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.ObjectModel;
using System.Windows.Threading;
using BorderlessComputing.UI.Engine;

namespace BorderlessComputing.UI.ViewModels;

/// <summary>Every option is a plain property. Changing one writes the whole option set back to the engine.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly IEngine engine;
    private EngineOptions options = new();
    private bool updating;

    // A dragged slider changes many times a second: show each step at once, save when it rests.
    private readonly DispatcherTimer saveSoon;

    public SettingsViewModel(IEngine engine)
    {
        this.engine = engine;
        saveSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        saveSoon.Tick += (_, _) => Flush();
    }

    public ObservableCollection<Shortcut> Shortcuts { get; } = [];

    public bool EdgeAlways
    {
        get => options.EdgeSwitching == EdgeSwitching.Always;
        set => SetEdge(value, EdgeSwitching.Always);
    }

    public bool EdgeCtrl
    {
        get => options.EdgeSwitching == EdgeSwitching.WithCtrl;
        set => SetEdge(value, EdgeSwitching.WithCtrl);
    }

    public bool EdgeShift
    {
        get => options.EdgeSwitching == EdgeSwitching.WithShift;
        set => SetEdge(value, EdgeSwitching.WithShift);
    }

    public bool EdgeOff
    {
        get => options.EdgeSwitching == EdgeSwitching.Off;
        set => SetEdge(value, EdgeSwitching.Off);
    }

    public bool WrapMouse
    {
        get => options.WrapMouse;
        set => Apply(options with { WrapMouse = value });
    }

    public bool HideMouseAtEdge
    {
        get => options.HideMouseAtEdge;
        set => Apply(options with { HideMouseAtEdge = value });
    }

    public bool BlockCorners
    {
        get => options.BlockCorners;
        set => Apply(options with { BlockCorners = value });
    }

    public bool RespectMouseCapture
    {
        get => options.RespectMouseCapture;
        set => Apply(options with { RespectMouseCapture = value });
    }

    public bool GamingMode
    {
        get => options.GamingMode;
        set => Apply(options with { GamingMode = value });
    }

    public bool PlaySounds
    {
        get => options.PlaySounds;
        set => Apply(options with { PlaySounds = value });
    }

    public bool SwitchGlow
    {
        get => options.SwitchGlow;
        set => Apply(options with { SwitchGlow = value });
    }

    public AppTheme Theme => options.Theme;

    public bool ThemeWindows
    {
        get => options.Theme == AppTheme.Windows;
        set => SetTheme(value, AppTheme.Windows);
    }

    public bool ThemeDark
    {
        get => options.Theme == AppTheme.Dark;
        set => SetTheme(value, AppTheme.Dark);
    }

    public bool ThemeLight
    {
        get => options.Theme == AppTheme.Light;
        set => SetTheme(value, AppTheme.Light);
    }

    public int GlassTint
    {
        get => options.GlassTint;
        set
        {
            if (updating || value == options.GlassTint)
            {
                return;
            }

            options = options with { GlassTint = value };
            OnPropertyChanged(string.Empty);
            saveSoon.Stop();
            saveSoon.Start();
        }
    }

    public string GlassTintText => options.GlassTint >= 100 ? "Solid" : $"{options.GlassTint}%";

    public bool SecureDesktopControl
    {
        get => options.SecureDesktopControl;
        set => Apply(options with { SecureDesktopControl = value });
    }

    public string? SecureDesktopProblem => options.SecureDesktopProblem;

    public bool HasSecureDesktopProblem => !string.IsNullOrEmpty(options.SecureDesktopProblem);

    public bool ShareControllers
    {
        get => options.ShareControllers;
        set => Apply(options with { ShareControllers = value });
    }

    public string? ControllersProblem => options.ControllersProblem;

    public bool HasControllersProblem => !string.IsNullOrEmpty(options.ControllersProblem);

    public bool MoveRelatively
    {
        get => options.MoveRelatively;
        set => Apply(options with { MoveRelatively = value });
    }

    public bool ShareClipboard
    {
        get => options.ShareClipboard;
        set => Apply(options with { ShareClipboard = value, TransferFiles = value && options.TransferFiles });
    }

    public bool TransferFiles
    {
        get => options.TransferFiles;
        set => Apply(options with { TransferFiles = value });
    }

    public bool DrawMouseCursor
    {
        get => options.DrawMouseCursor;
        set => Apply(options with { DrawMouseCursor = value });
    }

    public bool BlockScreenSaver
    {
        get => options.BlockScreenSaver;
        set => Apply(options with { BlockScreenSaver = value });
    }

    public bool SameSubnetOnly
    {
        get => options.SameSubnetOnly;
        set => Apply(options with { SameSubnetOnly = value });
    }

    public bool ValidateRemoteIp
    {
        get => options.ValidateRemoteIp;
        set => Apply(options with { ValidateRemoteIp = value });
    }

    public void Update(EngineSnapshot snapshot)
    {
        if (saveSoon.IsEnabled || snapshot.Options == options)
        {
            return;
        }

        updating = true;
        try
        {
            options = snapshot.Options;
            OnPropertyChanged(string.Empty);
            if (!Shortcuts.SequenceEqual(options.Shortcuts))
            {
                Shortcuts.Clear();
                foreach (var s in options.Shortcuts)
                {
                    Shortcuts.Add(s);
                }
            }
        }
        finally
        {
            updating = false;
        }
    }

    /// <summary>Saves a change that's still waiting.</summary>
    public void Flush()
    {
        if (saveSoon.IsEnabled)
        {
            saveSoon.Stop();
            engine.SetOptions(options);
        }
    }

    private void SetTheme(bool selected, AppTheme theme)
    {
        if (selected)
        {
            Apply(options with { Theme = theme });
        }
    }

    private void SetEdge(bool selected, EdgeSwitching mode)
    {
        if (selected)
        {
            Apply(options with { EdgeSwitching = mode });
        }
    }

    private void Apply(EngineOptions changed)
    {
        if (updating || changed == options)
        {
            return;
        }

        saveSoon.Stop(); // This save includes any change that was waiting.
        options = changed;
        OnPropertyChanged(string.Empty);
        engine.SetOptions(changed);
    }
}
