using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Quick Control Battery Gauge for Lenovo")]
[assembly: AssemblyProduct("Quick Control Battery Gauge for Lenovo")]
[assembly: AssemblyCompany("Onkar")]
[assembly: AssemblyCopyright("Copyright © 2026 Onkar and contributors")]
[assembly: AssemblyVersion("1.2.3.0")]
[assembly: AssemblyFileVersion("1.2.3.0")]

namespace LenovoControl
{
    internal static class Program
    {
        private static Mutex _singleInstance;

        [STAThread]
        private static void Main(string[] args)
        {
            if (TryRunPrivilegedCommand(args)) return;

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--compatibility-report", StringComparison.OrdinalIgnoreCase);
            }))
            {
                try
                {
                    CompatibilityReport.WriteToDesktop();
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 22;
                }
                return;
            }

            bool isolatedTestInstance = args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--test-instance", StringComparison.OrdinalIgnoreCase);
            });
            bool created;
            _singleInstance = new Mutex(true,
                isolatedTestInstance ? "Local\\BatteryGaugeForLenovo.Test" : "Local\\BatteryGaugeForLenovo",
                out created);
            if (!created)
            {
                NativeWindowMessenger.ShowExistingInstance();
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--self-test", StringComparison.OrdinalIgnoreCase);
            }))
            {
                try
                {
                    LenovoSystemIdentity identity = SystemModelReader.ReadIdentity();
                    if (!identity.IsLenovo)
                        throw new NotSupportedException("Quick Control Battery Gauge requires a Lenovo computer.");
                    LenovoBatteryController battery = new LenovoBatteryController();
                    LaptopBatterySnapshot snapshot = battery.Read();
                    if (snapshot.Percentage < 0 || snapshot.Percentage > 100)
                        throw new InvalidOperationException("Windows returned an invalid battery percentage.");
                    new HotkeyModeController().Read();
                    try { new CameraController().Read(); } catch { }
                    try { new BluetoothBatteryReader().Read(); } catch { }
                    try { new AudioController().IsMuted(); } catch { }
                    Environment.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    try
                    {
                        string logDirectory = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "Quick Control Battery Gauge for Lenovo", "Logs");
                        Directory.CreateDirectory(logDirectory);
                        File.WriteAllText(Path.Combine(logDirectory, "self-test.log"),
                            ex.GetType().FullName + ": " + ex.Message);
                    }
                    catch { }
                    Environment.ExitCode = 10;
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-generic-fallback", StringComparison.OrdinalIgnoreCase);
            }))
            {
                try
                {
                    LaptopBatterySnapshot battery = new LenovoBatteryController(false).Read();
                    HotkeyModeSnapshot hotkey = new HotkeyModeController(false).Read();
                    if (battery.FirmwareControlSupported || battery.SupportsNormal ||
                        battery.SupportsQuick || battery.SupportsStorage || hotkey.Supported ||
                        battery.Percentage < 0 || battery.Percentage > 100)
                        throw new InvalidOperationException("Generic compatibility fallback exposed an unsafe capability.");
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 21;
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-compatibility-report", StringComparison.OrdinalIgnoreCase);
            }))
            {
                try
                {
                    string report = CompatibilityReport.Build();
                    if (string.IsNullOrWhiteSpace(report) ||
                        report.IndexOf("Quick Control Battery Gauge compatibility report", StringComparison.Ordinal) < 0 ||
                        report.IndexOf("Verified charging adapter:", StringComparison.Ordinal) < 0 ||
                        report.IndexOf("This report excludes serial numbers", StringComparison.Ordinal) < 0)
                        throw new InvalidDataException("Compatibility report is incomplete.");
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 23;
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-hotkey-mode", StringComparison.OrdinalIgnoreCase);
            }))
            {
                HotkeyModeController hotkeys = new HotkeyModeController();
                bool original = false;
                bool originalKnown = false;
                try
                {
                    HotkeyModeSnapshot snapshot = hotkeys.Read();
                    if (!snapshot.Supported)
                        throw new NotSupportedException("Fn-lock is not supported by this Lenovo firmware.");
                    original = snapshot.FunctionKeysPrimary;
                    originalKnown = true;
                    HotkeyModeSnapshot changed = hotkeys.SetFunctionKeysPrimary(!original);
                    if (changed.FunctionKeysPrimary == original)
                        throw new InvalidOperationException("The F-key mode did not change.");
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 13;
                }
                finally
                {
                    if (originalKnown)
                    {
                        try { hotkeys.SetFunctionKeysPrimary(original); }
                        catch { Environment.ExitCode = 14; }
                    }
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-camera", StringComparison.OrdinalIgnoreCase);
            }))
            {
                CameraController camera = new CameraController();
                bool original = true;
                bool originalKnown = false;
                try
                {
                    CameraSnapshot snapshot = camera.Read();
                    if (snapshot == null) throw new InvalidOperationException("No built-in camera was found.");
                    original = snapshot.Enabled;
                    originalKnown = true;
                    CameraSnapshot changed = camera.SetEnabled(!original);
                    if (changed.Enabled == original)
                        throw new InvalidOperationException("The camera state did not change.");
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 15;
                }
                finally
                {
                    if (originalKnown)
                    {
                        try { camera.SetEnabled(original); }
                        catch { Environment.ExitCode = 16; }
                    }
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-modes", StringComparison.OrdinalIgnoreCase);
            }))
            {
                LenovoBatteryController battery = new LenovoBatteryController();
                ChargeMode original = ChargeMode.Normal;
                try
                {
                    LaptopBatterySnapshot snapshot = battery.Read();
                    if (string.Equals(snapshot.Mode, "Storage", StringComparison.OrdinalIgnoreCase)) original = ChargeMode.Storage;
                    else if (string.Equals(snapshot.Mode, "Quick", StringComparison.OrdinalIgnoreCase)) original = ChargeMode.Quick;
                    battery.SetMode(ChargeMode.Normal);
                    battery.SetMode(ChargeMode.Quick);
                    battery.SetMode(ChargeMode.Storage);
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 11;
                }
                finally
                {
                    try { battery.SetMode(original); }
                    catch { Environment.ExitCode = 12; }
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-microphone", StringComparison.OrdinalIgnoreCase);
            }))
            {
                AudioController audio = new AudioController();
                bool originalMuted = false;
                bool originalKnown = false;
                try
                {
                    originalMuted = audio.IsMuted();
                    originalKnown = true;
                    audio.SetMuted(!originalMuted);
                    if (audio.IsMuted() == originalMuted)
                        throw new InvalidOperationException("The microphone mute state did not change.");
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 17;
                }
                finally
                {
                    if (originalKnown)
                    {
                        try { audio.SetMuted(originalMuted); }
                        catch { Environment.ExitCode = 18; }
                    }
                }
                return;
            }

            if (args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--verify-bluetooth", StringComparison.OrdinalIgnoreCase);
            }))
            {
                try
                {
                    IList<BluetoothBatteryDevice> devices = new BluetoothBatteryReader().Read();
                    foreach (BluetoothBatteryDevice device in devices)
                    {
                        if (!device.Connected || string.IsNullOrWhiteSpace(device.Name) ||
                            (device.BatteryLevel.HasValue &&
                             (device.BatteryLevel.Value < 0 || device.BatteryLevel.Value > 100)))
                            throw new InvalidOperationException("Bluetooth filtering returned an invalid device.");
                    }
                    Environment.ExitCode = 0;
                }
                catch
                {
                    Environment.ExitCode = 19;
                }
                return;
            }

            bool startHidden = args != null && Array.Exists(args, delegate(string value)
            {
                return string.Equals(value, "--startup", StringComparison.OrdinalIgnoreCase);
            });

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(startHidden));

            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }

        private static bool TryRunPrivilegedCommand(string[] args)
        {
            if (args == null || args.Length == 0) return false;
            string operation = args[0] ?? string.Empty;
            bool recognized = string.Equals(operation, "--privileged-set-mode", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(operation, "--privileged-set-camera", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(operation, "--privileged-set-hotkey", StringComparison.OrdinalIgnoreCase);
            if (!recognized) return false;

            if (args.Length != 2 || !IsAdministrator())
            {
                Environment.ExitCode = 30;
                return true;
            }

            try
            {
                string value = args[1] ?? string.Empty;
                if (string.Equals(operation, "--privileged-set-mode", StringComparison.OrdinalIgnoreCase))
                {
                    ChargeMode mode;
                    if (string.Equals(value, "normal", StringComparison.OrdinalIgnoreCase)) mode = ChargeMode.Normal;
                    else if (string.Equals(value, "rapid", StringComparison.OrdinalIgnoreCase)) mode = ChargeMode.Quick;
                    else if (string.Equals(value, "conservation", StringComparison.OrdinalIgnoreCase)) mode = ChargeMode.Storage;
                    else throw new ArgumentException("Invalid charging mode.");
                    new LenovoBatteryController().SetMode(mode);
                }
                else if (string.Equals(operation, "--privileged-set-camera", StringComparison.OrdinalIgnoreCase))
                {
                    bool enabled;
                    if (string.Equals(value, "on", StringComparison.OrdinalIgnoreCase)) enabled = true;
                    else if (string.Equals(value, "off", StringComparison.OrdinalIgnoreCase)) enabled = false;
                    else throw new ArgumentException("Invalid camera state.");
                    new CameraController().SetEnabled(enabled);
                }
                else
                {
                    bool functionKeys;
                    if (string.Equals(value, "function", StringComparison.OrdinalIgnoreCase)) functionKeys = true;
                    else if (string.Equals(value, "special", StringComparison.OrdinalIgnoreCase)) functionKeys = false;
                    else throw new ArgumentException("Invalid hotkey mode.");
                    new HotkeyModeController().SetFunctionKeysPrimary(functionKeys);
                }
                Environment.ExitCode = 0;
            }
            catch
            {
                Environment.ExitCode = 31;
            }
            return true;
        }

        private static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }
    }

    internal static class NativeWindowMessenger
    {
        private const int HWND_BROADCAST = 0xffff;
        internal const int WM_SHOW_WIDGET = 0x8001;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        internal static void ShowExistingInstance()
        {
            PostMessage(new IntPtr(HWND_BROADCAST), WM_SHOW_WIDGET, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
