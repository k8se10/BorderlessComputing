// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using BorderlessComputing.UI.Engine;

namespace BorderlessComputing.UI.ViewModels;

/// <summary>One of the four layout positions. Updated in place so cards animate instead of being rebuilt.</summary>
public sealed class DeviceSlot : ObservableObject
{
    private string? name;
    private DeviceState state;
    private string route = string.Empty;
    private bool isActive;

    public DeviceSlot(int index) => Index = index;

    public int Index { get; }

    public string? Name
    {
        get => name;
        set
        {
            if (Set(ref name, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public bool IsEmpty => string.IsNullOrEmpty(name);

    public DeviceState State
    {
        get => state;
        set
        {
            if (Set(ref state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsThisPc));
            }
        }
    }

    public bool IsThisPc => state == DeviceState.ThisPc;

    public string Route
    {
        get => route;
        set => Set(ref route, value);
    }

    /// <summary>True for the PC the keyboard and mouse are currently controlling.</summary>
    public bool IsActive
    {
        get => isActive;
        set => Set(ref isActive, value);
    }

    public string StatusText => state switch
    {
        DeviceState.ThisPc => "Online",
        DeviceState.Connected => "Connected",
        DeviceState.Connecting => "Connecting",
        _ => "Offline",
    };
}

public sealed class DevicesViewModel : ObservableObject
{
    private const char Bullet = (char)0x2022;
    private readonly IEngine engine;
    private bool oneRow = true;
    private string summary = string.Empty;
    private bool revealKey;
    private string keyText = string.Empty;
    private string? copiedNotice;

    public DevicesViewModel(IEngine engine)
    {
        this.engine = engine;
        for (int i = 0; i < 4; i++)
        {
            Slots.Add(new DeviceSlot(i));
        }

        CopyKeyCommand = new RelayCommand(CopyKey);
        ToggleRevealCommand = new RelayCommand(() => RevealKey = !RevealKey);
        RequestRemoveCommand = new RelayCommand(p => RequestRemove(p as DeviceSlot));
        ConfirmRemoveCommand = new RelayCommand(ConfirmRemove);
        CancelRemoveCommand = new RelayCommand(() => PendingRemoval = null);
    }

    public ICommand RequestRemoveCommand { get; }

    public ICommand ConfirmRemoveCommand { get; }

    public ICommand CancelRemoveCommand { get; }

    private DeviceSlot? pendingRemoval;

    /// <summary>The PC the "Are you sure?" dialog is asking about, or null when it's closed.</summary>
    public DeviceSlot? PendingRemoval
    {
        get => pendingRemoval;
        private set
        {
            if (Set(ref pendingRemoval, value))
            {
                OnPropertyChanged(nameof(IsConfirmingRemoval));
                OnPropertyChanged(nameof(RemovalTitle));
            }
        }
    }

    public bool IsConfirmingRemoval => pendingRemoval != null;

    public string RemovalTitle => pendingRemoval == null ? string.Empty : $"Remove {pendingRemoval.Name}?";

    public void RequestRemove(DeviceSlot? slot)
    {
        if (slot != null && !slot.IsEmpty && !slot.IsThisPc)
        {
            PendingRemoval = slot;
        }
    }

    private void ConfirmRemove()
    {
        var slot = pendingRemoval;
        PendingRemoval = null;
        if (slot == null || slot.IsEmpty || slot.IsThisPc)
        {
            return;
        }

        slot.Name = null;
        slot.IsActive = false;
        SaveLayout();
    }

    public ObservableCollection<DeviceSlot> Slots { get; } = [];

    public bool OneRow
    {
        get => oneRow;
        set
        {
            if (Set(ref oneRow, value))
            {
                OnPropertyChanged(nameof(Columns));
                OnPropertyChanged(nameof(TwoRows));
                SaveLayout();
            }
        }
    }

    public bool TwoRows
    {
        get => !oneRow;
        set => OneRow = !value;
    }

    public int Columns => oneRow ? 4 : 2;

    public string Summary
    {
        get => summary;
        private set => Set(ref summary, value);
    }

    public bool RevealKey
    {
        get => revealKey;
        set
        {
            if (Set(ref revealKey, value))
            {
                UpdateKeyText();
            }
        }
    }

    public string KeyText
    {
        get => keyText;
        private set => Set(ref keyText, value);
    }

    public string? CopiedNotice
    {
        get => copiedNotice;
        private set => Set(ref copiedNotice, value);
    }

    public ICommand CopyKeyCommand { get; }

    public ICommand ToggleRevealCommand { get; }

    public void Update(EngineSnapshot snapshot)
    {
        for (int i = 0; i < Slots.Count; i++)
        {
            var device = i < snapshot.Layout.Count ? snapshot.Layout[i] : null;
            var slot = Slots[i];
            slot.Name = device?.Name;
            slot.State = device?.State ?? DeviceState.Offline;
            slot.Route = device?.Route ?? string.Empty;
            slot.IsActive = device != null && string.Equals(device.Name, snapshot.ActiveMachine, StringComparison.OrdinalIgnoreCase);
        }

        if (oneRow != snapshot.OneRow)
        {
            oneRow = snapshot.OneRow;
            OnPropertyChanged(nameof(OneRow));
            OnPropertyChanged(nameof(TwoRows));
            OnPropertyChanged(nameof(Columns));
        }

        int others = snapshot.Layout.Count(d => d != null && d.State != DeviceState.ThisPc);
        int connected = snapshot.Layout.Count(d => d?.State == DeviceState.Connected);
        Summary = others == 0
            ? "Just this PC so far. Add another PC to get started."
            : $"{connected} of {others} other {(others == 1 ? "PC" : "PCs")} connected";
        UpdateKeyText();
    }

    /// <summary>Called by the view when a card is dragged onto another position.</summary>
    public void Move(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= Slots.Count || to >= Slots.Count)
        {
            return;
        }

        var names = Slots.Select(s => s.Name).ToList();
        (names[from], names[to]) = (names[to], names[from]);
        for (int i = 0; i < Slots.Count; i++)
        {
            Slots[i].Name = names[i];
        }

        SaveLayout();
    }

    private void SaveLayout() => engine.SetLayout(Slots.Select(s => s.Name).ToList(), oneRow);

    private void UpdateKeyText()
    {
        string key = engine.GetPairingKey();
        KeyText = revealKey ? FormatKey(key) : FormatKey(new string(Bullet, key.Length));
    }

    internal static string FormatKey(string key) =>
        string.Join("  ", Enumerable.Range(0, (key.Length + 3) / 4).Select(i => key.Substring(i * 4, Math.Min(4, key.Length - (i * 4)))));

    private async void CopyKey()
    {
        try
        {
            Clipboard.SetText(engine.GetPairingKey());
            CopiedNotice = "Copied";
            await Task.Delay(1800);
            CopiedNotice = null;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            CopiedNotice = "Clipboard busy, try again";
        }
    }
}
