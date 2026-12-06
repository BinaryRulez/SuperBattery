using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SuperBattery.Core;
using SuperBattery.Util;

namespace SuperBattery.Power
{
    /// <summary>One reading of the laptop's batteries (several batteries are added up).</summary>
    internal sealed class Battery
    {
        public int Percent;
        public bool OnAC;
        public bool Charging;
        public int? WindowsMinutesLeft;   // Windows estimate (GetSystemPowerStatus)
        public double? RateMw;            // power in mW: negative = discharging, positive = charging
        public double? VoltageMv;
        public double? RemainingMwh;      // energy left
        public double? FullMwh;           // current full-charge capacity
        public double? DesignMwh;         // original capacity
        public int? Cycles;
        public DateTime? Manufactured;

        /// <summary>Power in watts (positive), from the instantaneous rate.</summary>
        public double? InstantWatts => RateMw.HasValue && RateMw.Value != 0 ? Math.Abs(RateMw.Value) / 1000 : (double?)null;

        /// <summary>Reads the batteries. Null when the PC has no battery (desktop, virtual machine).</summary>
        public static Battery Read()
        {
            if (!GetSystemPowerStatus(out var ps)) return null;
            // BatteryFlag 128 = no system battery, 255 = unknown status
            if ((ps.BatteryFlag & 128) != 0 || ps.BatteryFlag == 255) return null;

            var b = new Battery
            {
                Percent = ps.BatteryLifePercent <= 100 ? ps.BatteryLifePercent : 0,
                OnAC = ps.ACLineStatus == 1,
                Charging = (ps.BatteryFlag & 8) != 0,
            };
            if (!b.OnAC && ps.BatteryLifeTime > 0 && ps.BatteryLifeTime != uint.MaxValue)
                b.WindowsMinutesLeft = (int)(ps.BatteryLifeTime / 60);

            try { ReadDrivers(b); }
            catch (Exception ex) { Log.Error("Battery driver", ex); }
            return b;
        }

        // ------------------------------------------------------------------ battery driver (IOCTL_BATTERY_*)
        private static void ReadDrivers(Battery b)
        {
            double remaining = 0, full = 0, design = 0, rate = 0, voltage = 0;
            int cycles = 0, found = 0;
            bool rateKnown = true, capacityKnown = true, designKnown = true;
            DateTime? made = null;

            foreach (var path in BatteryDevicePaths())
            {
                using (var h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero))
                {
                    if (h.IsInvalid) continue;

                    uint wait = 0, tag;
                    if (!DeviceIoControl(h, IOCTL_BATTERY_QUERY_TAG, ref wait, 4, out tag, 4, out _, IntPtr.Zero) || tag == 0) continue;

                    var q = new BATTERY_QUERY_INFORMATION { BatteryTag = tag, InformationLevel = BatteryInformation };
                    if (!DeviceIoControl(h, IOCTL_BATTERY_QUERY_INFORMATION, ref q, Marshal.SizeOf(q), out BATTERY_INFORMATION info, Marshal.SizeOf(typeof(BATTERY_INFORMATION)), out _, IntPtr.Zero))
                        continue;
                    // Only system batteries, and only when capacities are in mWh (not relative units).
                    if ((info.Capabilities & BATTERY_SYSTEM_BATTERY) == 0) continue;
                    var relative = (info.Capabilities & BATTERY_CAPACITY_RELATIVE) != 0;

                    var ws = new BATTERY_WAIT_STATUS { BatteryTag = tag };
                    if (!DeviceIoControl(h, IOCTL_BATTERY_QUERY_STATUS, ref ws, Marshal.SizeOf(ws), out BATTERY_STATUS st, Marshal.SizeOf(typeof(BATTERY_STATUS)), out _, IntPtr.Zero))
                        continue;
                    found++;

                    if (relative || st.Capacity == BATTERY_UNKNOWN_CAPACITY || info.FullChargedCapacity == 0) capacityKnown = false;
                    else { remaining += st.Capacity; full += info.FullChargedCapacity; }
                    if (relative || info.DesignedCapacity == 0) designKnown = false;
                    else design += info.DesignedCapacity;
                    if (st.Rate == BATTERY_UNKNOWN_RATE || relative) rateKnown = false;
                    else rate += st.Rate;
                    if (st.Voltage != BATTERY_UNKNOWN_VOLTAGE && st.Voltage > 0) voltage = Math.Max(voltage, st.Voltage);
                    cycles = Math.Max(cycles, (int)info.CycleCount);

                    q.InformationLevel = BatteryManufactureDate;
                    if (made == null && DeviceIoControl(h, IOCTL_BATTERY_QUERY_INFORMATION, ref q, Marshal.SizeOf(q), out BATTERY_MANUFACTURE_DATE md, Marshal.SizeOf(typeof(BATTERY_MANUFACTURE_DATE)), out _, IntPtr.Zero))
                        made = Estimates.ManufactureDate(md.Year, md.Month, md.Day, DateTime.Today);
                }
            }

