using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LenovoControl
{
    /// <summary>
    /// Receives the dedicated microphone and camera privacy-key events exposed by
    /// Lenovo's ACPIVPC driver. These events are not normal F4/F8 keystrokes on
    /// the Flex 4-1580, so listening here avoids requiring Fn or hijacking F-keys.
    /// </summary>
    internal sealed class LenovoPrivacyKeyListener : IDisposable
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint ShareRead = 1;
        private const uint ShareWrite = 2;
        private const uint OpenExisting = 3;
        private const uint FileAttributeNormal = 0x80;
        private const uint RegisterEventIoctl = 0x831020D8;
        private const uint ReadEventIoctl = 0x831020CC;
        private const uint ReadEventDataIoctl = 0x831020C4;
        private const uint CameraEventMask = 0x00000080;
        private const uint MicrophoneEventMask = 0x00000100;
        private const int CameraEventId = 9;
        private const int StartupDrainMilliseconds = 1200;
        private const int DebounceMilliseconds = 350;

        private readonly object _gate = new object();
        private Thread _thread;
        private EventWaitHandle _signal;
        private volatile bool _stopping;
        private int _lastMicrophoneTick;
        private int _lastCameraTick;

        internal event Action MicrophonePressed;
        internal event Action CameraPressed;
        internal event Action<Exception> ListenerFailed;

        internal void Start()
        {
            lock (_gate)
            {
                if (_thread != null) return;
                _stopping = false;
                _thread = new Thread(Listen)
                {
                    IsBackground = true,
                    Name = "Lenovo privacy-key listener"
                };
                _thread.Start();
            }
        }

        private void Listen()
        {
            try
            {
                using (SafeFileHandle device = CreateFile(@"\\.\EnergyDrv",
                    GenericRead | GenericWrite, ShareRead | ShareWrite, IntPtr.Zero,
                    OpenExisting, FileAttributeNormal, IntPtr.Zero))
                using (EventWaitHandle signal = new EventWaitHandle(false, EventResetMode.AutoReset))
                {
                    if (device.IsInvalid)
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Lenovo ACPI driver could not be opened");

                    lock (_gate) _signal = signal;
                    RegisterSignal(device, signal);
                    DateTime deliverAfter = DateTime.UtcNow.AddMilliseconds(StartupDrainMilliseconds);

                    while (!_stopping)
                    {
                        if (!signal.WaitOne(500)) continue;
                        if (_stopping) break;

                        uint mask = ReadEventMask(device);
                        bool hasCamera = (mask & CameraEventMask) != 0;
                        if (hasCamera)
                        {
                            // Reading the event data also drains Lenovo's queued camera
                            // event, including any stale event present during startup.
                            ReadEventData(device, CameraEventId);
                        }

                        if (DateTime.UtcNow < deliverAfter) continue;

                        if ((mask & MicrophoneEventMask) != 0 && Debounced(ref _lastMicrophoneTick))
                        {
                            Action handler = MicrophonePressed;
                            if (handler != null) handler();
                        }

                        if (hasCamera && Debounced(ref _lastCameraTick))
                        {
                            // Some Lenovo firmware revisions always return zero for the
                            // event payload, even on the second press. Treat F8 as the
                            // physical toggle it is and let Quick Control Battery Gauge confirm state.
                            Action handler = CameraPressed;
                            if (handler != null) handler();
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                if (!_stopping)
                {
                    Action<Exception> handler = ListenerFailed;
                    if (handler != null) handler(exception);
                }
            }
            finally
            {
                lock (_gate)
                {
                    _signal = null;
                    _thread = null;
                }
            }
        }

        private static bool Debounced(ref int previousTick)
        {
            int now = Environment.TickCount;
            int elapsed = unchecked(now - previousTick);
            if (previousTick != 0 && elapsed >= 0 && elapsed < DebounceMilliseconds) return false;
            previousTick = now;
            return true;
        }

        private static void RegisterSignal(SafeFileHandle device, EventWaitHandle signal)
        {
            byte[] registration = new byte[16];
            byte[] handle = IntPtr.Size == 8
                ? BitConverter.GetBytes(signal.SafeWaitHandle.DangerousGetHandle().ToInt64())
                : BitConverter.GetBytes(signal.SafeWaitHandle.DangerousGetHandle().ToInt32());
            Array.Copy(handle, registration, handle.Length);
            uint returned;
            if (!DeviceIoControl(device, RegisterEventIoctl, registration, (uint)registration.Length,
                null, 0, out returned, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Lenovo ACPI event registration failed");
        }

        private static uint ReadEventMask(SafeFileHandle device)
        {
            byte[] output = new byte[4];
            uint returned;
            if (!DeviceIoControl(device, ReadEventIoctl, null, 0, output, 4, out returned, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Lenovo ACPI event read failed");
            return BitConverter.ToUInt32(output, 0);
        }

        private static uint ReadEventData(SafeFileHandle device, int eventId)
        {
            byte[] input = BitConverter.GetBytes(eventId);
            byte[] output = new byte[4];
            uint returned;
            if (!DeviceIoControl(device, ReadEventDataIoctl, input, 4, output, 4, out returned, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Lenovo ACPI camera event read failed");
            return BitConverter.ToUInt32(output, 0);
        }

        public void Dispose()
        {
            Thread thread;
            lock (_gate)
            {
                _stopping = true;
                if (_signal != null)
                {
                    try { _signal.Set(); } catch (ObjectDisposedException) { }
                }
                thread = _thread;
            }
            if (thread != null && thread != Thread.CurrentThread) thread.Join(1500);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode,
            byte[] inputBuffer, uint inputBufferSize, byte[] outputBuffer, uint outputBufferSize,
            out uint bytesReturned, IntPtr overlapped);
    }
}
