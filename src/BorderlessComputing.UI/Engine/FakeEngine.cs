// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

namespace BorderlessComputing.UI.Engine;

/// <summary>Sample data for previews and design work. No real input or networking.</summary>
public sealed class FakeEngine : IEngine
{
    private string?[] slots = ["DESKTOP", "SIM-PC", "LAPTOP", null];
    private bool oneRow = true;
    private EngineOptions options = new()
    {
        Shortcuts =
        [
            new Shortcut(ShortcutId.AllPcs, "Control all PCs at once", string.Empty),
            new Shortcut(ShortcutId.EdgeSwitching, "Turn edge switching on or off", "Win + Ctrl + Alt + E"),
            new Shortcut(ShortcutId.Lock, "Lock all PCs", "Win + Ctrl + Alt + L"),
            new Shortcut(ShortcutId.Reconnect, "Reconnect", "Win + Ctrl + Alt + R"),
        ],
        FullscreenExceptions = "vlc",
        PcAddresses = "OFFICE-PC 192.168.1.20",
    };

    private readonly Dictionary<string, (int X, int Y)> screenOffsets = new() { ["DESKTOP"] = (0, 0), ["SIM-PC"] = (4480, 360), ["LAPTOP"] = (447, 3040) };

    private bool internet = true;
    private string relay = "https://borderless-computing-relay.example.workers.dev";
    private string key = "HK7PQ2VLM9XRT4NB";

    public EngineSnapshot GetSnapshot()
    {
        Device? Map(string? name) => name switch
        {
            null => null,
            "DESKTOP" => new Device(name, DeviceState.ThisPc, "Running here"),
            "SIM-PC" => new Device(name, DeviceState.Connected, "Direct over the internet"),
            _ => new Device(name, DeviceState.Connecting, "Finding a path"),
        };

        return new EngineSnapshot(
            "DESKTOP",
            slots.Select(Map).ToList(),
            oneRow,
            "SIM-PC",
            options,
            new InternetStatus(
                internet,
                relay,
                internet,
                "Strict NAT (mobile hotspot). Direct links work toward most home networks.",
                internet ? [new PeerLinkInfo("SIM-PC", "Direct over the internet", true), new PeerLinkInfo("LAPTOP", "Finding a path", false)] : []),
            "0.5.1-beta")
        {
            Available = slots.Contains("OFFICE-PC") ? [] : ["OFFICE-PC"],
            Screens =
            [
                new PcScreens("DESKTOP", true, screenOffsets["DESKTOP"].X, screenOffsets["DESKTOP"].Y, [new ScreenInfo(0, 0, 2560, 1440, true), new ScreenInfo(2560, 360, 1920, 1080, false), new ScreenInfo(447, 1440, 2560, 1600, false)]),
                new PcScreens("SIM-PC", false, screenOffsets["SIM-PC"].X, screenOffsets["SIM-PC"].Y, [new ScreenInfo(0, 0, 1920, 1080, true)]),
                new PcScreens("LAPTOP", false, screenOffsets["LAPTOP"].X, screenOffsets["LAPTOP"].Y, [new ScreenInfo(0, 0, 1920, 1200, true)]),
            ],
        };
    }

    public void SetScreenOffsets(IReadOnlyDictionary<string, (int X, int Y)> offsets)
    {
        foreach (var o in offsets)
        {
            screenOffsets[o.Key] = o.Value;
        }
    }

    public void IdentifyScreens()
    {
    }

    public void AddToLayout(string name, int slot)
    {
        if (slots.Contains(name))
        {
            return;
        }

        int target = slot >= 0 && slot < 4 && slots[slot] == null ? slot : Array.IndexOf(slots, null);
        if (target >= 0)
        {
            slots[target] = name;
        }
    }

    public string? AddByName(string name, int slot)
    {
        AddToLayout(name.ToUpperInvariant(), slot);
        return null;
    }

    public void RemoveFromLayout(string name)
    {
        int i = Array.IndexOf(slots, name);
        if (i >= 0)
        {
            slots[i] = null;
        }
    }

    public void SetLayout(IReadOnlyList<string?> newSlots, bool newOneRow)
    {
        slots = newSlots.Concat(Enumerable.Repeat<string?>(null, 4)).Take(4).ToArray();
        oneRow = newOneRow;
    }

    public void SetOptions(EngineOptions newOptions) => options = newOptions;

    public string? SetShortcut(ShortcutId id, KeyCombo? keys)
    {
        if (keys?.Problem is { } problem)
        {
            return problem;
        }

        string text = keys == null ? string.Empty : (keys.Win ? "Win + " : "") + (keys.Ctrl ? "Ctrl + " : "") + (keys.Alt ? "Alt + " : "") + (keys.Shift ? "Shift + " : "") + (char)keys.Key;
        options = options with { Shortcuts = options.Shortcuts.Select(s => s.Id == id ? s with { Keys = text } : s).ToList() };
        return null;
    }

    public void SetInternet(bool enabled, string relayUrl)
    {
        internet = enabled;
        relay = relayUrl;
    }

    public string GetPairingKey() => key;

    public string GenerateNewPairingKey() => key = "NEWKEY" + Random.Shared.Next(1000000000, int.MaxValue);

    public string? SetPairingKey(string newKey)
    {
        if (newKey.Length < 16)
        {
            return "Keys are at least 16 characters long.";
        }

        key = newKey;
        return null;
    }

    public void Reconnect()
    {
    }

    public void PlaySound(UiSound sound)
    {
    }

    public void OpenLogsFolder()
    {
    }
}
