using System;
using Microsoft.Win32;

namespace LenovoQuickControl
{
    internal static class UserPreferences
    {
        private const string RegistryPath = @"Software\Lenovo Quick Control";
        private const string CameraEnabledValue = "CameraEnabled";

        internal static bool? ReadCameraEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath, false))
                {
                    if (key == null) return null;
                    object value = key.GetValue(CameraEnabledValue, null);
                    if (value == null) return null;
                    return Convert.ToInt32(value) != 0;
                }
            }
            catch
            {
                return null;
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
