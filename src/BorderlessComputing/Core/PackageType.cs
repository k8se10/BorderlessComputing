// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

// <summary>
//     Package format/conversion.
// </summary>
// <history>
//     2008 created by Truong Do (ductdo).
//     2009-... modified by Truong Do (TruongDo).
//     2023- Included in PowerToys.
// </history>
namespace MouseWithoutBorders.Core;

internal enum PackageType // : int
{
    // Search for PACKAGE_TYPE_RELATED before changing these!
    Invalid = 0xFF,

    Error = 0xFE,

    Hi = 2,
    Hello = 3,
    ByeBye = 4,

    Heartbeat = 20,
    Awake = 21,
    HideMouse = 50,
    Heartbeat_ex = 51,
    Heartbeat_ex_l2 = 52,
    Heartbeat_ex_l3 = 53,

    // Borderless Computing: the controlled PC reports whether its foreground app holds the mouse (Md.X = 1 or 0).
    CaptureState = 60,

    // Borderless Computing: controller sharing (GamepadShare). Which PC is active (Md.X = machine ID, sent to all).
    GamepadActive = 61,

    // Borderless Computing: one shared controller's state, sent to the active PC (see GamepadShare for the layout).
    GamepadState = 62,

    // Borderless Computing: rumble for a shared controller, sent back to the PC it's plugged into.
    GamepadRumble = 63,

    // Borderless Computing: layout by monitors (ScreenLayout). One monitor of the sender. Must stay a 32-byte package
    // (older versions read unknown types as 32 bytes; a big package would break their connection).
    MonitorInfo = 64,

    // Borderless Computing: layout by monitors (ScreenLayout). One PC's offset in the shared layout (32-byte package).
    LayoutOffset = 65,

    // Borderless Computing: show every monitor's PC name and number for a few seconds (layout editor's Identify).
    LayoutIdentify = 66,

    // Borderless Computing: shared settings with a revision; the newest wins on every PC (SettingsSync, 32-byte).
    SettingsSync = 67,

    Clipboard = 69,
    ClipboardDragDrop = 70,
    ClipboardDragDropEnd = 71,
    ExplorerDragDrop = 72,
    ClipboardCapture = 73,
    CaptureScreenCommand = 74,
    ClipboardDragDropOperation = 75,
    ClipboardDataEnd = 76,
    MachineSwitched = 77,
    ClipboardAsk = 78,
    ClipboardPush = 79,

    NextMachine = 121,
    Keyboard = 122,
    Mouse = 123,
    ClipboardText = 124,
    ClipboardImage = 125,

    Handshake = 126,
    HandshakeAck = 127,

    Matrix = 128,
    MatrixSwapFlag = 2,
    MatrixTwoRowFlag = 4,
}
