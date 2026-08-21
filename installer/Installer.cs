using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Quick Control Battery Gauge Setup")]
[assembly: AssemblyProduct("Quick Control Battery Gauge for Lenovo")]
[assembly: AssemblyCompany("Onkar")]
[assembly: AssemblyCopyright("Copyright © 2026 Onkar and contributors")]
[assembly: AssemblyVersion("1.2.2.0")]
[assembly: AssemblyFileVersion("1.2.2.0")]

namespace LenovoControlSetup
{
    internal static class InstallerProgram
    {
        internal const string ProductName = "Quick Control Battery Gauge for Lenovo";
        internal const string TaskName = "Quick Control Battery Gauge for Lenovo";
        internal const string LegacyTaskName = "Lenovo Control";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && string.Equals(args[0], "--uninstall-worker", StringComparison.OrdinalIgnoreCase))
            {
                string target = args.Length > 1 ? args[1] : InstallOperations.InstallDirectory;
                InstallOperations.UninstallWorker(target, true);
                return;
            }
            if (args.Length > 0 && string.Equals(args[0], "--uninstall-worker-silent", StringComparison.OrdinalIgnoreCase))
            {
                string target = args.Length > 1 ? args[1] : InstallOperations.InstallDirectory;
                InstallOperations.UninstallWorker(target, false);
                return;
            }
            if (args.Length > 0 && string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
            {
                InstallOperations.BeginUninstall();
                return;
            }
            if (args.Length > 0 && string.Equals(args[0], "--uninstall-silent", StringComparison.OrdinalIgnoreCase))
            {
                InstallOperations.BeginUninstallSilent();
                return;
            }
            bool silent = Array.Exists(args, delegate(string value) { return value == "--silent"; });
            if (silent)
            {
                try
                {
                    InstallOperations.Install(true, true, null);
                    Environment.ExitCode = 0;
                }
                catch (Exception exception)
                {
                    InstallOperations.WriteSetupError(exception);
                    Environment.ExitCode = 20;
                }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm());
        }
    }

    internal sealed class InstallerForm : Form
    {
        private CheckBox _startup;
        private CheckBox _desktop;
        private Button _install;
        private ProgressBar _progress;
        private Label _status;
        private bool _completed;

        internal InstallerForm()
        {
            Text = "Quick Control Battery Gauge Setup";
            ClientSize = new Size(570, 397);
            BackColor = Color.FromArgb(14, 20, 29);
            ForeColor = Color.FromArgb(241, 245, 249);
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BuildContent();
        }

        private void BuildContent()
        {
            string systemModel = ReadSystemModel();
            Panel header = new Panel { Left = 0, Top = 0, Width = 570, Height = 90, BackColor = Color.FromArgb(75, 125, 247) };
            Controls.Add(header);
            Label mark = new Label
            {
                Left = 22, Top = 21, Width = 48, Height = 48, Text = "BG", TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(45, 211, 137), ForeColor = Color.FromArgb(8, 26, 31),
                Font = new Font("Segoe UI Semibold", 15f, FontStyle.Bold)
            };
            header.Controls.Add(mark);
            Label title = new Label
            {
                Left = 85, Top = 20, AutoSize = true, Text = "Quick Control Battery Gauge",
                ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 15f, FontStyle.Bold)
            };
            header.Controls.Add(title);
            Label subtitle = new Label
            {
                Left = 87, Top = 54, Width = 455, Height = 20,
                Text = "Lightweight control widget for " + systemModel, AutoEllipsis = true,
                ForeColor = Color.FromArgb(222, 233, 255)
            };
            header.Controls.Add(subtitle);
            ToolTip modelTip = new ToolTip();
            modelTip.SetToolTip(subtitle, systemModel);

            Label intro = new Label
            {
                Left = 28, Top = 112, Width = 520, Height = 57,
                Text = "This installs a compact battery widget with real Lenovo firmware charging modes, " +
                       "automatic compatibility detection, microphone and camera switches, and actively " +
                       "connected Bluetooth devices.",
                ForeColor = Color.FromArgb(203, 213, 225), Font = new Font("Segoe UI", 10f)
            };
            Controls.Add(intro);

            Label verified = new Label
            {
                Left = 28, Top = 174, Width = 512, Height = 28,
                Text = "✓ Safe capability detection for IdeaPad, Yoga and ThinkPad",
                ForeColor = Color.FromArgb(45, 211, 137), Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
            };
            Controls.Add(verified);

            _startup = MakeCheckBox("Start the battery widget when I sign in", 28, 215, true);
            _desktop = MakeCheckBox("Create a desktop shortcut", 28, 248, true);
            Controls.Add(_startup);
            Controls.Add(_desktop);

            _status = new Label
            {
                Left = 28, Top = 293, Width = 510, Height = 24, Text = "Ready to install",
                ForeColor = Color.FromArgb(148, 163, 184)
            };
            Controls.Add(_status);
            _progress = new ProgressBar { Left = 28, Top = 319, Width = 354, Height = 24, Style = ProgressBarStyle.Continuous };
            Controls.Add(_progress);
            _install = new Button
            {
                Left = 398, Top = 312, Width = 142, Height = 38, Text = "INSTALL",
                BackColor = Color.FromArgb(75, 125, 247), ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), Cursor = Cursors.Hand
            };
            _install.FlatAppearance.BorderSize = 0;
            _install.Click += async delegate
            {
                if (_completed) Close();
                else await InstallAsync();
            };
            Controls.Add(_install);

            Label footnote = new Label
            {
                Left = 28, Top = 366, Width = 515, Height = 18,
                Text = "Detected: " + systemModel + " · Uninstall from Apps & features", AutoEllipsis = true,
                ForeColor = Color.FromArgb(100, 116, 139), Font = new Font("Segoe UI", 8f)
            };
            Controls.Add(footnote);
        }

        private static string ReadSystemModel()
        {
            string manufacturer = ReadWmiValue("Win32_ComputerSystem", "Manufacturer");
            string model = FirstUsefulModel(
                ReadWmiValue("Win32_ComputerSystemProduct", "Version"),
                ReadWmiValue("Win32_BaseBoard", "Product"),
                ReadWmiValue("Win32_ComputerSystem", "Model"),
                ReadWmiValue("Win32_ComputerSystemProduct", "Name"));
            if (string.IsNullOrWhiteSpace(model)) model = "Windows PC";
            if (!string.IsNullOrWhiteSpace(manufacturer) &&
                !model.StartsWith(manufacturer, StringComparison.OrdinalIgnoreCase))
                model = manufacturer.Trim() + " " + model.Trim();
            return NormalizeLenovoFamilies(model.Trim());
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

        private static string FirstUsefulModel(params string[] candidates)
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

        private static string ReadWmiValue(string className, string propertyName)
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

        private async Task InstallAsync()
        {
            _install.Enabled = false;
            _startup.Enabled = _desktop.Enabled = false;
            _progress.Style = ProgressBarStyle.Marquee;
            try
            {
                Progress<string> progress = new Progress<string>(delegate(string value) { _status.Text = value; });
                await Task.Run(delegate
                {
                    InstallOperations.Install(_startup.Checked, _desktop.Checked, progress);
                });
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = 100;
                _status.Text = "Installation complete";
                _install.Text = "FINISH";
                _install.Enabled = true;
                _completed = true;
                MessageBox.Show(this,
                    "Quick Control Battery Gauge is installed and verified.\r\n\r\n" +
                    "Click its green battery percentage to open the controls.",
                    "Installation complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _status.Text = "Installation failed";
                _install.Enabled = true;
                _startup.Enabled = _desktop.Enabled = true;
                MessageBox.Show(this, FriendlyError(ex), "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static CheckBox MakeCheckBox(string text, int left, int top, bool value)
        {
            return new CheckBox
            {
                Left = left, Top = top, Width = 515, Height = 25, Text = text, Checked = value,
                ForeColor = Color.FromArgb(226, 232, 240), BackColor = Color.Transparent
            };
        }

        private static string FriendlyError(Exception exception)
        {
            while (exception.InnerException != null) exception = exception.InnerException;
            return exception.Message;
        }
    }

    internal static class InstallOperations
    {
        internal static readonly string InstallDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Quick Control Battery Gauge for Lenovo");
        private static readonly string LegacyInstallDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Lenovo Control");

        internal static void Install(bool startup, bool desktop, IProgress<string> progress)
        {
            if (!IsLenovoSystem())
                throw new NotSupportedException(
                    "Quick Control Battery Gauge can be installed only on a Lenovo computer.");
            Report(progress, "Closing the previous widget...");
            KillApplication();
            MigrateLegacyInstallation();
            Directory.CreateDirectory(InstallDirectory);
            DeleteIfExists(Path.Combine(InstallDirectory, "setup-error.log"));
            string legacyRuntime = Path.Combine(InstallDirectory, "runtime");
            if (Directory.Exists(legacyRuntime)) Directory.Delete(legacyRuntime, true);

            Report(progress, "Installing application files...");
            ExtractResource("AppExecutable", Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe"));
            ExtractResource("AppConfig", Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe.config"));

            string setupCopy = Path.Combine(InstallDirectory, "Uninstall.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, setupCopy, true);
            RegisterUninstaller(setupCopy);
            CreateStartMenuShortcut();
            if (desktop) CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Quick Control Battery Gauge for Lenovo.lnk"));
            else DeleteIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Quick Control Battery Gauge for Lenovo.lnk"));

            Report(progress, "Configuring sign-in startup...");
            if (startup) CreateScheduledTask(); else DeleteScheduledTask();

            Report(progress, "Verifying Lenovo firmware and device controls...");
            int selfTest = RunLimitedSelfTest();
            if (selfTest != 0) throw new InvalidOperationException("The installed hardware self-test failed (code " + selfTest + ").");

            Report(progress, "Starting Quick Control Battery Gauge...");
            StartApplicationAtLimitedPrivilege();
        }

        private static bool IsLenovoSystem()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Manufacturer FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject result in results)
                    {
                        string manufacturer = Convert.ToString(result["Manufacturer"]);
                        if (!string.IsNullOrWhiteSpace(manufacturer) &&
                            manufacturer.IndexOf("Lenovo", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void ExtractResource(string name, string output)
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream input = assembly.GetManifestResourceStream(name))
            {
                if (input == null) throw new InvalidDataException("Installer payload is missing: " + name);
                using (FileStream file = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(file);
            }
        }

        private static void CreateScheduledTask()
        {
            string exe = Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe");
            string args = "/Create /TN \"" + InstallerProgram.TaskName + "\" /TR \"\\\"" + exe + "\\\" --startup\" /SC ONLOGON /RL LIMITED /F";
            int exit = RunProcess(Environment.ExpandEnvironmentVariables("%WINDIR%\\System32\\schtasks.exe"), args, 30000, true);
            if (exit != 0) throw new InvalidOperationException("Could not create the sign-in task.");
            AllowTaskOnBattery(InstallerProgram.TaskName);
        }

        private static void DeleteScheduledTask()
        {
            RunProcess(Environment.ExpandEnvironmentVariables("%WINDIR%\\System32\\schtasks.exe"),
                "/Delete /TN \"" + InstallerProgram.TaskName + "\" /F", 20000, true);
        }

        private static void MigrateLegacyInstallation()
        {
            KillLegacyApplication();
            RunProcess(Environment.ExpandEnvironmentVariables("%WINDIR%\\System32\\schtasks.exe"),
                "/Delete /TN \"" + InstallerProgram.LegacyTaskName + "\" /F", 20000, true);
            DeleteIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Lenovo Control.lnk"));
            string menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "Lenovo Control");
            try { if (Directory.Exists(menu)) Directory.Delete(menu, true); } catch { }
            try { Registry.LocalMachine.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Lenovo Control", false); } catch { }
            try { if (Directory.Exists(LegacyInstallDirectory)) Directory.Delete(LegacyInstallDirectory, true); } catch { }
        }

        private static void CreateStartMenuShortcut()
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "Quick Control Battery Gauge for Lenovo");
            Directory.CreateDirectory(folder);
            CreateShortcut(Path.Combine(folder, "Quick Control Battery Gauge.lnk"));
            CreateShortcut(Path.Combine(folder, "Uninstall Quick Control Battery Gauge.lnk"), Path.Combine(InstallDirectory, "Uninstall.exe"), "--uninstall");
        }

        private static void CreateShortcut(string shortcutPath)
        {
            CreateShortcut(shortcutPath, Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe"), string.Empty);
        }

        private static void CreateShortcut(string shortcutPath, string target, string arguments)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            Type type = shortcut.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
            type.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { InstallDirectory });
            type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { target + ",0" });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
        }

        private static void RegisterUninstaller(string uninstaller)
        {
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Quick Control Battery Gauge for Lenovo"))
            {
                key.SetValue("DisplayName", InstallerProgram.ProductName);
                key.SetValue("DisplayVersion", "1.2.2");
                key.SetValue("Publisher", "Onkar and contributors");
                key.SetValue("InstallLocation", InstallDirectory);
                key.SetValue("DisplayIcon", Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe"));
                key.SetValue("UninstallString", "\"" + uninstaller + "\" --uninstall");
                key.SetValue("QuietUninstallString", "\"" + uninstaller + "\" --uninstall-silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", 6000, RegistryValueKind.DWord);
            }
        }

        internal static void BeginUninstall()
        {
            DialogResult answer = MessageBox.Show(
                "Remove Quick Control Battery Gauge and its sign-in task?\r\n\r\nYour current firmware charging mode will remain unchanged.",
                "Uninstall Quick Control Battery Gauge", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            StartUninstallWorker(false);
        }

        internal static void BeginUninstallSilent()
        {
            StartUninstallWorker(true);
        }

        private static void StartUninstallWorker(bool silent)
        {
            string expected = Path.Combine(InstallDirectory, "Uninstall.exe");
            string current = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
            if (!string.Equals(current, Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(expected)) throw new FileNotFoundException("The installed uninstaller was not found.", expected);
                Process.Start(new ProcessStartInfo
                {
                    FileName = expected,
                    Arguments = silent ? "--uninstall-silent" : "--uninstall",
                    UseShellExecute = true
                });
                return;
            }

            UninstallWorker(InstallDirectory, !silent);
        }

        internal static void UninstallWorker(string target, bool notify)
        {
            string expected = Path.GetFullPath(InstallDirectory).TrimEnd(Path.DirectorySeparatorChar);
            string requested = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(expected, requested, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid uninstall target.");
            target = requested;
            Thread.Sleep(1200);
            KillApplication();
            DeleteScheduledTask();
            DeleteIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Quick Control Battery Gauge for Lenovo.lnk"));
            DeleteIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Battery Gauge for Lenovo.lnk"));
            string menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "Quick Control Battery Gauge for Lenovo");
            try { if (Directory.Exists(menu)) Directory.Delete(menu, true); } catch { }
            string previousMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "Battery Gauge for Lenovo");
            try { if (Directory.Exists(previousMenu)) Directory.Delete(previousMenu, true); } catch { }
            try { Registry.LocalMachine.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Quick Control Battery Gauge for Lenovo", false); } catch { }
            try { Registry.LocalMachine.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Battery Gauge for Lenovo", false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree("Software\\Quick Control Battery Gauge for Lenovo", false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree("Software\\Battery Gauge for Lenovo", false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree("Software\\Lenovo Control", false); } catch { }
            try { if (Directory.Exists(target)) Directory.Delete(target, true); } catch { }
            if (notify)
                MessageBox.Show("Quick Control Battery Gauge was removed.", "Uninstall complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            MoveFileEx(Assembly.GetExecutingAssembly().Location, null, 4);
            if (Directory.Exists(target)) MoveFileEx(target, null, 4);
        }

        private static void KillApplication()
        {
            foreach (Process process in Process.GetProcessesByName("BatteryGaugeForLenovo"))
            {
                try
                {
                    if (!IsInstalledApplication(process)) continue;
                    process.CloseMainWindow();
                    if (!process.WaitForExit(1500))
                    {
                        process.Kill();
                        if (!process.WaitForExit(5000))
                            throw new InvalidOperationException("The running widget did not close.");
                    }
                }
                catch { }
            }
            for (int attempt = 0; attempt < 20; attempt++)
            {
                Process[] remaining = Process.GetProcessesByName("BatteryGaugeForLenovo");
                if (remaining.Length == 0) return;
                foreach (Process process in remaining)
                {
                    try { if (IsInstalledApplication(process)) process.Kill(); }
                    catch { }
                }
                if (!Array.Exists(remaining, delegate(Process process)
                {
                    try { return IsInstalledApplication(process); } catch { return false; }
                })) return;
                Thread.Sleep(200);
            }
            throw new InvalidOperationException("The running widget could not be closed. Close it and run Setup again.");
        }

        private static void KillLegacyApplication()
        {
            string expected = Path.GetFullPath(Path.Combine(LegacyInstallDirectory, "LenovoControl.exe"));
            foreach (Process process in Process.GetProcessesByName("LenovoControl"))
            {
                try
                {
                    string actual = Path.GetFullPath(process.MainModule.FileName);
                    if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase)) continue;
                    process.CloseMainWindow();
                    if (!process.WaitForExit(1500))
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                }
                catch { }
            }
        }

        private static bool IsInstalledApplication(Process process)
        {
            string expected = Path.GetFullPath(Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe"));
            string actual = Path.GetFullPath(process.MainModule.FileName);
            return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
        }

        private static void StartApplicationAtLimitedPrivilege()
        {
            string taskName = InstallerProgram.TaskName + " Launch " + Guid.NewGuid().ToString("N");
            string exe = Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe");
            string scheduler = Environment.ExpandEnvironmentVariables("%WINDIR%\\System32\\schtasks.exe");
            string create = "/Create /TN \"" + taskName + "\" /TR \"\\\"" + exe + "\\\"\" " +
                "/SC ONCE /ST 23:59 /RL LIMITED /F";
            if (RunProcess(scheduler, create, 30000, false) != 0)
                throw new InvalidOperationException("Could not create the protected launch task.");
            try
            {
                AllowTaskOnBattery(taskName);
                if (RunProcess(scheduler, "/Run /TN \"" + taskName + "\"", 30000, false) != 0)
                    throw new InvalidOperationException("Could not start Quick Control Battery Gauge with standard privileges.");
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    foreach (Process process in Process.GetProcessesByName("BatteryGaugeForLenovo"))
                    {
                        try { if (IsInstalledApplication(process)) return; }
                        catch { }
                    }
                    Thread.Sleep(100);
                }
                throw new InvalidOperationException("Quick Control Battery Gauge did not start with standard privileges.");
            }
            finally
            {
                RunProcess(scheduler, "/Delete /TN \"" + taskName + "\" /F", 20000, true);
            }
        }

        private static int RunLimitedSelfTest()
        {
            string token = Guid.NewGuid().ToString("N");
            string taskName = InstallerProgram.TaskName + " Verify " + token;
            string exe = Path.Combine(InstallDirectory, "BatteryGaugeForLenovo.exe");
            string scheduler = Environment.ExpandEnvironmentVariables("%WINDIR%\\System32\\schtasks.exe");
            string action = "\\\"" + exe + "\\\" --test-instance --self-test";
            string create = "/Create /TN \"" + taskName + "\" /TR \"" + action + "\" " +
                "/SC ONCE /ST 23:59 /RL LIMITED /F";
            if (RunProcess(scheduler, create, 30000, false) != 0)
                throw new InvalidOperationException("Could not create the standard-user verification task.");
            try
            {
                AllowTaskOnBattery(taskName);
                if (RunProcess(scheduler, "/Run /TN \"" + taskName + "\"", 30000, false) != 0)
                    throw new InvalidOperationException("Could not start the standard-user hardware verification.");
                string powershell = Environment.ExpandEnvironmentVariables(
                    "%WINDIR%\\System32\\WindowsPowerShell\\v1.0\\powershell.exe");
                string waitForResult = "-NoProfile -NonInteractive -Command \"" +
                    "$deadline=(Get-Date).AddSeconds(45); do { " +
                    "$task=Get-ScheduledTask -TaskName '" + taskName + "'; " +
                    "$info=Get-ScheduledTaskInfo -TaskName '" + taskName + "'; " +
                    "if($task.State -ne 'Running' -and $task.State -ne 'Queued' -and " +
                    "$info.LastRunTime.Year -gt 2000){ exit [int]$info.LastTaskResult }; " +
                    "Start-Sleep -Milliseconds 100 " +
                    "} while((Get-Date) -lt $deadline); exit 99\"";
                return RunProcess(powershell, waitForResult, 50000, false);
            }
            finally
            {
                RunProcess(scheduler, "/Delete /TN \"" + taskName + "\" /F", 20000, true);
            }
        }

        internal static void WriteSetupError(Exception exception)
        {
            try
            {
                Directory.CreateDirectory(InstallDirectory);
                Exception current = exception;
                while (current.InnerException != null) current = current.InnerException;
                string message = current.GetType().FullName + ": " + current.Message;
                File.WriteAllText(Path.Combine(InstallDirectory, "setup-error.log"), message);
            }
            catch { }
        }

        private static void AllowTaskOnBattery(string taskName)
        {
            string powershell = Environment.ExpandEnvironmentVariables(
                "%WINDIR%\\System32\\WindowsPowerShell\\v1.0\\powershell.exe");
            string settings = "-NoProfile -NonInteractive -Command \"$s=New-ScheduledTaskSettingsSet " +
                "-AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -Priority 4;" +
                "Set-ScheduledTask -TaskName '" + taskName + "' -Settings $s | Out-Null\"";
            if (RunProcess(powershell, settings, 30000, false) != 0)
                throw new InvalidOperationException("Could not configure the protected task for battery operation.");
        }

        private static int RunProcess(string file, string arguments, int timeout, bool ignoreMissing)
        {
            try
            {
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = file, Arguments = arguments, UseShellExecute = false, CreateNoWindow = true,
                    WorkingDirectory = InstallDirectory
                }))
                {
                    if (!process.WaitForExit(timeout))
                    {
                        try { process.Kill(); } catch { }
                        return 1460;
                    }
                    return process.ExitCode;
                }
            }
            catch
            {
                if (ignoreMissing) return -1;
                throw;
            }
        }

        private static void DeleteIfExists(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void Report(IProgress<string> progress, string value)
        {
            if (progress != null) progress.Report(value);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string replacement, int flags);
    }
}
