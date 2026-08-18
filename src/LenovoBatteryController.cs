using System;
using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace LenovoQuickControl
{
    internal enum ChargeMode
    {
        Normal,
        Quick,
        Storage
    }

    internal sealed class LaptopBatterySnapshot
    {
        internal int Percentage;
        internal string Mode;
        internal string ChargeStatus;
        internal int? CycleCount;
        internal bool PluggedIn;
        internal bool IsCharging;
        internal bool SupportsNormal;
        internal bool SupportsQuick;
        internal bool SupportsStorage;
        internal bool FirmwareControlSupported;
        internal string ControlStatus;
    }

    // Minimal interoperability layer for Lenovo's installed Energy Management ACPI driver.
    // No Lenovo application binaries are bundled or loaded by this program.
    internal sealed class LenovoBatteryController
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint ShareRead = 0x00000001;
        private const uint ShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private const uint FileAttributeNormal = 0x80;
        private const uint EnergyControlCode = 0x831020F8;
        private const byte QueryCommand = 0xFF;
        private const byte ConservationOnCommand = 3;
        private const byte ConservationOffCommand = 5;
        private const byte RapidOnCommand = 7;
        private const byte RapidOffCommand = 8;
        private const uint RapidModeFlag = 0x4;
        private const uint ConservationModeFlag = 0x20;
        private const uint RapidSupportFlag = 1u << 17;

        private readonly object _gate = new object();
        private readonly bool _firmwareCommandsAllowed;

        internal LenovoBatteryController(bool? firmwareCommandsAllowed = null)
        {
            _firmwareCommandsAllowed = firmwareCommandsAllowed ??
                SystemModelReader.SupportsVerifiedLegacyFirmwareControls();
        }

        internal LaptopBatterySnapshot Read()
        {
            lock (_gate)
            {
                LaptopBatterySnapshot snapshot = ReadWindowsBattery();
                if (!_firmwareCommandsAllowed)
                {
                    snapshot.ControlStatus = "Charging controls need a verified adapter for this Lenovo model";
                    return snapshot;
                }

                try
                {
                    uint flags = QueryFlags();
                    snapshot.Mode = ModeFromFlags(flags).ToString();
                    snapshot.SupportsNormal = true;
                    snapshot.SupportsStorage = true;
                    snapshot.SupportsQuick = (flags & RapidSupportFlag) != 0;
                    snapshot.FirmwareControlSupported = true;
                    snapshot.ControlStatus = "Verified Lenovo Energy Management adapter";
                }
                catch (Exception exception)
                {
                    snapshot.ControlStatus = "Charging controls unavailable: " + FriendlyError(exception);
                }
                return snapshot;
            }
        }

        internal string SetMode(ChargeMode mode)
        {
            lock (_gate)
            {
                if (!_firmwareCommandsAllowed)
                    throw new NotSupportedException(
                        "Charging commands are disabled because this Lenovo model has no verified firmware adapter.");
                uint initial = QueryFlags();
                if (mode == ChargeMode.Quick)
                {
                    if ((initial & RapidSupportFlag) == 0)
                        throw new NotSupportedException("Rapid Charge is not reported as supported by this Lenovo firmware.");
                    SendCommand(RapidOnCommand);
                    if ((initial & ConservationModeFlag) != 0) SendCommand(ConservationOffCommand);
                }
                else if (mode == ChargeMode.Storage)
                {
                    SendCommand(ConservationOnCommand);
                    if ((initial & RapidModeFlag) != 0) SendCommand(RapidOffCommand);
                }
                else
                {
                    if ((initial & ConservationModeFlag) != 0) SendCommand(ConservationOffCommand);
                    if ((initial & RapidModeFlag) != 0) SendCommand(RapidOffCommand);
                }

                for (int attempt = 0; attempt < 10; attempt++)
                {
                    Thread.Sleep(50);
                    ChargeMode confirmed = ModeFromFlags(QueryFlags());
                    if (confirmed == mode) return confirmed.ToString();
                }
                throw new InvalidOperationException("The Lenovo firmware did not confirm the requested charging mode.");
            }
        }

        private static ChargeMode ModeFromFlags(uint flags)
        {
            if ((flags & ConservationModeFlag) != 0) return ChargeMode.Storage;
            if ((flags & RapidModeFlag) != 0) return ChargeMode.Quick;
            return ChargeMode.Normal;
        }

        private static LaptopBatterySnapshot ReadWindowsBattery()
        {
            LaptopBatterySnapshot snapshot = new LaptopBatterySnapshot();
            snapshot.Mode = string.Empty;
            snapshot.Percentage = SystemBatteryPercentage();
            snapshot.ChargeStatus = SystemChargeStatus(snapshot.Percentage);
            snapshot.PluggedIn = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
            snapshot.IsCharging = (SystemInformation.PowerStatus.BatteryChargeStatus &
                BatteryChargeStatus.Charging) != 0;
            snapshot.CycleCount = ReadCycleCount();
            snapshot.ControlStatus = "Charging controls unavailable";
            return snapshot;
        }

        private static string FriendlyError(Exception exception)
        {
            while (exception.InnerException != null) exception = exception.InnerException;
            return exception.Message.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static uint QueryFlags()
        {
            return ExecuteDriverCommand(QueryCommand);
        }

        private static void SendCommand(byte command)
        {
            ExecuteDriverCommand(command);
        }

        private static uint ExecuteDriverCommand(byte command)
        {
            using (SafeFileHandle handle = CreateFile(
                @"\\.\EnergyDrv", GenericRead | GenericWrite, ShareRead | ShareWrite,
                IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero))
            {
                if (handle.IsInvalid)
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "The Lenovo Energy Management driver is unavailable. Install the Lenovo ACPI/Power Management driver first.");

                byte[] input = { command };
                uint output;
                uint returned;
                if (!DeviceIoControl(handle, EnergyControlCode, input, 1, out output, 4, out returned, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "The Lenovo Energy Management driver rejected the request.");
                if (command == QueryCommand && returned < 4)
                    throw new InvalidOperationException("The Lenovo Energy Management driver returned an incomplete response.");
                return output;
            }
        }

        private static int SystemBatteryPercentage()
        {
            float value = SystemInformation.PowerStatus.BatteryLifePercent;
            if (value < 0) return 0;
            return Math.Max(0, Math.Min(100, (int)Math.Round(value * 100f)));
        }

        private static string SystemChargeStatus(int percentage)
        {
            PowerStatus status = SystemInformation.PowerStatus;
            if ((status.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0) return "Charging";
            if (status.PowerLineStatus == PowerLineStatus.Offline) return "On battery";
            if (status.PowerLineStatus == PowerLineStatus.Online && percentage >= 99) return "Fully charged";
            if (status.PowerLineStatus == PowerLineStatus.Online) return "Plugged in, not charging";
            return "Battery status unavailable";
        }

        private static int? ReadCycleCount()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\wmi");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope,
                    new ObjectQuery("SELECT CycleCount FROM BatteryCycleCount")))
                using (ManagementObjectCollection values = searcher.Get())
                {
                    foreach (ManagementObject value in values)
                    {
                        object cycles = value["CycleCount"];
                        if (cycles != null) return Convert.ToInt32(cycles);
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(
            string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
            uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle device, uint controlCode, byte[] inputBuffer, uint inputBufferSize,
            out uint outputBuffer, uint outputBufferSize, out uint bytesReturned, IntPtr overlapped);
    }
}
