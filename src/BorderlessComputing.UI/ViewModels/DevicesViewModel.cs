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
        if (slot?.Name == null || slot.IsThisPc)
        {
            return;
        }

        string name = slot.Name;
        slot.Name = null;
        slot.IsActive = false;
        engine.RemoveFromLayout(name);
    }

    // ---- Add a PC ----------------------------------------------------------------------------------------

    private bool isAdding;
    private int addSlot = -1;
    private string enteredCode = string.Empty;
    private string? addError;
    private string? addStatus;
    private string myCode = string.Empty;
    private HashSet<string> namesWhenOpened = new(StringComparer.OrdinalIgnoreCase);

    public ICommand OpenAddCommand => new RelayCommand(p => OpenAdd(p as DeviceSlot));

    public ICommand CloseAddCommand => new RelayCommand(() => IsAdding = false);

    /// <summary>Escape closes whichever dialog is open.</summary>
    public ICommand EscapeCommand => new RelayCommand(() =>
    {
        IsAdding = false;
        PendingRemoval = null;
    });

    public ICommand AddAvailableCommand => new RelayCommand(p =>
    {
        if (p is string name)
        {
            engine.AddToLayout(name, addSlot);
            engine.PlaySound(UiSound.Success);
            IsAdding = false;
        }
    });

    public ICommand ConnectCodeCommand => new RelayCommand(
        _ =>
        {
            AddError = engine.SetPairingKey(enteredCode);
            engine.PlaySound(AddError == null ? UiSound.Success : UiSound.Error);
            if (AddError == null)
            {
                EnteredCode = string.Empty;
                AddStatus = "Code saved. Looking for your other PC...";
                UpdateKeyText();
            }
        },
        _ => !string.IsNullOrWhiteSpace(enteredCode));

    private string enteredName = string.Empty;

    /// <summary>Another PC's name, to add it over the local network without the relay.</summary>
    public string EnteredName
    {
        get => enteredName;
        set
        {
            if (Set(ref enteredName, value))
            {
                AddError = null;
            }
        }
    }

    public ICommand AddByNameCommand => new RelayCommand(
        _ =>
        {
            string name = enteredName.Trim();
            AddError = engine.AddByName(name, addSlot);
            engine.PlaySound(AddError == null ? UiSound.Success : UiSound.Error);
            if (AddError == null)
            {
                IsAdding = false;
            }
        },
        _ => !string.IsNullOrWhiteSpace(enteredName));

    public ObservableCollection<string> Available { get; } = [];

    public bool HasAvailable => Available.Count > 0;

    public bool IsAdding
    {
        get => isAdding;
        private set
        {
            if (Set(ref isAdding, value) && !value)
            {
                AddError = null;
                AddStatus = null;
                EnteredCode = string.Empty;
                EnteredName = string.Empty;
            }
        }
    }

    /// <summary>This PC's code, always shown in full in the add dialog (that's its purpose).</summary>
    public string MyCode
    {
        get => myCode;
        private set => Set(ref myCode, value);
    }

    public string EnteredCode
    {
        get => enteredCode;
        set
        {
            if (Set(ref enteredCode, value))
            {
                AddError = null;
            }
        }
    }

    public string? AddError
    {
        get => addError;
        private set => Set(ref addError, value);
    }

    public string? AddStatus
    {
        get => addStatus;
        private set => Set(ref addStatus, value);
    }

    private string connectionHint = string.Empty;
    private bool connectionProblem;

    /// <summary>Plain-language state of the internet link, shown in the add dialog so it never just "looks".</summary>
    public string ConnectionHint
    {
        get => connectionHint;
        private set => Set(ref connectionHint, value);
    }

    public bool ConnectionProblem
    {
        get => connectionProblem;
        private set => Set(ref connectionProblem, value);
    }

    public void OpenAdd(DeviceSlot? slot)
    {
        addSlot = slot?.Index ?? -1;
        namesWhenOpened = new HashSet<string>(Slots.Where(s => s.Name != null).Select(s => s.Name!), StringComparer.OrdinalIgnoreCase);
        MyCode = FormatKey(engine.GetPairingKey());
        IsAdding = true;
    }

    public ObservableCollection<DeviceSlot> Slots { get; } = [];

    private IReadOnlyList<PcScreens> screens = [];
    private string screensSignature = string.Empty;

    /// <summary>Every PC's monitors in the shared layout (the screen arrangement editor).</summary>
    public IReadOnlyList<PcScreens> Screens
    {
        get => screens;
        private set => Set(ref screens, value);
    }

    public bool HasScreens => screens.Count > 1;

    public ICommand IdentifyScreensCommand => new RelayCommand(() => engine.IdentifyScreens());

    /// <summary>The editor dropped a PC: save and send the new arrangement.</summary>
    public void CommitScreenOffsets(IReadOnlyDictionary<string, (int X, int Y)> offsets)
    {
        engine.SetScreenOffsets(offsets);
        engine.PlaySound(UiSound.ToggleOn); // the screens snapped into place
    }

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
        string signature = string.Join("|", snapshot.Screens.Select(p => $"{p.Name}:{p.OffsetX},{p.OffsetY}:" + string.Join(";", p.Screens.Select(s => $"{s.Left},{s.Top},{s.Width},{s.Height}"))));
        if (signature != screensSignature)
        {
            screensSignature = signature;
            Screens = snapshot.Screens;
            OnPropertyChanged(nameof(HasScreens));
        }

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

        if (!Available.SequenceEqual(snapshot.Available))
        {
            Available.Clear();
            foreach (var name in snapshot.Available)
            {
                Available.Add(name);
            }

            OnPropertyChanged(nameof(HasAvailable));
        }

        var net = snapshot.Internet;
        (ConnectionHint, ConnectionProblem) =
            net.Problem != null ? (net.Problem, true)
            : !net.Enabled ? ("The internet connection is off. Turn it on under Connection, or enter a code below.", true)
            : !net.RelayConnected ? ("Connecting to the relay...", false)
            : ("Online. Waiting for a PC with this code.", false);

        if (isAdding)
        {
            MyCode = FormatKey(engine.GetPairingKey());
            if (snapshot.Layout.Any(d => d != null && !namesWhenOpened.Contains(d.Name)))
            {
                IsAdding = false; // The new PC found us and joined the layout.
            }
        }

        int others = snapshot.Layout.Count(d => d != null && d.State != DeviceState.ThisPc);
        int connected = snapshot.Layout.Count(d => d?.State == DeviceState.Connected);
        Summary = others == 0
            ? "Just this PC so far. Click an open spot to add another."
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
            engine.PlaySound(UiSound.Success);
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
