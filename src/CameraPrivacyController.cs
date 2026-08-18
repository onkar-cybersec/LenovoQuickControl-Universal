using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace LenovoQuickControl
{
    /// <summary>
    /// Uses the standard DirectShow IAMCameraControl Privacy property used by
    /// Lenovo Utility on the Flex 4-1580. This is the camera driver's real
    /// privacy switch; Plug-and-Play state alone does not reveal it.
    /// </summary>
    internal static class CameraPrivacyController
    {
        private const int PrivacyProperty = 8;
        private const int ManualFlag = 2;
        private static readonly Guid VideoInputDeviceCategory =
            new Guid("860BB310-5D01-11D0-BD3B-00A0C911CE86");

        internal static bool TryRead(out bool blocked)
        {
            blocked = false;
            object filter = null;
            try
            {
                filter = FindPrivacyCamera();
                if (filter == null) return false;
                IAMCameraControl control = filter as IAMCameraControl;
                if (control == null) return false;
                int value;
                int flags;
                int result = control.Get(PrivacyProperty, out value, out flags);
                if (result < 0) return false;
                blocked = value != 0;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                Release(filter);
            }
        }

        internal static bool TrySet(bool blocked)
        {
            object filter = null;
            try
            {
                filter = FindPrivacyCamera();
                if (filter == null) return false;
                IAMCameraControl control = filter as IAMCameraControl;
                if (control == null) return false;

                int requested = blocked ? 1 : 0;
                int result = control.Set(PrivacyProperty, requested, ManualFlag);
                if (result < 0) return false;

                int value;
                int flags;
                result = control.Get(PrivacyProperty, out value, out flags);
                return result >= 0 && value == requested;
            }
            catch
            {
                return false;
            }
            finally
            {
                Release(filter);
            }
        }

        private static object FindPrivacyCamera()
        {
            ICreateDevEnum devices = null;
            IEnumMoniker enumerator = null;
            try
            {
                devices = (ICreateDevEnum)new SystemDeviceEnum();
                Guid category = VideoInputDeviceCategory;
                int result = devices.CreateClassEnumerator(ref category, out enumerator, 0);
                if (result != 0 || enumerator == null) return null;

                IMoniker[] monikers = new IMoniker[1];
                IntPtr fetched = Marshal.AllocCoTaskMem(sizeof(int));
                try
                {
                    while (enumerator.Next(1, monikers, fetched) == 0)
                    {
                        IMoniker moniker = monikers[0];
                        object filter = null;
                        try
                        {
                            Guid iid = typeof(IBaseFilter).GUID;
                            moniker.BindToObject(null, null, ref iid, out filter);
                            if (filter is IAMCameraControl) return filter;
                        }
                        catch { }
                        finally
                        {
                            Release(moniker);
                            if (filter != null && !(filter is IAMCameraControl)) Release(filter);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(fetched);
                }
                return null;
            }
            finally
            {
                Release(enumerator);
                Release(devices);
            }
        }

        private static void Release(object value)
        {
            if (value == null || !Marshal.IsComObject(value)) return;
            try { Marshal.FinalReleaseComObject(value); } catch { }
        }

        [ComImport, Guid("62BE5D10-60EB-11D0-BD3B-00A0C911CE86")]
        private class SystemDeviceEnum { }

        [ComImport, Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICreateDevEnum
        {
            [PreserveSig]
            int CreateClassEnumerator([In] ref Guid category, out IEnumMoniker enumerator, int flags);
        }

        [ComImport, Guid("56A86895-0AD4-11CE-B03A-0020AF0BA770"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IBaseFilter { }

        [ComImport, Guid("C6E13370-30AC-11D0-A18C-00A0C9118956"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAMCameraControl
        {
            [PreserveSig]
            int GetRange(int property, out int minimum, out int maximum, out int step,
                out int defaultValue, out int capabilities);
            [PreserveSig]
            int Set(int property, int value, int flags);
            [PreserveSig]
            int Get(int property, out int value, out int flags);
        }
    }
}
