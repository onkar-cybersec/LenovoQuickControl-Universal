using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LenovoQuickControl
{
    internal sealed class HotkeyModeSnapshot
    {
        internal bool Supported;
        internal bool FunctionKeysPrimary;
        internal uint FirmwareFlags;
        internal string Detail;
    }

    // Uses the HALS/SALS interface exposed by Lenovo's installed ACPIVPC driver.
    // On the tested IdeaPad Flex 4-1580 firmware, HALS bit 10 / SALS ON means
    // the special functions printed on the keys are primary. SALS OFF makes
    // the standard F1-F12 functions primary. This is verified against the keys,
    // rather than inferred from the naming used by newer Lenovo models.
    internal sealed class HotkeyModeController
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint ShareRead = 0x00000001;
        private const uint ShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private const uint FileAttributeNormal = 0x80;
        private const uint HotkeyControlCode = 0x831020E8;
        private const byte QueryHalsCommand = 2;
        private const byte FnLockOnCommand = 0x0E;
        private const byte FnLockOffCommand = 0x0F;
        private const uint FnLockSupportedFlag = 1u << 9;
        private const uint FnLockStateFlag = 1u << 10;

        private readonly object _gate = new object();
        private readonly bool _firmwareCommandsAllowed;

        internal HotkeyModeController(bool? firmwareCommandsAllowed = null)
        {
            _firmwareCommandsAllowed = firmwareCommandsAllowed ??
                SystemModelReader.SupportsVerifiedLegacyFirmwareControls();
        }

        internal HotkeyModeSnapshot Read()
        {
            lock (_gate)
            {
                if (!_firmwareCommandsAllowed)
                    return Unsupported("No verified live Fn-key adapter for this Lenovo model");
                try
                {
                    uint flags = ExecuteDriverCommand(QueryHalsCommand);
                    return new HotkeyModeSnapshot
                    {
                        Supported = (flags & FnLockSupportedFlag) != 0,
                        FunctionKeysPrimary = (flags & FnLockStateFlag) == 0,
                        FirmwareFlags = flags,
                        Detail = (flags & FnLockSupportedFlag) != 0
                            ? "Verified Lenovo Energy Management adapter"
                            : "Fn-key switching is not reported by this firmware"
                    };
                }
                catch (Exception exception)
                {
                    return Unsupported("Fn-key control unavailable: " + FriendlyError(exception));
                }
            }
        }

        internal HotkeyModeSnapshot SetFunctionKeysPrimary(bool enabled)
        {
            lock (_gate)
            {
                if (!_firmwareCommandsAllowed)
                    throw new NotSupportedException(
                        "Fn-key commands are disabled because this Lenovo model has no verified live adapter.");
                HotkeyModeSnapshot initial = ReadUnlocked();
                if (!initial.Supported)
                    throw new NotSupportedException("Fn-lock is not reported as supported by this Lenovo firmware.");

                ExecuteDriverCommand(enabled ? FnLockOffCommand : FnLockOnCommand);
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    Thread.Sleep(50);
                    HotkeyModeSnapshot confirmed = ReadUnlocked();
                    if (confirmed.Supported && confirmed.FunctionKeysPrimary == enabled)
                        return confirmed;
                }

                throw new InvalidOperationException("The Lenovo firmware did not confirm the requested F-key mode.");
            }
        }

        private static HotkeyModeSnapshot ReadUnlocked()
        {
            uint flags = ExecuteDriverCommand(QueryHalsCommand);
            return new HotkeyModeSnapshot
            {
                Supported = (flags & FnLockSupportedFlag) != 0,
                FunctionKeysPrimary = (flags & FnLockStateFlag) == 0,
                FirmwareFlags = flags
            };
        }

        private static HotkeyModeSnapshot Unsupported(string detail)
        {
            return new HotkeyModeSnapshot { Supported = false, Detail = detail };
        }

        private static string FriendlyError(Exception exception)
        {
            while (exception.InnerException != null) exception = exception.InnerException;
            return exception.Message.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static uint ExecuteDriverCommand(byte command)
        {
            using (SafeFileHandle handle = CreateFile(
                @"\\.\EnergyDrv", GenericRead | GenericWrite, ShareRead | ShareWrite,
                IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero))
            {
                if (handle.IsInvalid)
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "The Lenovo ACPI Virtual Power Controller driver is unavailable.");

                byte[] input = { command };
                uint output;
                uint returned;
                if (!DeviceIoControl(handle, HotkeyControlCode, input, 1, out output, 4, out returned, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "The Lenovo firmware rejected the F-key mode request.");
                if (command == QueryHalsCommand && returned < 4)
                    throw new InvalidOperationException("The Lenovo firmware returned an incomplete F-key mode response.");
                return output;
            }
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
