using System;
using System.Management;

namespace LenovoQuickControl
{
    internal sealed class LenovoSystemIdentity
    {
        internal string Manufacturer;
        internal string Model;
        internal string MachineType;
        internal string Family;
        internal bool IsLenovo;
    }

    internal static class SystemModelReader
    {
        private static readonly object Gate = new object();
        private static LenovoSystemIdentity _cachedIdentity;

        internal static string ReadDisplayName()
        {
            return ReadIdentity().Model;
        }

        internal static LenovoSystemIdentity ReadIdentity()
        {
            lock (Gate)
            {
                if (_cachedIdentity != null) return _cachedIdentity;

                string manufacturer = ReadFirst("Win32_ComputerSystem", "Manufacturer").Trim();
                string machineType = ReadFirst("Win32_ComputerSystem", "Model").Trim();
                string model = FirstUseful(
                    ReadFirst("Win32_ComputerSystemProduct", "Version"),
                    ReadFirst("Win32_BaseBoard", "Product"),
                    machineType,
                    ReadFirst("Win32_ComputerSystemProduct", "Name"));

                if (string.IsNullOrWhiteSpace(model)) model = "Windows PC";
                if (!string.IsNullOrWhiteSpace(manufacturer) &&
                    !model.StartsWith(manufacturer, StringComparison.OrdinalIgnoreCase))
                    model = manufacturer + " " + model.Trim();
                model = NormalizeLenovoFamilies(model.Trim());

                _cachedIdentity = new LenovoSystemIdentity
                {
                    Manufacturer = manufacturer,
                    Model = model,
                    MachineType = machineType,
                    Family = DetectFamily(model),
                    IsLenovo = manufacturer.IndexOf("Lenovo", StringComparison.OrdinalIgnoreCase) >= 0
                };
                return _cachedIdentity;
            }
        }

        internal static bool SupportsVerifiedLegacyFirmwareControls()
        {
            LenovoSystemIdentity identity = ReadIdentity();
            return identity.IsLenovo &&
                identity.MachineType.StartsWith("80VE", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool SupportsLegacyPrivacyHotkeys()
        {
            // Machine type 80VE is the Lenovo Flex 4-1580 used for the hardware
            // verification of this project. On this generation, Lenovo Utility
            // consumed ACPIVPC events for the printed microphone/camera keys.
            // Keep the listener deliberately narrow because event meanings differ
            // across ThinkPad and IdeaPad firmware generations.
            return SupportsVerifiedLegacyFirmwareControls();
        }

        private static string DetectFamily(string value)
        {
            string[] families = { "ThinkPad", "ThinkBook", "IdeaPad", "Yoga", "Legion" };
            foreach (string family in families)
            {
                if (value.IndexOf(family, StringComparison.OrdinalIgnoreCase) >= 0) return family;
            }
            return "Lenovo PC";
        }

        private static string NormalizeLenovoFamilies(string value)
        {
            string[] families = { "Lenovo", "IdeaPad", "ThinkPad", "ThinkBook", "Legion", "Yoga" };
            foreach (string family in families)
            {
                int start = 0;
                while ((start = value.IndexOf(family, start, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    value = value.Substring(0, start) + family + value.Substring(start + family.Length);
                    start += family.Length;
                }
            }
            return value;
        }

        private static string FirstUseful(params string[] candidates)
        {
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                string value = candidate.Trim();
                if (value.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase) ||
                    value.Equals("System Product Name", StringComparison.OrdinalIgnoreCase) ||
                    value.Equals("Default string", StringComparison.OrdinalIgnoreCase)) continue;
                return value;
            }
            return string.Empty;
        }

        private static string ReadFirst(string className, string propertyName)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT " + propertyName + " FROM " + className))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject result in results)
                    {
                        object value = result[propertyName];
                        if (value != null) return Convert.ToString(value) ?? string.Empty;
                    }
                }
            }
            catch { }
            return string.Empty;
        }
    }
}
