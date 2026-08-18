using System;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace LenovoQuickControl
{
    internal sealed class CameraSnapshot
    {
        internal string Name;
        internal string DeviceId;
        internal bool Enabled;
    }

    internal sealed class CameraController
    {
        private const uint DeviceNodeStarted = 0x00000008;
        private const uint ConfigFlagDisabled = 0x00000001;
        private const uint DisablePersist = 0x00000001;
        private const uint ProblemDisabled = 22;
        private const int PrivacyRefreshMilliseconds = 1000;
        private string _knownDeviceId;
        private string _knownName;
        private bool _privacyKnown;
        private bool _privacyBlocked;
        private int _privacyReadTick;

        internal CameraSnapshot Read()
        {
            return ReadCore(true);
        }

        private CameraSnapshot ReadCore(bool forcePrivacy)
        {
            CameraSnapshot best = null;
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT Name,DeviceID,ConfigManagerErrorCode,PNPClass FROM Win32_PnPEntity WHERE PNPClass='Image' OR PNPClass='Camera'"))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject item in results)
                {
                    string name = Convert.ToString(item["Name"]);
                    string id = Convert.ToString(item["DeviceID"]);
                    if (string.IsNullOrEmpty(id) || !id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.IndexOf("DeskJet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Scanner", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    int error = item["ConfigManagerErrorCode"] == null ? 0 : Convert.ToInt32(item["ConfigManagerErrorCode"]);
                    bool enabled = error != ProblemDisabled;
                    uint deviceNode;
                    if (CM_Locate_DevNode(out deviceNode, id, 0) == 0)
                    {
                        uint status;
                        uint problem;
                        if (CM_Get_DevNode_Status(out status, out problem, deviceNode, 0) == 0)
                            enabled = (status & DeviceNodeStarted) != 0 && problem != ProblemDisabled;
                    }

                    CameraSnapshot candidate = new CameraSnapshot { Name = name, DeviceId = id, Enabled = enabled };
                    if (best == null || name.IndexOf("EasyCamera", StringComparison.OrdinalIgnoreCase) >= 0)
                        best = candidate;
                }
            }

            if (best != null)
            {
                _knownDeviceId = best.DeviceId;
                _knownName = best.Name;
                ApplyPrivacyState(best, forcePrivacy);
                return best;
            }

            if (!string.IsNullOrEmpty(_knownDeviceId))
            {
                uint deviceNode;
                if (CM_Locate_DevNode(out deviceNode, _knownDeviceId, 0) == 0)
                {
                    uint status;
                    uint problem;
                    if (CM_Get_DevNode_Status(out status, out problem, deviceNode, 0) == 0)
                    {
                        CameraSnapshot known = new CameraSnapshot
                        {
                            Name = _knownName,
                            DeviceId = _knownDeviceId,
                            Enabled = (status & DeviceNodeStarted) != 0 && problem != ProblemDisabled
                        };
                        ApplyPrivacyState(known, forcePrivacy);
                        return known;
                    }
                }
            }
            return null;
        }

        internal CameraSnapshot ReadFast()
        {
            string deviceId = _knownDeviceId;
            if (string.IsNullOrEmpty(deviceId)) return Read();

            uint deviceNode;
            if (CM_Locate_DevNode(out deviceNode, deviceId, 0) != 0) return Read();

            uint status;
            uint problem;
            if (CM_Get_DevNode_Status(out status, out problem, deviceNode, 0) != 0) return Read();

            CameraSnapshot snapshot = new CameraSnapshot
            {
                Name = _knownName,
                DeviceId = deviceId,
                Enabled = (status & DeviceNodeStarted) != 0 && problem != ProblemDisabled
            };
            ApplyPrivacyState(snapshot, false);
            return snapshot;
        }

        internal CameraSnapshot SetEnabled(bool enabled)
        {
            CameraSnapshot camera = Read();
            if (camera == null) throw new InvalidOperationException("No built-in camera was found.");

            uint deviceNode;
            int locateResult = CM_Locate_DevNode(out deviceNode, camera.DeviceId, 0);
            if (locateResult != 0)
                throw new InvalidOperationException("Windows could not locate the camera device (CM " + locateResult + ").");

            bool deviceStarted = IsDeviceStarted(deviceNode);
            if (enabled && !deviceStarted)
            {
                ClearStalePendingDisable(camera);
                int enableResult = CM_Enable_DevNode(deviceNode, 0);
                if (enableResult != 0) RunPnPUtil(camera.DeviceId, true);
                WaitForDeviceStarted(camera.DeviceId, true);
                deviceStarted = true;
            }

            if (deviceStarted && CameraPrivacyController.TrySet(!enabled))
            {
                SetCachedPrivacy(!enabled);
            }
            else if (!enabled)
            {
                if (!deviceStarted) return Read();
                int disableResult = CM_Disable_DevNode(deviceNode, DisablePersist);
                if (disableResult != 0) RunPnPUtil(camera.DeviceId, false);
            }

            for (int attempt = 0; attempt < 15; attempt++)
            {
                System.Threading.Thread.Sleep(250);
                CameraSnapshot readback = Read();
                if (readback != null && readback.Enabled == enabled) return readback;
            }

            throw new InvalidOperationException(enabled
                ? "Windows did not confirm that the camera device was enabled."
                : "Windows did not confirm that the camera device was disabled.");
        }

        private static void ClearStalePendingDisable(CameraSnapshot camera)
        {
            try
            {
                string path = @"SYSTEM\CurrentControlSet\Enum\" + camera.DeviceId;
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path, true))
                {
                    if (key == null) return;
                    object raw = key.GetValue("ConfigFlags");
                    if (raw == null) return;
                    uint flags = Convert.ToUInt32(raw);
                    if ((flags & ConfigFlagDisabled) != 0)
                        key.SetValue("ConfigFlags", (int)(flags & ~ConfigFlagDisabled), RegistryValueKind.DWord);
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }

        private void ApplyPrivacyState(CameraSnapshot snapshot, bool force)
        {
            if (!snapshot.Enabled) return;

            int now = Environment.TickCount;
            int elapsed = unchecked(now - _privacyReadTick);
            bool shouldRead = force || !_privacyKnown || elapsed < 0 || elapsed >= PrivacyRefreshMilliseconds;
            bool blocked;
            if (shouldRead && CameraPrivacyController.TryRead(out blocked))
                SetCachedPrivacy(blocked);

            if (_privacyKnown) snapshot.Enabled = !_privacyBlocked;
        }

        private void SetCachedPrivacy(bool blocked)
        {
            _privacyKnown = true;
            _privacyBlocked = blocked;
            _privacyReadTick = Environment.TickCount;
        }

        private static bool IsDeviceStarted(uint deviceNode)
        {
            uint status;
            uint problem;
            return CM_Get_DevNode_Status(out status, out problem, deviceNode, 0) == 0 &&
                (status & DeviceNodeStarted) != 0 && problem != ProblemDisabled;
        }

        private static void WaitForDeviceStarted(string deviceId, bool expected)
        {
            for (int attempt = 0; attempt < 15; attempt++)
            {
                System.Threading.Thread.Sleep(200);
                uint deviceNode;
                if (CM_Locate_DevNode(out deviceNode, deviceId, 0) == 0 &&
                    IsDeviceStarted(deviceNode) == expected) return;
            }
            throw new InvalidOperationException(expected
                ? "Windows did not start the camera device."
                : "Windows did not stop the camera device.");
        }

        private static void RunPnPUtil(string deviceId, bool enabled)
        {
            string pnputil = Environment.ExpandEnvironmentVariables("%WINDIR%\\System32\\pnputil.exe");
            string operation = enabled ? "/enable-device" : "/disable-device";
            ProcessStartInfo info = new ProcessStartInfo
            {
                FileName = pnputil,
                Arguments = operation + " \"" + deviceId.Replace("\"", "") + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (Process process = Process.Start(info))
            {
                if (process == null) throw new InvalidOperationException("Windows could not start its device-control tool.");
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(20000))
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("Windows took too long to change the camera state.");
                }
                string combined = (output + " " + error).Trim();
                if (process.ExitCode != 0 || combined.IndexOf("Failed to", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException("Windows could not change the camera state. " + combined);
            }
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNode(out uint deviceNode, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint deviceNode, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Disable_DevNode(uint deviceNode, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Enable_DevNode(uint deviceNode, uint flags);
    }
}