            if (found == 0) return;
            if (capacityKnown && full > 0) { b.RemainingMwh = remaining; b.FullMwh = full; }
            if (designKnown && design > 0) b.DesignMwh = design;
            if (rateKnown) b.RateMw = rate;
            if (voltage > 0) b.VoltageMv = voltage;
            if (cycles > 0) b.Cycles = cycles;
            b.Manufactured = made;
            if (b.OnAC && rateKnown && rate > 0) b.Charging = true;
        }

        /// <summary>Device paths of the batteries (GUID_DEVCLASS_BATTERY interfaces).</summary>
        private static List<string> BatteryDevicePaths()
        {
            var list = new List<string>();
            var guid = GUID_DEVCLASS_BATTERY;
            var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == INVALID_HANDLE_VALUE) throw new Win32Exception();
            try
            {
                for (uint i = 0; i < 8; i++)
                {
                    var did = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did)) break;   // ERROR_NO_MORE_ITEMS

                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out var size, IntPtr.Zero);
                    if (size == 0) continue;
                    var buf = Marshal.AllocHGlobal((int)size);
                    try
                    {
                        // SP_DEVICE_INTERFACE_DETAIL_DATA_W: DWORD cbSize then WCHAR DevicePath[]; cbSize is 8 on 64-bit, 6 on 32-bit.
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref did, buf, size, out _, IntPtr.Zero))
                        {
                            var path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                            if (!string.IsNullOrEmpty(path)) list.Add(path);
                        }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        // ------------------------------------------------------------------ native
        private static readonly Guid GUID_DEVCLASS_BATTERY = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);
        private const uint DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
        private const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3, FILE_ATTRIBUTE_NORMAL = 0x80;
        private const uint IOCTL_BATTERY_QUERY_TAG = 0x294040, IOCTL_BATTERY_QUERY_INFORMATION = 0x294044, IOCTL_BATTERY_QUERY_STATUS = 0x29404C;
        private const int BatteryInformation = 0, BatteryManufactureDate = 5;
        private const uint BATTERY_SYSTEM_BATTERY = 0x80000000, BATTERY_CAPACITY_RELATIVE = 0x40000000;
        private const uint BATTERY_UNKNOWN_CAPACITY = 0xFFFFFFFF, BATTERY_UNKNOWN_VOLTAGE = 0xFFFFFFFF;
        private const int BATTERY_UNKNOWN_RATE = unchecked((int)0x80000000);

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public uint BatteryLifeTime, BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_QUERY_INFORMATION
        {
            public uint BatteryTag;
            public int InformationLevel;
            public int AtRate;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_INFORMATION
        {
            public uint Capabilities;
            public byte Technology, Reserved1, Reserved2, Reserved3;
            public uint Chemistry;
            public uint DesignedCapacity, FullChargedCapacity, DefaultAlert1, DefaultAlert2, CriticalBias, CycleCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_WAIT_STATUS
        {
            public uint BatteryTag, Timeout, PowerState, LowCapacity, HighCapacity;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_STATUS
        {
            public uint PowerState, Capacity, Voltage;
            public int Rate;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_MANUFACTURE_DATE
        {
            public byte Day, Month;
            public ushort Year;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint detailSize, out uint requiredSize, IntPtr devInfo);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref uint inBuf, int inSize, out uint outBuf, int outSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref BATTERY_QUERY_INFORMATION inBuf, int inSize, out BATTERY_INFORMATION outBuf, int outSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref BATTERY_QUERY_INFORMATION inBuf, int inSize, out BATTERY_MANUFACTURE_DATE outBuf, int outSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref BATTERY_WAIT_STATUS inBuf, int inSize, out BATTERY_STATUS outBuf, int outSize, out int returned, IntPtr overlapped);
    }
}
