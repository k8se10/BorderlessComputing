// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

namespace BorderlessComputing.P2P;

/// <summary>Logging seam. The app points this at MWB's Logger. Never pass secrets, keys or clipboard data.</summary>
public static class P2PLog
{
    private static Action<string> sink = _ => { };

    public static Action<string> Sink
    {
        get => sink;
        set => sink = value ?? (_ => { });
    }

    internal static void Info(string message)
    {
        try
        {
            sink("[P2P] " + message);
        }
        catch
        {
            // Logging must never break the transport.
        }
    }
}
