// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

using Settings.UI.Library.Attributes;

namespace Microsoft.PowerToys.Settings.UI.Library
{
#pragma warning disable SA1649 // File name should match first type name
    public struct ConnectionRequest
#pragma warning restore SA1649 // File name should match first type name
    {
        public string PCName { get; set; }

        public string SecurityKey { get; set; }
    }

    public struct NewKeyGenerationRequest
    {
    }

    public class MouseWithoutBordersProperties : ICloneable
    {
        private List<string> _machineMatrixString = new List<string>();

        [CmdConfigureIgnore]
        public static HotkeySettings DefaultHotKeySwitch2AllPC => new HotkeySettings();

        [CmdConfigureIgnore]
        public static HotkeySettings DefaultHotKeyLockMachine => new HotkeySettings(true, true, true, false, 0x4C);

        [CmdConfigureIgnore]
        public static HotkeySettings DefaultHotKeyReconnect => new HotkeySettings(true, true, true, false, 0x52);

        [CmdConfigureIgnore]
        public static HotkeySettings DefaultHotKeyToggleEasyMouse => new HotkeySettings(true, true, true, false, 0x45);

        [CmdConfigureIgnore]
        public StringProperty SecurityKey { get; set; }

        [CmdConfigureIgnore]
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool UseService { get; set; }

