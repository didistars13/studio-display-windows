using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Gaffer.Hid
{
    /// <summary>Lists the device-interface paths of every present HID collection.</summary>
    public static class HidDeviceEnumerator
    {
        public static IEnumerable<string> EnumerateDevicePaths()
        {
            Guid hidGuid;
            HidNative.HidD_GetHidGuid(out hidGuid);

            IntPtr set = HidNative.SetupDiGetClassDevs(
                ref hidGuid, IntPtr.Zero, IntPtr.Zero,
                HidNative.DigcfPresent | HidNative.DigcfDeviceInterface);

            if (set == HidNative.InvalidHandle)
                yield break;

            try
            {
                var data = new HidNative.DeviceInterfaceData();
                data.Size = Marshal.SizeOf(typeof(HidNative.DeviceInterfaceData));

                for (uint index = 0; HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref data); index++)
                {
                    string path = ReadInterfacePath(set, ref data);
                    if (path != null)
                        yield return path;
                }
            }
            finally
            {
                HidNative.SetupDiDestroyDeviceInfoList(set);
            }
        }

        private static string ReadInterfacePath(IntPtr set, ref HidNative.DeviceInterfaceData data)
        {
            int required = 0;
            HidNative.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, ref required, IntPtr.Zero);
            if (required <= 0)
                return null;

            IntPtr buffer = Marshal.AllocHGlobal(required);
            try
            {
                // SP_DEVICE_INTERFACE_DETAIL_DATA.cbSize is 8 on x64, 6 on x86 (packing quirk).
                Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                if (!HidNative.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, required, ref required, IntPtr.Zero))
                    return null;
                return Marshal.PtrToStringUni(IntPtr.Add(buffer, 4));
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
