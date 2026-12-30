using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Gaffer.Camera
{
    /// <summary>Enumerates video capture devices and rebinds them by moniker after a reconnect.</summary>
    public static class CameraDiscovery
    {
        public static IList<DirectShowCameraDevice> FindAll()
        {
            var cameras = new List<DirectShowCameraDevice>();

            IEnumMoniker monikers = CreateEnumerator();
            if (monikers == null)
                return cameras;

            var fetched = new IMoniker[1];
            IntPtr fetchedCount = Marshal.AllocCoTaskMem(IntPtr.Size);
            try
            {
                while (monikers.Next(1, fetched, fetchedCount) == 0)
                {
                    IMoniker moniker = fetched[0];
                    if (moniker == null)
                        continue;
                    try
                    {
                        string name = ReadProperty(moniker, "FriendlyName") ?? "Camera";
                        string devicePath = ReadProperty(moniker, "DevicePath");
                        string displayName = ReadDisplayName(moniker);
                        if (displayName == null)
                            continue;

                        cameras.Add(new DirectShowCameraDevice(name, devicePath ?? displayName, displayName));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(moniker);
                    }
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(fetchedCount);
                Marshal.ReleaseComObject(monikers);
            }

            return cameras;
        }

        /// <summary>
        /// Binds a capture filter from a moniker display name. Binding alone does not start the
        /// camera, so no privacy indicator lights up and no stream is disturbed.
        /// </summary>
        internal static object BindFilter(string monikerDisplayName)
        {
            IBindCtx context = null;
            IMoniker moniker = null;
            try
            {
                int hr = CreateBindCtx(0, out context);
                if (hr != 0 || context == null)
                    return null;

                int eaten;
                hr = MkParseDisplayName(context, monikerDisplayName, out eaten, out moniker);
                if (hr != 0 || moniker == null)
                    return null;

                object filter;
                Guid iid = CameraNative.UnknownInterfaceId;
                moniker.BindToObject(null, null, ref iid, out filter);
                return filter;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (moniker != null) Marshal.ReleaseComObject(moniker);
                if (context != null) Marshal.ReleaseComObject(context);
            }
        }

        private static IEnumMoniker CreateEnumerator()
        {
            try
            {
                Type enumeratorType = Type.GetTypeFromCLSID(CameraNative.SystemDeviceEnumClass);
                var deviceEnum = (CameraNative.ICreateDevEnum)Activator.CreateInstance(enumeratorType);

                IEnumMoniker monikers;
                Guid category = CameraNative.VideoInputDeviceCategory;
                int hr = deviceEnum.CreateClassEnumerator(ref category, out monikers, 0);
                Marshal.ReleaseComObject(deviceEnum);

                // S_FALSE with a null enumerator simply means no cameras are attached.
                return hr == 0 ? monikers : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string ReadProperty(IMoniker moniker, string propertyName)
        {
            object bagObject = null;
            try
            {
                Guid iid = CameraNative.PropertyBagInterfaceId;
                moniker.BindToStorage(null, null, ref iid, out bagObject);

                var bag = bagObject as CameraNative.IPropertyBag;
                if (bag == null)
                    return null;

                object value;
                if (bag.Read(propertyName, out value, IntPtr.Zero) != 0 || value == null)
                    return null;
                return value.ToString();
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (bagObject != null) Marshal.ReleaseComObject(bagObject);
            }
        }

        private static string ReadDisplayName(IMoniker moniker)
        {
            try
            {
                string displayName;
                moniker.GetDisplayName(null, null, out displayName);
                return displayName;
            }
            catch (Exception)
            {
                return null;
            }
        }

        [DllImport("ole32.dll")]
        private static extern int CreateBindCtx(int reserved, out IBindCtx context);

        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        private static extern int MkParseDisplayName(IBindCtx context, string displayName, out int eaten, out IMoniker moniker);
    }
}
