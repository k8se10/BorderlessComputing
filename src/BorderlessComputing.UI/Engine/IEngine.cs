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

    public bool BlockScreenSaver { get; init; } = true;

    public bool SameSubnetOnly { get; init; }

    public bool ValidateRemoteIp { get; init; }

    public IReadOnlyList<Shortcut> Shortcuts { get; init; } = [];
}

public sealed record Shortcut(string Action, string Keys);

/// <summary>A direct peer-to-peer link. Path is plain language, e.g. "Same network" or "Direct over the internet".</summary>
public sealed record PeerLinkInfo(string Name, string Path, bool Up);

public sealed record InternetStatus(bool Enabled, string RelayUrl, bool RelayConnected, string NatSummary, IReadOnlyList<PeerLinkInfo> Links);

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
    string Version);

/// <summary>
/// The UI's only view of the app. The real implementation adapts MWB's engine. A fake one drives previews.
/// All calls come from the UI thread and should return quickly.
/// </summary>
public interface IEngine
{
    EngineSnapshot GetSnapshot();

    void SetLayout(IReadOnlyList<string?> slots, bool oneRow);

    void SetOptions(EngineOptions options);

    void SetInternet(bool enabled, string relayUrl);

    string GetPairingKey();

    string GenerateNewPairingKey();

    /// <summary>Uses a key from another PC. Returns an error message for the user, or null on success.</summary>
    string? SetPairingKey(string key);

    void Reconnect();

    void OpenLogsFolder();
}
