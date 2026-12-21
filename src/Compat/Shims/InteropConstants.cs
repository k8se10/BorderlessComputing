// Copyright (c) Microsoft Corporation and Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.
// Borderless Computing: stand-in for a PowerToys component this fork no longer depends on.

namespace PowerToys.Interop
{
    public static class Constants
    {
        // Named events other local tools can signal, scoped to the user's session.
        public static string MWBToggleEasyMouseEvent() => @"Local\BorderlessComputing-ToggleEasyMouse";

        public static string MWBReconnectEvent() => @"Local\BorderlessComputing-Reconnect";
    }
}
