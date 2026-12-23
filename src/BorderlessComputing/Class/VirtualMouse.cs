// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;
using MouseWithoutBorders.Core;

// Borderless Computing: new file. Mouse input for games through a virtual mouse, the way shared controllers go through a
// virtual controller. Windows marks SendInput movement as injected, and some games ignore it or read it differently.
// FakerInput (MIT, Travis Nickles, the driver DS4Windows uses) adds a HID mouse that games see as an ordinary one.
// Used only if the driver is installed and only while a game holds the mouse; otherwise nothing changes.
// Protocol: a 65-byte output report to the driver's vendor collection: 0x40, inner length, then the mouse report
// (0x03, buttons, X and Y as 16-bit relative, wheel, horizontal wheel).
namespace MouseWithoutBorders.Class
{
    internal static class VirtualMouse
    {
        private const ushort VendorId = 0xFE0F;
        private const ushort ProductId = 0x00FF;
        private const ushort ControlUsagePage = 0xFF00;
        private const ushort ControlUsage = 0x01;
        private const byte ControlReport = 0x40;
        private const byte RelativeMouseReport = 0x03;
        private const int ControlReportSize = 65;
        private const int MouseReportSize = 8;
        private const int WheelNotch = 120;
        private const long LookAgainMs = 30_000;

        private static readonly object Gate = new();
        private static readonly byte[] Report = new byte[ControlReportSize];

        private static SafeFileHandle device;
        private static long nextLook;
        private static byte buttons;
        private static int owedX;
        private static int owedY;
        private static int owedWheel;
        private static int owedPan;

        /// <summary>Moves the virtual mouse. False if there isn't one: inject the movement instead.</summary>
        internal static bool TryMove(int dx, int dy)
        {
            lock (Gate)
            {
                if (!Open())
                {
                    return false;
                }

                int beforeX = owedX, beforeY = owedY;
                owedX += dx;
                owedY += dy;
                if (Flush())
                {
                    return true;
                }

                if (device != null)
                {
                    return true; // The driver was busy for a moment: the movement goes with the next report.
                }

                owedX = beforeX;
                owedY = beforeY;
                return false;
            }
        }

        /// <summary>
        /// Presses, releases or scrolls. With <paramref name="onlyRelease"/>, only lets go of a button this mouse is
        /// holding, so a button always comes up on the mouse it went down on. False: inject it instead.
        /// </summary>
        internal static bool TryButton(MOUSEDATA md, bool onlyRelease)
        {
            (byte mask, bool down) = ButtonOf(md);
            lock (Gate)
            {
                if (mask != 0 && !down)
                {
                    if ((buttons & mask) == 0)
                    {
                        return false;
                    }

                    buttons &= (byte)~mask;
                    return SendNow();
                }

                bool wheel = md.dwFlags is WM.WM_MOUSEWHEEL or WM.WM_MOUSEHWHEEL;
                if (onlyRelease || (mask == 0 && !wheel) || !Open())
                {
                    return false;
                }

                if (wheel)
                {
                    if (md.dwFlags == WM.WM_MOUSEWHEEL)
                    {
                        owedWheel += (short)md.WheelDelta;
                    }
                    else
                    {
                        owedPan += (short)md.WheelDelta;
                    }

                    _ = SendNow();
                    return true;
                }

                buttons |= mask;
                if (SendNow())
                {
                    return true;
                }

                buttons &= (byte)~mask;
                return false;
            }
        }

        /// <summary>Lets go of every button (control left this PC, or the app is closing).</summary>
        internal static void ReleaseAll()
        {
            lock (Gate)
            {
                owedX = owedY = owedWheel = owedPan = 0;
                if (buttons != 0)
                {
                    buttons = 0;
                    _ = SendNow();
                }
            }
        }

        private static (byte Mask, bool Down) ButtonOf(MOUSEDATA md)
        {
            byte extra = (byte)(md.WheelDelta == 2 ? 0x10 : 0x08); // XBUTTON2 or XBUTTON1
            return md.dwFlags switch
            {
                WM.WM_LBUTTONDOWN => (0x01, true),
                WM.WM_LBUTTONUP => (0x01, false),
                WM.WM_RBUTTONDOWN => (0x02, true),
                WM.WM_RBUTTONUP => (0x02, false),
                WM.WM_MBUTTONDOWN => (0x04, true),
                WM.WM_MBUTTONUP => (0x04, false),
                WM.WM_XBUTTONDOWN => (extra, true),
                WM.WM_XBUTTONUP => (extra, false),
                _ => ((byte)0, false),
            };
        }

        /// <summary>A button must not be lost: the driver takes one report per read, so retry for a moment if it's busy.</summary>
        private static bool SendNow()
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (Flush())
                {
                    return true;
                }

                if (device == null)
                {
                    return false;
                }

                System.Threading.Thread.Sleep(1);
            }

