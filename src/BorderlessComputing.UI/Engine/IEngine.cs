// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

namespace BorderlessComputing.UI.Engine;

/// <summary>How a device in the layout is doing, from this PC's point of view.</summary>
public enum DeviceState
{
    ThisPc,
    Connected,
    Connecting,
    Offline,
}

/// <summary>When moving the mouse past a screen edge switches PCs (MWB's "Easy Mouse").</summary>
public enum EdgeSwitching
{
    Off = 0,
    Always = 1,
    WithCtrl = 2,
    WithShift = 3,
}

/// <summary>The window's colours.</summary>
public enum AppTheme
{
    /// <summary>Same as Windows' app mode.</summary>
    Windows = 0,
    Dark = 1,
    Light = 2,
}

/// <summary>One monitor of a PC, in that PC's own desktop pixels.</summary>
public sealed record ScreenInfo(int Left, int Top, int Width, int Height, bool Primary);

/// <summary>A PC's monitors and where they sit in the shared layout (canvas = own pixels + offset).</summary>
public sealed record PcScreens(string Name, bool ThisPc, int OffsetX, int OffsetY, IReadOnlyList<ScreenInfo> Screens);

/// <summary>One PC in the layout. Route is a plain-language description of how we reach it.</summary>
public sealed record Device(string Name, DeviceState State, string Route);

public sealed record EngineOptions
{
    public EdgeSwitching EdgeSwitching { get; init; } = EdgeSwitching.Always;

    public bool WrapMouse { get; init; }

    public bool HideMouseAtEdge { get; init; }

    public bool BlockCorners { get; init; }

    public bool MoveRelatively { get; init; }

    public bool ShareClipboard { get; init; } = true;

    public bool TransferFiles { get; init; } = true;

    public bool DrawMouseCursor { get; init; } = true;

    /// <summary>While a game or app holds the mouse, edges don't switch PCs, and controlled games get raw movement.</summary>
    public bool RespectMouseCapture { get; init; } = true;

    /// <summary>Checks game mouse capture 3x as often, so switching and Alt+Tab react faster.</summary>
    public bool GamingMode { get; init; }

    /// <summary>Game controllers follow the active PC: plugged into one PC, usable on whichever PC you're on.</summary>
    public bool ShareControllers { get; init; } = true;

    /// <summary>Other PCs can answer UAC prompts and the lock screen on this PC (needs the Secure Desktop service).</summary>
    public bool SecureDesktopControl { get; init; } = true;

    /// <summary>Why secure-desktop control can't work on this PC (plain words), or null. Read-only status.</summary>
    public string? SecureDesktopProblem { get; init; }

    /// <summary>Why controller sharing can't fully work on this PC (plain words), or null. Read-only status.</summary>
    public string? ControllersProblem { get; init; }

    public bool BlockScreenSaver { get; init; } = true;

    /// <summary>Sounds for connections, switching, the window and clipboard/files. This PC only.</summary>
    public bool PlaySounds { get; init; } = true;

    /// <summary>A brief glow where the pointer arrives when you switch to this PC. This PC only.</summary>
    public bool SwitchGlow { get; init; } = true;

    /// <summary>Dark, light or the same as Windows. This PC only.</summary>
    public AppTheme Theme { get; init; }

    /// <summary>How much of the window's own colour lies over the glass: 0 is the clearest, 100 is solid. This PC only.</summary>
    public int GlassTint { get; init; } = 55;

    /// <summary>A fullscreen app on this PC keeps the mouse, like in Mouse Without Borders. This PC only.</summary>
    public bool FullscreenKeepsMouse { get; init; } = true;

    /// <summary>Programs that rule doesn't apply to, one per line. This PC only.</summary>
    public string FullscreenExceptions { get; init; } = string.Empty;

    /// <summary>Messages about connections and the clipboard from the tray icon. This PC only.</summary>
    public bool StatusMessages { get; init; }

    /// <summary>Fixed addresses for PCs whose name can't be looked up: "NAME address", one per line. This PC only.</summary>
    public string PcAddresses { get; init; } = string.Empty;

    /// <summary>Which keys, with Ctrl+Alt, go straight to a PC. This PC only.</summary>
    public SwitchKeys SwitchKeys { get; init; }

    public bool SameSubnetOnly { get; init; }

    public bool ValidateRemoteIp { get; init; }

