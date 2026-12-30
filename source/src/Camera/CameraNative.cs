using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Gaffer.Camera
{
    /// <summary>
    /// DirectShow COM surface for camera property control. No logic here.
    ///
    /// DirectShow rather than Media Foundation because IAMVideoProcAmp / IAMCameraControl can be
    /// obtained from a bound capture filter without starting a stream - so nothing turns the camera
    /// on, no privacy indicator lights up, and settings can be read and written while another
    /// application is using the camera through the Windows frame server.
    /// </summary>
    internal static class CameraNative
    {
        internal static readonly Guid SystemDeviceEnumClass = new Guid("62BE5D10-60EB-11d0-BD3B-00A0C911CE86");
        internal static readonly Guid VideoInputDeviceCategory = new Guid("860BB310-5D01-11d0-BD3B-00A0C911CE86");
        internal static readonly Guid UnknownInterfaceId = new Guid("00000000-0000-0000-C000-000000000046");
        internal static readonly Guid PropertyBagInterfaceId = new Guid("55272A00-42CB-11CE-8135-00AA004BB851");

        /// <summary>ERROR_NOT_FOUND - what a camera returns for a property it does not implement.</summary>
        internal const int ErrorNotFound = unchecked((int)0x80070490);

        internal const int FlagAuto = 0x0001;
        internal const int FlagManual = 0x0002;

        [ComImport, Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ICreateDevEnum
        {
            [PreserveSig]
            int CreateClassEnumerator(ref Guid category, out IEnumMoniker enumMoniker, int flags);
        }

        [ComImport, Guid("55272A00-42CB-11CE-8135-00AA004BB851"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IPropertyBag
        {
            [PreserveSig]
            int Read([MarshalAs(UnmanagedType.LPWStr)] string name,
                [MarshalAs(UnmanagedType.Struct)] out object value, IntPtr errorLog);

            [PreserveSig]
            int Write([MarshalAs(UnmanagedType.LPWStr)] string name,
                [MarshalAs(UnmanagedType.Struct)] ref object value);
        }

        [ComImport, Guid("C6E13360-30AC-11d0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAMVideoProcAmp
        {
            [PreserveSig] int GetRange(int property, out int min, out int max, out int step, out int defaultValue, out int flags);
            [PreserveSig] int Set(int property, int value, int flags);
            [PreserveSig] int Get(int property, out int value, out int flags);
        }

        [ComImport, Guid("C6E13370-30AC-11d0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAMCameraControl
        {
            [PreserveSig] int GetRange(int property, out int min, out int max, out int step, out int defaultValue, out int flags);
            [PreserveSig] int Set(int property, int value, int flags);
            [PreserveSig] int Get(int property, out int value, out int flags);
        }
    }
}