            return false;
        }

        private static bool Flush()
        {
            if (device == null)
            {
                return false;
            }

            int x = Math.Clamp(owedX, -short.MaxValue, short.MaxValue), y = Math.Clamp(owedY, -short.MaxValue, short.MaxValue);
            int wheel = Math.Clamp(owedWheel / WheelNotch, -127, 127), pan = Math.Clamp(owedPan / WheelNotch, -127, 127);
            Array.Clear(Report);
            Report[0] = ControlReport;
            Report[1] = MouseReportSize;
            Report[2] = RelativeMouseReport;
            Report[3] = buttons;
            _ = BitConverter.TryWriteBytes(Report.AsSpan(4), (short)x);
            _ = BitConverter.TryWriteBytes(Report.AsSpan(6), (short)y);
            Report[8] = (byte)(sbyte)wheel;
            Report[9] = (byte)(sbyte)pan;
            if (!WriteFile(device, Report, Report.Length, out _, IntPtr.Zero))
            {
                int error = Marshal.GetLastWin32Error();
                if (error is ErrorDeviceNotConnected or ErrorInvalidHandle or ErrorFileNotFound or ErrorAccessDenied)
                {
                    Logger.Log($"The virtual mouse went away (error {error}); injecting movement instead.");
                    device.Dispose();
                    device = null;
                    buttons = 0;
                    owedX = owedY = owedWheel = owedPan = 0;
                    nextLook = Common.GetTick() + LookAgainMs;
                }

                return false;
            }

            owedX -= x;
            owedY -= y;
            owedWheel -= wheel * WheelNotch;
            owedPan -= pan * WheelNotch;
            return true;
        }

        private static bool Open()
        {
            if (device != null)
            {
                return true;
            }

            long now = Common.GetTick();
            if (now < nextLook)
            {
                return false;
            }

            nextLook = now + LookAgainMs;
            device = Find();
            if (device != null)
            {
                Logger.Log("Virtual mouse found (FakerInput): games on this PC get mouse input from it.");
            }

            return device != null;
        }

        private static SafeFileHandle Find()
        {
            HidD_GetHidGuid(out Guid hid);
            IntPtr set = SetupDiGetClassDevs(ref hid, null, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
            if (set == new IntPtr(-1))
            {
                return null;
            }

            try
            {
                var item = new SP_DEVICE_INTERFACE_DATA { Size = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hid, i, ref item); i++)
                {
                    string path = PathOf(set, ref item);
                    if (path == null)
                    {
                        continue;
                    }

                    // No access rights are needed to ask what a device is, so other devices are never opened for real.
                    using (SafeFileHandle query = CreateFile(path, 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
                    {
                        if (query.IsInvalid || !IsControl(query))
                        {
                            continue;
                        }
                    }

                    SafeFileHandle handle = CreateFile(path, GenericReadWrite, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                    if (!handle.IsInvalid)
                    {
                        return handle;
                    }

                    Logger.Log($"The virtual mouse is installed but couldn't be opened (error {Marshal.GetLastWin32Error()}).");
                    handle.Dispose();
                }
            }
            finally
            {
                _ = SetupDiDestroyDeviceInfoList(set);
            }

            return null;
        }

        private static bool IsControl(SafeFileHandle handle)
        {
            var id = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
            if (!HidD_GetAttributes(handle, ref id) || id.VendorID != VendorId || id.ProductID != ProductId || !HidD_GetPreparsedData(handle, out IntPtr data))
            {
                return false;
            }

            try
            {
                return HidP_GetCaps(data, out HIDP_CAPS caps) == HidpStatusSuccess && caps.UsagePage == ControlUsagePage && caps.Usage == ControlUsage
                    && caps.OutputReportByteLength == ControlReportSize;
            }
            finally
            {
                _ = HidD_FreePreparsedData(data);
            }
        }

        private static string PathOf(IntPtr set, ref SP_DEVICE_INTERFACE_DATA item)
        {
            _ = SetupDiGetDeviceInterfaceDetail(set, ref item, IntPtr.Zero, 0, out int size, IntPtr.Zero);
            if (size <= 0)
            {
                return null;
            }

            IntPtr detail = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6); // cbSize of the fixed part
                return SetupDiGetDeviceInterfaceDetail(set, ref item, detail, size, out _, IntPtr.Zero) ? Marshal.PtrToStringUni(detail + 4) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(detail);
            }
        }

        private const uint DigcfPresent = 0x02;
        private const uint DigcfDeviceInterface = 0x10;
        private const uint GenericReadWrite = 0xC0000000;
        private const uint ShareReadWrite = 0x03;
        private const uint OpenExisting = 3;
        private const int HidpStatusSuccess = 0x00110000;
        private const int ErrorFileNotFound = 2;
        private const int ErrorAccessDenied = 5;
        private const int ErrorInvalidHandle = 6;
        private const int ErrorDeviceNotConnected = 1167;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int Size;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetAttributes(SafeFileHandle device, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(IntPtr data);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr data, out HIDP_CAPS caps);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid classGuid, uint index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, IntPtr info);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool WriteFile(SafeFileHandle file, byte[] buffer, int count, out int written, IntPtr overlapped);
    }
}
