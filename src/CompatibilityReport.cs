using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace LenovoControl
{
    internal static class CompatibilityReport
    {
        internal static string WriteToDesktop()
        {
            string directory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                directory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string path = Path.Combine(directory, "BatteryGaugeForLenovo-Compatibility.txt");
            File.WriteAllText(path, Build(), new UTF8Encoding(false));
            return path;
        }

        internal static string Build()
        {
            LenovoSystemIdentity identity = SystemModelReader.ReadIdentity();
            LaptopBatterySnapshot battery = new LenovoBatteryController().Read();
            HotkeyModeSnapshot hotkey = new HotkeyModeController().Read();
            StringBuilder report = new StringBuilder();

            report.AppendLine("Quick Control Battery Gauge compatibility report");
            report.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
            report.AppendLine("App version: " + Assembly.GetExecutingAssembly().GetName().Version);
            report.AppendLine("Windows: " + Environment.OSVersion.VersionString +
                (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)"));
            report.AppendLine();
            report.AppendLine("System");
            report.AppendLine("Manufacturer: " + Safe(identity.Manufacturer));
            report.AppendLine("Model: " + Safe(identity.Model));
            report.AppendLine("Machine type: " + Safe(identity.MachineType));
            report.AppendLine("Family: " + Safe(identity.Family));
            report.AppendLine("Lenovo detected: " + YesNo(identity.IsLenovo));
            report.AppendLine();
            report.AppendLine("Capabilities");
            report.AppendLine("Battery gauge: available (" + battery.Percentage + "%)");
            report.AppendLine("Verified charging adapter: " + YesNo(battery.FirmwareControlSupported));
            report.AppendLine("Charging adapter detail: " + Safe(battery.ControlStatus));
            report.AppendLine("Rapid mode: " + Available(battery.SupportsQuick));
            report.AppendLine("Conservation mode: " + Available(battery.SupportsStorage));
            report.AppendLine("Live Fn-key mode: " + Available(hotkey.Supported));
            report.AppendLine("Fn-key adapter detail: " + Safe(hotkey.Detail));
            report.AppendLine("Legacy privacy-key listener: " +
                Available(SystemModelReader.SupportsLegacyPrivacyHotkeys()));
            report.AppendLine("ThinkPad BIOS WMI: " + Available(HasWmiClass("Lenovo_BiosSetting")));
            report.AppendLine("ThinkPad FnKeyAsPrimary setting: " + Safe(ReadThinkPadFnSetting()));
            report.AppendLine("Lenovo power drivers: " + Safe(ReadLenovoPowerDrivers()));
            report.AppendLine();
            report.AppendLine("Windows devices");
            report.AppendLine("Camera: " + ReadCameraStatus());
            report.AppendLine("Microphone: " + ReadMicrophoneStatus());
            report.AppendLine("Connected Bluetooth device count: " + ReadBluetoothCount());
            report.AppendLine();
            report.AppendLine("Privacy");
            report.AppendLine("This report excludes serial numbers, Bluetooth device names, user names, and file paths.");
            return report.ToString();
        }

        private static bool HasWmiClass(string className)
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\wmi");
                scope.Connect();
                using (ManagementClass value = new ManagementClass(scope, new ManagementPath(className), null))
                    value.Get();
                return true;
            }
            catch { return false; }
        }

        private static string ReadThinkPadFnSetting()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\wmi");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope,
                    new ObjectQuery("SELECT CurrentSetting FROM Lenovo_BiosSetting")))
                using (ManagementObjectCollection values = searcher.Get())
                {
                    foreach (ManagementObject value in values)
                    {
                        string setting = Convert.ToString(value["CurrentSetting"]);
                        if (!string.IsNullOrWhiteSpace(setting) &&
                            setting.StartsWith("FnKeyAsPrimary,", StringComparison.OrdinalIgnoreCase))
                            return setting.Substring(setting.IndexOf(',') + 1).Trim();
                    }
                }
                return "not exposed";
            }
            catch { return "not exposed"; }
        }

        private static string ReadLenovoPowerDrivers()
        {
            try
            {
                List<string> drivers = new List<string>();
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name,State FROM Win32_SystemDriver WHERE " +
                    "Name='ACPIVPC' OR Name='EnergyDrv' OR Name='IBMPMDRV'"))
                using (ManagementObjectCollection values = searcher.Get())
                {
                    foreach (ManagementObject value in values)
                    {
                        string name = Convert.ToString(value["Name"]);
                        string state = Convert.ToString(value["State"]);
                        if (!string.IsNullOrWhiteSpace(name)) drivers.Add(name + " (" + state + ")");
                    }
                }
                return drivers.Count == 0 ? "none detected" : string.Join(", ", drivers.ToArray());
            }
            catch { return "query unavailable"; }
        }

        private static string ReadCameraStatus()
        {
            try
            {
                CameraSnapshot camera = new CameraController().Read();
                return camera == null ? "not detected" : "available (" + (camera.Enabled ? "ON" : "OFF") + ")";
            }
            catch (Exception exception) { return "query failed: " + FriendlyError(exception); }
        }

        private static string ReadMicrophoneStatus()
        {
            try { return "available (" + (new AudioController().IsMuted() ? "muted" : "ON") + ")"; }
            catch (Exception exception) { return "query failed: " + FriendlyError(exception); }
        }

        private static string ReadBluetoothCount()
        {
            try { return new BluetoothBatteryReader().Read().Count.ToString(CultureInfo.InvariantCulture); }
            catch (Exception exception) { return "query failed: " + FriendlyError(exception); }
        }

        private static string FriendlyError(Exception exception)
        {
            while (exception.InnerException != null) exception = exception.InnerException;
            return exception.Message.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static string Safe(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "unknown" : value.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static string YesNo(bool value) { return value ? "yes" : "no"; }
        private static string Available(bool value) { return value ? "available" : "unavailable"; }
    }
}