        [CmdConfigureIgnore]
        public BoolProperty AllowNonConsoleSessions { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool ShowOriginalUI { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool WrapMouse { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool ShareClipboard { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool TransferFile { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool HideMouseAtScreenEdge { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool DrawMouseCursor { get; set; }

        // Borderless Computing: while a game or app has captured the mouse, screen edges don't switch PCs.
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool RespectMouseCapture { get; set; }

        // Borderless Computing: gaming mode checks game mouse capture 3x as often.
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool GamingMode { get; set; }

        // Borderless Computing: share game controllers with whichever PC is active (default on).
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool ShareControllers { get; set; }

        // Borderless Computing: control UAC prompts and the lock screen from other PCs (default on).
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool SecureDesktopControl { get; set; }

        // Borderless Computing: sounds for connections, switching, the window and clipboard/files (default on, this PC only).
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool PlaySounds { get; set; }

        // Borderless Computing: a brief glow where the pointer arrives on a PC (default on, this PC only).
        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool SwitchGlow { get; set; }

        // Borderless Computing: the window's look: 0 same as Windows, 1 dark, 2 light; and its tint, 0 clear to 100 solid
        // (this PC only).
        public int Theme { get; set; }

        public int GlassTint { get; set; } = 55;

        // Borderless Computing: layout by monitors: "revision;name|x|y;..." (see ScreenLayout).
        public string ScreenLayout { get; set; } = string.Empty;

        // Borderless Computing: revision of the settings shared across PCs (see SettingsSync).
        public int SettingsRevision { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool ValidateRemoteMachineIP { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool SameSubnetOnly { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool BlockScreenSaverOnOtherMachines { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool MoveMouseRelatively { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool BlockMouseAtScreenCorners { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool ShowClipboardAndNetworkStatusMessages { get; set; }

        [CmdConfigureIgnoreAttribute]
        public List<string> MachineMatrixString
        {
            get => _machineMatrixString;
            init => _machineMatrixString = value ?? new List<string>();
        }

        public void ReplaceMachineMatrixString(IEnumerable<string> value)
        {
            // Publish a complete snapshot; readers may still hold the previous list.
            var replacement = value?.ToList() ?? new List<string>();
            _machineMatrixString = replacement;
        }

        [CmdConfigureIgnoreAttribute]
        public StringProperty MachinePool { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        [CmdConfigureIgnoreAttribute]
        public bool MatrixOneRow { get; set; }

        public IntProperty EasyMouse { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool DisableEasyMouseWhenForegroundWindowIsFullscreen { get; set; }

        // Apps that are to be excluded when using DisableEasyMouseWhenForegroundWindowIsFullscreen
        // meaning that it is possible to switch screen when these apps are running in fullscreen.
        [CmdConfigureIgnore]
        public GenericProperty<HashSet<string>> EasyMouseFullscreenSwitchBlockExcludedApps { get; set; }

        [CmdConfigureIgnore]
        public IntProperty MachineID { get; set; }

        [CmdConfigureIgnoreAttribute]
        public IntProperty LastX { get; set; }

        [CmdConfigureIgnoreAttribute]
        public IntProperty LastY { get; set; }

        [CmdConfigureIgnoreAttribute]
        public IntProperty PackageID { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        [CmdConfigureIgnoreAttribute]
        public bool FirstRun { get; set; }

        public IntProperty HotKeySwitchMachine { get; set; }

        [ObsoleteAttribute("Use ToggleEasyMouseShortcut instead", false)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        [CmdConfigureIgnoreAttribute]
        public IntProperty HotKeyToggleEasyMouse { get; set; }

        [ObsoleteAttribute("Use LockMachineShortcut instead", false)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        [CmdConfigureIgnoreAttribute]
        public IntProperty HotKeyLockMachine { get; set; }

        [ObsoleteAttribute("Use ReconnectShortcut instead", false)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        [CmdConfigureIgnoreAttribute]
        public IntProperty HotKeyReconnect { get; set; }

        [ObsoleteAttribute("Use Switch2AllPCShortcut instead", false)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        [CmdConfigureIgnoreAttribute]
        public IntProperty HotKeySwitch2AllPC { get; set; }

        public HotkeySettings ToggleEasyMouseShortcut { get; set; }

        public HotkeySettings LockMachineShortcut { get; set; }

        public HotkeySettings ReconnectShortcut { get; set; }

        public HotkeySettings Switch2AllPCShortcut { get; set; }

        [CmdConfigureIgnoreAttribute]
        public IntProperty TCPPort { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        public bool DrawMouseEx { get; set; }

        public StringProperty Name2IP { get; set; }

        [JsonConverter(typeof(BoolPropertyJsonConverter))]
        [CmdConfigureIgnoreAttribute]
        public bool FirstCtrlShiftS { get; set; }

        [CmdConfigureIgnoreAttribute]
        public StringProperty DeviceID { get; set; }

        public MouseWithoutBordersProperties()
        {
            SecurityKey = new StringProperty(string.Empty);
            WrapMouse = true;
            ShareClipboard = true;
            TransferFile = true;
            HideMouseAtScreenEdge = true;
            DrawMouseCursor = true;
            RespectMouseCapture = true;
            ShareControllers = true;
            SecureDesktopControl = true;
            PlaySounds = true;
            SwitchGlow = true;
            ValidateRemoteMachineIP = false;
            SameSubnetOnly = false;
            BlockScreenSaverOnOtherMachines = true;
            MoveMouseRelatively = false;
            BlockMouseAtScreenCorners = false;
            ShowClipboardAndNetworkStatusMessages = false;
            EasyMouse = new IntProperty(1);
            MachineMatrixString = new List<string>();
            DeviceID = new StringProperty(string.Empty);
            ShowOriginalUI = false;
            UseService = false;

            DisableEasyMouseWhenForegroundWindowIsFullscreen = true;
            EasyMouseFullscreenSwitchBlockExcludedApps = new GenericProperty<HashSet<string>>(new HashSet<string>(StringComparer.OrdinalIgnoreCase));

            HotKeySwitchMachine = new IntProperty(0x70); // VK.F1
            ToggleEasyMouseShortcut = DefaultHotKeyToggleEasyMouse;
            LockMachineShortcut = DefaultHotKeyLockMachine;
            ReconnectShortcut = DefaultHotKeyReconnect;
            Switch2AllPCShortcut = DefaultHotKeySwitch2AllPC;

            // These are internal, i.e. cannot be edited directly from UI
            AllowNonConsoleSessions = new BoolProperty(false);
            MachinePool = ":,:,:,:";
            MatrixOneRow = true;
            MachineID = new IntProperty(0);
            LastX = new IntProperty(0);
            LastY = new IntProperty(0);
            PackageID = new IntProperty(0);
            FirstRun = false;
            TCPPort = new IntProperty(15100);
            DrawMouseEx = true;
            Name2IP = new StringProperty(string.Empty);
            FirstCtrlShiftS = false;
        }

        public object Clone()
        {
            var clone = new MouseWithoutBordersProperties();
            clone = this;
            return clone;
        }
    }
}
