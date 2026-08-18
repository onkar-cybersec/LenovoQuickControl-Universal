using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;

namespace LenovoQuickControl
{
    /// <summary>
    /// Elevates only a short-lived, allow-listed hardware command when a Lenovo
    /// driver rejects standard-user access. No privileged background broker or
    /// writable IPC endpoint is kept alive.
    /// </summary>
    internal static class PrivilegeBroker
    {
        internal static void SetMode(ChargeMode mode)
        {
            string value = mode == ChargeMode.Quick ? "rapid" :
                (mode == ChargeMode.Storage ? "conservation" : "normal");
            Run("--privileged-set-mode " + value);
        }

        internal static void SetCamera(bool enabled)
        {
            Run("--privileged-set-camera " + (enabled ? "on" : "off"));
        }

        internal static void SetHotkeyMode(bool functionKeysPrimary)
        {
            Run("--privileged-set-hotkey " + (functionKeysPrimary ? "function" : "special"));
        }

        internal static bool RequiresElevation(Exception exception)
        {
            Exception current = exception;
            while (current != null)
            {
                Win32Exception win32 = current as Win32Exception;
                if (win32 != null && (win32.NativeErrorCode == 5 || win32.NativeErrorCode == 740)) return true;
                string message = current.Message ?? string.Empty;
                if (message.IndexOf("access is denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("requires elevation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("administrator", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                current = current.InnerException;
            }
            return false;
        }

        private static void Run(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = arguments,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process process = Process.Start(info))
            {
                if (process == null) throw new InvalidOperationException("Windows could not start the protected hardware command.");
                if (!process.WaitForExit(60000))
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("The protected hardware command timed out.");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("The protected hardware command failed (code " + process.ExitCode + ").");
            }
        }
    }
}
