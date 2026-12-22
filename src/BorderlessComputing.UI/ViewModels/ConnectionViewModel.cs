// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using BorderlessComputing.UI.Engine;

namespace BorderlessComputing.UI.ViewModels;

public sealed class ConnectionViewModel : ObservableObject
{
    private const char Bullet = (char)0x2022;
    private readonly IEngine engine;
    private bool internetEnabled;
    private string relayUrl = string.Empty;
    private string savedRelayUrl = string.Empty;
    private bool relayConnected;
    private string natSummary = string.Empty;
    private bool revealKey;
    private string keyText = string.Empty;
    private bool confirmingNewKey;
    private string? notice;
    private bool updating;
    private string enteredKey = string.Empty;
    private string? keyError;

    public ConnectionViewModel(IEngine engine)
    {
        this.engine = engine;
        SaveRelayCommand = new RelayCommand(_ => engine.SetInternet(internetEnabled, relayUrl.Trim()), _ => RelayUrlChanged);
        ToggleRevealCommand = new RelayCommand(() => RevealKey = !RevealKey);
        CopyKeyCommand = new RelayCommand(CopyKey);
        AskNewKeyCommand = new RelayCommand(() => ConfirmingNewKey = true);
        CancelNewKeyCommand = new RelayCommand(() => ConfirmingNewKey = false);
        ConfirmNewKeyCommand = new RelayCommand(() =>
        {
            engine.GenerateNewPairingKey();
            engine.PlaySound(UiSound.Success);
            ConfirmingNewKey = false;
            RevealKey = true;
            ShowNotice("New code created. Enter it on your other PCs.");
        });
        UseKeyCommand = new RelayCommand(
            _ =>
            {
                string candidate = string.Concat(enteredKey.Where(c => !char.IsWhiteSpace(c)));
                KeyError = engine.SetPairingKey(candidate);
                engine.PlaySound(KeyError == null ? UiSound.Success : UiSound.Error);
                if (KeyError == null)
                {
                    EnteredKey = string.Empty;
                    ShowNotice("Code saved. Connecting to your other PCs...");
                }
            },
            _ => !string.IsNullOrWhiteSpace(enteredKey));
        ReconnectCommand = new RelayCommand(() =>
        {
            engine.Reconnect();
            ShowNotice("Reconnecting...");
        });
    }

    public bool InternetEnabled
    {
        get => internetEnabled;
        set
        {
            if (Set(ref internetEnabled, value) && !updating)
            {
                engine.SetInternet(value, relayUrl.Trim());
            }
        }
    }

    public string RelayUrl
    {
        get => relayUrl;
        set
        {
            if (Set(ref relayUrl, value))
            {
                OnPropertyChanged(nameof(RelayUrlChanged));
            }
        }
    }

    public bool RelayUrlChanged => !string.Equals(relayUrl.Trim(), savedRelayUrl, StringComparison.Ordinal);

    public bool RelayConnected
    {
        get => relayConnected;
        private set
        {
            if (Set(ref relayConnected, value))
            {
                OnPropertyChanged(nameof(RelayStatus));
            }
        }
    }

    public string RelayStatus => !internetEnabled ? "Off" : relayConnected ? "Connected" : "Connecting";

    public string NatSummary
    {
        get => natSummary;
        private set => Set(ref natSummary, value);
    }

    public ObservableCollection<PeerLinkInfo> Links { get; } = [];

    public bool HasLinks => Links.Count > 0;

    public bool RevealKey
    {
        get => revealKey;
        set
        {
            if (Set(ref revealKey, value))
            {
                UpdateKey();
            }
        }
    }

    public string KeyText
    {
        get => keyText;
        private set => Set(ref keyText, value);
    }

    public bool ConfirmingNewKey
    {
        get => confirmingNewKey;
        set => Set(ref confirmingNewKey, value);
    }

    public string? Notice
    {
        get => notice;
        private set => Set(ref notice, value);
    }

    public ICommand SaveRelayCommand { get; }

    public ICommand ToggleRevealCommand { get; }

    public ICommand CopyKeyCommand { get; }

    public ICommand AskNewKeyCommand { get; }

    public ICommand CancelNewKeyCommand { get; }

    public ICommand ConfirmNewKeyCommand { get; }

    public ICommand ReconnectCommand { get; }

    public ICommand UseKeyCommand { get; }

    public string EnteredKey
    {
        get => enteredKey;
        set
        {
            if (Set(ref enteredKey, value))
            {
                KeyError = null;
            }
        }
    }

    public string? KeyError
    {
        get => keyError;
        private set => Set(ref keyError, value);
    }

    public void Update(EngineSnapshot snapshot)
    {
        updating = true;
        try
        {
            InternetEnabled = snapshot.Internet.Enabled;
            if (!string.Equals(savedRelayUrl, snapshot.Internet.RelayUrl, StringComparison.Ordinal))
            {
                bool userEditing = RelayUrlChanged;
                savedRelayUrl = snapshot.Internet.RelayUrl;
                if (!userEditing)
                {
                    RelayUrl = savedRelayUrl;
                }

                OnPropertyChanged(nameof(RelayUrlChanged));
            }

            RelayConnected = snapshot.Internet.RelayConnected;
            OnPropertyChanged(nameof(RelayStatus));
            NatSummary = snapshot.Internet.NatSummary;

            if (!Links.SequenceEqual(snapshot.Internet.Links))
            {
                Links.Clear();
                foreach (var link in snapshot.Internet.Links)
                {
                    Links.Add(link);
                }

                OnPropertyChanged(nameof(HasLinks));
            }

            UpdateKey();
        }
        finally
        {
            updating = false;
        }
    }

    private void UpdateKey()
    {
        string key = engine.GetPairingKey();
        KeyText = DevicesViewModel.FormatKey(revealKey ? key : new string(Bullet, key.Length));
    }

    private void CopyKey()
    {
        try
        {
            Clipboard.SetText(engine.GetPairingKey());
            engine.PlaySound(UiSound.Success);
            ShowNotice("Pairing code copied.");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowNotice("Clipboard busy, try again.");
        }
    }

    private async void ShowNotice(string text)
    {
        Notice = text;
        await Task.Delay(2500);
        if (Notice == text)
        {
            Notice = null;
        }
    }
}
