using System;
using Microsoft.Win32;

namespace LenovoControl
{
    internal static class UserPreferences
    {
        private const string RegistryPath = @"Software\Quick Control Battery Gauge for Lenovo";
        private const string PreviousRegistryPath = @"Software\Battery Gauge for Lenovo";
        private const string LegacyRegistryPath = @"Software\Lenovo Control";
        private const string CameraEnabledValue = "CameraEnabled";

        internal static bool? ReadCameraEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath, false))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(CameraEnabledValue, null);
                        if (value != null) return Convert.ToInt32(value) != 0;
                    }
                }
                bool? previous = ReadAndMigrateCameraEnabled(PreviousRegistryPath);
                if (previous.HasValue) return previous;
                return ReadAndMigrateCameraEnabled(LegacyRegistryPath);
            }
            catch
            {
                return null;
            }
        }

        private static bool? ReadAndMigrateCameraEnabled(string path)
        {
            using (RegistryKey legacyKey = Registry.CurrentUser.OpenSubKey(path, false))
            {
                if (legacyKey == null) return null;
                object legacyValue = legacyKey.GetValue(CameraEnabledValue, null);
                if (legacyValue == null) return null;
                bool enabled = Convert.ToInt32(legacyValue) != 0;
                WriteCameraEnabled(enabled);
                return enabled;
            }
        }

        internal static void WriteCameraEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null) throw new InvalidOperationException("Windows could not save the camera preference.");
                key.SetValue(CameraEnabledValue, enabled ? 1 : 0, RegistryValueKind.DWord);
            }
        }
    }
}