    public IReadOnlyList<Shortcut> Shortcuts { get; init; } = [];
}

/// <summary>Ctrl+Alt plus these go straight to the first, second, third or fourth PC in the layout.</summary>
public enum SwitchKeys
{
    FunctionKeys = 0,
    Digits = 1,
    Off = 2,
}

public enum ShortcutId
{
    AllPcs,
    EdgeSwitching,
    Lock,
    Reconnect,
}

/// <summary>A keyboard shortcut in words. Keys is empty when it isn't set.</summary>
public sealed record Shortcut(ShortcutId Id, string Action, string Keys);

/// <summary>Keys the user pressed for a shortcut. Key is a Windows virtual-key code.</summary>
public sealed record KeyCombo(bool Win, bool Ctrl, bool Alt, bool Shift, int Key)
{
    /// <summary>Why this can't be a shortcut (plain words), or null.</summary>
    public string? Problem =>
        !Win && !Ctrl && !Alt ? "Include Ctrl, Alt or Win, so normal typing never sets it off."
        : Ctrl && Alt && Key is 0x2E or 0x23 ? "Ctrl+Alt+Del and Ctrl+Alt+End are already taken."
        : Key is <= 0 or > 254 ? "That key can't be used."
        : null;
}

/// <summary>A direct peer-to-peer link. Path is plain language, e.g. "Same network" or "Direct over the internet".</summary>
public sealed record PeerLinkInfo(string Name, string Path, bool Up);

public sealed record InternetStatus(bool Enabled, string RelayUrl, bool RelayConnected, string NatSummary, IReadOnlyList<PeerLinkInfo> Links)
{
    /// <summary>Why the internet link can't work on this PC (plain words), or null.</summary>
    public string? Problem { get; init; }
}

/// <summary>
/// Everything the UI shows, read in one go. Layout has up to four slots in reading order. Empty slots are null.
/// </summary>
public sealed record EngineSnapshot(
    string ThisMachine,
    IReadOnlyList<Device?> Layout,
    bool OneRow,
    string? ActiveMachine,
    EngineOptions Options,
    InternetStatus Internet,
    string Version)
{
    /// <summary>PCs with the same code that are linked but not in the layout (e.g. removed earlier).</summary>
    public IReadOnlyList<string> Available { get; init; } = [];

    /// <summary>Every PC that has reported its monitors, placed in the shared layout (issue #18).</summary>
    public IReadOnlyList<PcScreens> Screens { get; init; } = [];
}

/// <summary>
/// The UI's only view of the app. The real implementation adapts MWB's engine. A fake one drives previews.
/// All calls come from the UI thread and should return quickly.
/// </summary>
public interface IEngine
{
    EngineSnapshot GetSnapshot();

    void SetLayout(IReadOnlyList<string?> slots, bool oneRow);

    /// <summary>Saves where each PC's monitors sit in the shared layout and sends it to every PC.</summary>
    void SetScreenOffsets(IReadOnlyDictionary<string, (int X, int Y)> offsets);

    /// <summary>Shows each monitor's PC name and number on every PC for a few seconds.</summary>
    void IdentifyScreens();

    /// <summary>Puts a found PC in the layout (in <paramref name="slot"/> if free) and connects to it.</summary>
    void AddToLayout(string name, int slot);

    /// <summary>
    /// Adds a PC on the same network by its name, without the relay. Both PCs need the same code. Returns an error for the
    /// user, or null.
    /// </summary>
    string? AddByName(string name, int slot);

    /// <summary>Takes a PC out of the layout and stops it being added back automatically.</summary>
    void RemoveFromLayout(string name);

    void SetOptions(EngineOptions options);

    /// <summary>Changes a shortcut, or turns it off (null). Returns an error for the user, or null.</summary>
    string? SetShortcut(ShortcutId id, KeyCombo? keys);

    void SetInternet(bool enabled, string relayUrl);

    string GetPairingKey();

    string GenerateNewPairingKey();

    /// <summary>Uses a code (key) from another PC and turns the internet connection on. Returns an error for the user, or null.</summary>
    string? SetPairingKey(string key);

    void Reconnect();

    void OpenLogsFolder();

    /// <summary>Plays one of the app's sounds (if sounds are on). Returns at once.</summary>
    void PlaySound(UiSound sound);
}

public enum UiSound
{
    Click,
    ToggleOn,
    ToggleOff,
    Success,
    Error,
}
