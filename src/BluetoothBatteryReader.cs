using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LenovoQuickControl
{
    internal sealed class BluetoothBatteryDevice
    {
        internal string Name;
        internal int? BatteryLevel;
        internal bool Connected;
    }

    internal sealed class BluetoothBatteryReader
    {
        private static readonly DEVPROPKEY BatteryLevelKey = new DEVPROPKEY(
            new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);

        internal IList<BluetoothBatteryDevice> Read()
        {
            Dictionary<ulong, string> connectedClassicDevices = ReadConnectedClassicDevices();
            Dictionary<ulong, BluetoothBatteryDevice> devices = new Dictionary<ulong, BluetoothBatteryDevice>();
            foreach (KeyValuePair<ulong, string> connectedDevice in connectedClassicDevices)
            {
                devices[connectedDevice.Key] = new BluetoothBatteryDevice
                {
                    Name = CleanName(connectedDevice.Value),
                    BatteryLevel = null,
                    Connected = true
                };
            }

            Dictionary<ulong, bool> bleConnectionCache = new Dictionary<ulong, bool>();
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT Name,DeviceID FROM Win32_PnPEntity WHERE " +
                "PNPClass='Bluetooth' OR PNPClass='System' OR PNPClass='HIDClass' OR " +
                "PNPClass='AudioEndpoint' OR PNPClass='Keyboard' OR PNPClass='Mouse'"))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject item in results)
                {
                    string name = Convert.ToString(item["Name"]);
                    string id = Convert.ToString(item["DeviceID"]);
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(id)) continue;
                    if (!IsBluetoothInstance(id)) continue;
                    ulong address;
                    if (!TryExtractAddress(id, out address)) continue;
                    if (!IsActuallyConnected(id, address, connectedClassicDevices, bleConnectionCache)) continue;

                    byte battery;
                    int? batteryLevel = TryGetByte(id, BatteryLevelKey, out battery) && battery <= 100
                        ? (int?)battery
                        : null;
                    string cleanName = CleanName(name);

                    BluetoothBatteryDevice existing;
                    if (!devices.TryGetValue(address, out existing))
                    {
                        devices[address] = new BluetoothBatteryDevice
                        {
                            Name = cleanName,
                            BatteryLevel = batteryLevel,
                            Connected = true
                        };
                    }
                    else
                    {
                        if (batteryLevel.HasValue) existing.BatteryLevel = batteryLevel;
                        if (!connectedClassicDevices.ContainsKey(address) &&
                            IsBetterDeviceName(cleanName, existing.Name)) existing.Name = cleanName;
                    }
                }
            }
            List<BluetoothBatteryDevice> list = new List<BluetoothBatteryDevice>(devices.Values);
            list.Sort(delegate(BluetoothBatteryDevice a, BluetoothBatteryDevice b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        private static bool IsActuallyConnected(
            string instanceId,
            ulong address,
            Dictionary<ulong, string> connectedClassicDevices,
            Dictionary<ulong, bool> bleConnectionCache)
        {
            if (instanceId.StartsWith("BTHLE\\", StringComparison.OrdinalIgnoreCase))
            {
                bool connected;
                if (!bleConnectionCache.TryGetValue(address, out connected))
                {
                    connected = IsBleConnected(address);
                    bleConnectionCache[address] = connected;
                }
                return connected;
            }
            return connectedClassicDevices.ContainsKey(address);
        }

        private static bool TryExtractAddress(string instanceId, out ulong address)
        {
            address = 0;
            string value = null;
            string[] prefixes = { "BTHLE\\DEV_", "BTHENUM\\DEV_" };
            foreach (string prefix in prefixes)
            {
                if (instanceId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && instanceId.Length >= prefix.Length + 12)
                {
                    value = instanceId.Substring(prefix.Length, 12);
                    break;
                }
            }
            if (value == null)
            {
                int marker = instanceId.LastIndexOf("&0&", StringComparison.OrdinalIgnoreCase);
                if (marker >= 0 && instanceId.Length >= marker + 15)
                    value = instanceId.Substring(marker + 3, 12);
            }
            return value != null && ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
        }

        private static bool IsBleConnected(ulong address)
        {
            object device = null;
            try
            {
                Type deviceType = Type.GetType(
                    "Windows.Devices.Bluetooth.BluetoothLEDevice, Windows, ContentType=WindowsRuntime", true);
                MethodInfo fromAddress = deviceType.GetMethod("FromBluetoothAddressAsync", new[] { typeof(ulong) });
                object operation = fromAddress.Invoke(null, new object[] { address });
                Type extensionType = Type.GetType(
                    "System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true);
                MethodInfo asTask = null;
                foreach (MethodInfo method in extensionType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (method.Name != "AsTask" || !method.IsGenericMethodDefinition) continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length == 1 && parameters[0].ParameterType.Name.StartsWith("IAsyncOperation`1", StringComparison.Ordinal))
                    {
                        asTask = method;
                        break;
                    }
                }
                if (asTask == null) return false;
                Task task = (Task)asTask.MakeGenericMethod(deviceType).Invoke(null, new[] { operation });
                if (!task.Wait(5000)) return false;
                device = task.GetType().GetProperty("Result").GetValue(task, null);
                if (device == null) return false;
                object status = deviceType.GetProperty("ConnectionStatus").GetValue(device, null);
                return string.Equals(Convert.ToString(status), "Connected", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
            finally
            {
                IDisposable disposable = device as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private static Dictionary<ulong, string> ReadConnectedClassicDevices()
        {
            Dictionary<ulong, string> devices = new Dictionary<ulong, string>();
            BluetoothDeviceSearch search = new BluetoothDeviceSearch
            {
                Size = Marshal.SizeOf(typeof(BluetoothDeviceSearch)),
                ReturnConnected = true
            };
            BluetoothDeviceInfo device = new BluetoothDeviceInfo { Size = Marshal.SizeOf(typeof(BluetoothDeviceInfo)) };
            IntPtr find = BluetoothFindFirstDevice(ref search, ref device);
            if (find == IntPtr.Zero) return devices;
            try
            {
                do
                {
                    if (device.Connected && !string.IsNullOrWhiteSpace(device.Name))
                        devices[device.Address] = device.Name;
                    device.Size = Marshal.SizeOf(typeof(BluetoothDeviceInfo));
                }
                while (BluetoothFindNextDevice(find, ref device));
            }
            finally
            {
                BluetoothFindDeviceClose(find);
            }
            return devices;
        }

        private static bool IsBluetoothInstance(string instanceId)
        {
            return instanceId.StartsWith("BTHLE\\", StringComparison.OrdinalIgnoreCase) ||
                instanceId.StartsWith("BTHENUM\\", StringComparison.OrdinalIgnoreCase) ||
                instanceId.StartsWith("BTH\\", StringComparison.OrdinalIgnoreCase);
        }

        private static string CleanName(string value)
        {
            string[] suffixes = { " Hands-Free AG Audio", " Hands-Free AG", " Avrcp Transport", " Stereo" };
            foreach (string suffix in suffixes)
            {
                if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    value = value.Substring(0, value.Length - suffix.Length);
            }
            return value.Trim();
        }

        private static bool IsBetterDeviceName(string candidate, string current)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return false;
            if (string.IsNullOrWhiteSpace(current)) return true;
            return DeviceNameScore(candidate) > DeviceNameScore(current);
        }

        private static int DeviceNameScore(string value)
        {
            int score = Math.Min(value.Length, 40);
            if (value.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0) score -= 25;
            if (value.IndexOf("Transport", StringComparison.OrdinalIgnoreCase) >= 0) score -= 25;
            if (value.StartsWith("LE-", StringComparison.OrdinalIgnoreCase)) score -= 5;
            return score;
        }

        private static bool TryGetByte(string instanceId, DEVPROPKEY key, out byte value)
        {
            value = 0;
            uint devInst;
            if (CM_Locate_DevNodeW(out devInst, instanceId, 0) != 0) return false;
            uint propertyType;
            uint size = 8;
            byte[] buffer = new byte[size];
            int result = CM_Get_DevNode_PropertyW(devInst, ref key, out propertyType, buffer, ref size, 0);
            if (result != 0 || size == 0) return false;
            value = buffer[0];
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            internal Guid FormatId;
            internal uint PropertyId;
            internal DEVPROPKEY(Guid formatId, uint propertyId)
            {
                FormatId = formatId;
                PropertyId = propertyId;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BluetoothDeviceSearch
        {
            internal int Size;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] internal bool IssueInquiry;
            internal byte TimeoutMultiplier;
            internal IntPtr Radio;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BluetoothDeviceInfo
        {
            internal int Size;
            internal ulong Address;
            internal uint ClassOfDevice;
            [MarshalAs(UnmanagedType.Bool)] internal bool Connected;
            [MarshalAs(UnmanagedType.Bool)] internal bool Remembered;
            [MarshalAs(UnmanagedType.Bool)] internal bool Authenticated;
            internal SystemTime LastSeen;
            internal SystemTime LastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] internal string Name;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemTime
        {
            internal ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_DevNode_PropertyW(
            uint devInst, ref DEVPROPKEY propertyKey, out uint propertyType,
            [Out] byte[] buffer, ref uint bufferLength, uint flags);

        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstDevice(
            ref BluetoothDeviceSearch search, ref BluetoothDeviceInfo device);

        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindNextDevice(IntPtr find, ref BluetoothDeviceInfo device);

        [DllImport("bthprops.cpl")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindDeviceClose(IntPtr find);
    }
}
