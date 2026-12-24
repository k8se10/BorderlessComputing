// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.ObjectModel;
using System.Windows.Threading;
using BorderlessComputing.UI.Engine;

namespace BorderlessComputing.UI.ViewModels;

/// <summary>One shortcut on the Settings page. Click it, then press the new keys.</summary>
public sealed class ShortcutItem(ShortcutId id, string action) : ObservableObject
{
    private string keys = string.Empty;
    private bool isRecording;

    public ShortcutId Id { get; } = id;

    public string Action { get; } = action;

    public string Keys
    {
        get => keys;
        set
        {
            if (Set(ref keys, value))
            {
                OnPropertyChanged(nameof(Display));
            }
        }
    }

    public bool IsRecording
    {
        get => isRecording;
        set
        {
            if (Set(ref isRecording, value))
            {
                OnPropertyChanged(nameof(Display));
            }
        }
    }

    public string Display => isRecording ? "Press the keys..." : keys.Length == 0 ? "Not set" : keys;
}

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

    public ObservableCollection<ShortcutItem> Shortcuts { get; } = [];

    private string? shortcutError;

    /// <summary>Why the keys just pressed can't be used, or null.</summary>
    public string? ShortcutError
    {
        get => shortcutError;
        private set => Set(ref shortcutError, value);
    }

    /// <summary>Waits for the user to press the new keys for this shortcut.</summary>
    public void StartRecording(ShortcutItem item)
    {
        StopRecording();
        ShortcutError = null;
        item.IsRecording = true;
    }

    public void StopRecording()
    {
        foreach (var item in Shortcuts)
        {
            item.IsRecording = false;
        }
    }

    /// <summary>The user pressed keys for this shortcut (null turns it off).</summary>
    public void Record(ShortcutItem item, KeyCombo? keys)
    {
        ShortcutError = engine.SetShortcut(item.Id, keys);
        engine.PlaySound(ShortcutError == null ? UiSound.Success : UiSound.Error);
        if (ShortcutError == null)
        {
            StopRecording();
            Update(engine.GetSnapshot());
        }
    }

    public bool SwitchFunctionKeys
    {
        get => options.SwitchKeys == SwitchKeys.FunctionKeys;
        set => SetSwitchKeys(value, SwitchKeys.FunctionKeys);
    }

    public bool SwitchDigits
    {
        get => options.SwitchKeys == SwitchKeys.Digits;
        set => SetSwitchKeys(value, SwitchKeys.Digits);
    }

    public bool SwitchKeysOff
    {
        get => options.SwitchKeys == SwitchKeys.Off;
        set => SetSwitchKeys(value, SwitchKeys.Off);
    }

    private void SetSwitchKeys(bool selected, SwitchKeys keys)
    {
        if (selected)
        {
            Apply(options with { SwitchKeys = keys });
        }
    }

    public bool FullscreenKeepsMouse
    {
        get => options.FullscreenKeepsMouse;
        set => Apply(options with { FullscreenKeepsMouse = value });
    }

    public string FullscreenExceptions
    {
        get => options.FullscreenExceptions;
        set => ApplySoon(options with { FullscreenExceptions = value });
    }

    public bool StatusMessages
    {
        get => options.StatusMessages;
        set => Apply(options with { StatusMessages = value });
    }

    public string PcAddresses
    {
        get => options.PcAddresses;
        set => ApplySoon(options with { PcAddresses = value });
    }

    /// <summary>The first address line that isn't a name and an address, or null.</summary>
    public string? PcAddressesProblem => Lines(options.PcAddresses).FirstOrDefault(l => !IsAddressLine(l)) is { } line
        ? $"\"{line}\" isn't a PC name and its address, like OFFICE-PC 192.168.1.20."
        : null;

    public bool HasPcAddressesProblem => PcAddressesProblem != null;

    private static bool IsAddressLine(string line)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); // the engine splits at spaces only
        return parts.Length >= 2 && System.Net.IPAddress.TryParse(parts[1], out _);
    }

    private static string[] Lines(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>What's in a text box stays as typed (blank lines, spaces) while it means the same as what was saved.</summary>
    private static string KeepTyped(string typed, string saved) => Lines(typed).SequenceEqual(Lines(saved)) ? typed : saved;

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
            ApplySoon(options with { GlassTint = value });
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
        if (saveSoon.IsEnabled)
        {
            return;
        }

        var next = snapshot.Options with
        {
            FullscreenExceptions = KeepTyped(options.FullscreenExceptions, snapshot.Options.FullscreenExceptions),
            PcAddresses = KeepTyped(options.PcAddresses, snapshot.Options.PcAddresses),
        };

        // The engine builds a new list every time; the same shortcuts are no change.
        if (Shortcuts.Count > 0 && next.Shortcuts.SequenceEqual(options.Shortcuts))
        {
            next = next with { Shortcuts = options.Shortcuts };
        }

        if (next == options)
        {
            return;
        }

        updating = true;
        try
        {
            options = next;
            OnPropertyChanged(string.Empty);
            foreach (var s in options.Shortcuts)
            {
                var item = Shortcuts.FirstOrDefault(i => i.Id == s.Id);
                if (item == null)
                {
                    Shortcuts.Add(item = new ShortcutItem(s.Id, s.Action));
                }

                item.Keys = s.Keys;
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

    /// <summary>Shows a change at once and saves it when the changes pause (a dragged slider, typing).</summary>
    private void ApplySoon(EngineOptions changed)
    {
        if (updating || changed == options)
        {
            return;
        }

        options = changed;
        OnPropertyChanged(string.Empty);
        saveSoon.Stop();
        saveSoon.Start();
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
