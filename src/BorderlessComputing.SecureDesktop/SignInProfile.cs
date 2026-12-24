// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

// Shared by the secure-desktop service/agent and the app (linked into BorderlessComputing.csproj).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// What the sign-in agent needs to join the user's other PCs while nobody is signed in (first boot, after signing
    /// out). The app sends it to the service over the control pipe whenever it changes; the service keeps it encrypted.
    /// </summary>
    internal sealed class SignInProfile
    {
        /// <summary>Largest serialized profile the service accepts.</summary>
        internal const int MaxBytes = 16 * 1024;

        internal const int MinKeyLength = 16;
        private const int MaxPeers = 16;
        private const int MaxAddressesPerPeer = 8;
        private const int MaxNameLength = 32;

        /// <summary>False when the user turned off control of UAC prompts and the lock screen: the service then forgets everything.</summary>
        public bool Enabled { get; set; }

        public string PairingKey { get; set; } = string.Empty;

        public string MachineName { get; set; } = string.Empty;

        /// <summary>The app's machine ID, so other PCs see the same PC before and after sign-in.</summary>
        public uint MachineId { get; set; }

        /// <summary>The app's base port. Messages use this + 1.</summary>
        public int TcpPort { get; set; }

        public bool RelayEnabled { get; set; }

        public string RelayUrl { get; set; } = string.Empty;

        /// <summary>The layout grid (up to four names, empty for a free spot), used to leave this PC in relative mode.</summary>
        public string[] Layout { get; set; } = [];

        public bool OneRow { get; set; } = true;

        public List<SignInPeer> Peers { get; set; } = [];

        /// <summary>Who set this profile up. Filled in by the service, which only lets the same user change it.</summary>
        public string OwnerSid { get; set; } = string.Empty;

        internal byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this);

        /// <summary>Parses and checks a profile. Returns null, with a reason that never contains its contents, if it isn't usable.</summary>
        internal static SignInProfile Parse(ReadOnlySpan<byte> json, out string problem)
        {
            if (json.Length is 0 or > MaxBytes)
            {
                problem = "bad size";
                return null;
            }

            SignInProfile profile;
            try
            {
                profile = JsonSerializer.Deserialize<SignInProfile>(json);
            }
            catch (JsonException)
            {
                problem = "not valid JSON";
                return null;
            }

            problem = profile == null ? "empty" : profile.Check();
            return problem == null ? profile : null;
        }

        private string Check()
        {
            if (!Enabled)
            {
                return null; // nothing else is used
            }

            if (PairingKey is not { Length: >= MinKeyLength and <= 256 })
            {
                return "pairing code missing or too short";
            }

            if (!IsName(MachineName))
            {
                return "bad PC name";
            }

            if (MachineId is 0 or 255)
            {
                return "bad PC ID";
            }

            if (TcpPort is < 1024 or > 65534)
            {
                return "bad port";
            }

            if (RelayEnabled && !(Uri.TryCreate(RelayUrl, UriKind.Absolute, out Uri relay) && (relay.Scheme is "https" or "wss" or "http" or "ws")))
            {
                return "bad relay address";
            }

            if (Layout is not { Length: <= 4 } || Layout.Any(n => !string.IsNullOrEmpty(n) && !IsName(n)))
            {
                return "bad layout";
            }

            if (Peers is not { Count: <= MaxPeers }
                || Peers.Any(p => p == null || !IsName(p.Name) || p.Addresses is not { Length: <= MaxAddressesPerPeer } || p.Addresses.Any(a => !IPAddress.TryParse(a, out _))))
            {
                return "bad PC list";
            }

            return null;
        }

        private static bool IsName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength && !name.Any(char.IsControl);
    }

    internal sealed class SignInPeer
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>Addresses the user mapped to this name. The name itself is also looked up.</summary>
        public string[] Addresses { get; set; } = [];
    }
}
