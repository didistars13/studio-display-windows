using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace Gaffer.App
{
    /// <summary>
    /// The cursor in WPF units. GetCursorPos reports physical pixels, which only match WPF's
    /// device-independent units at 100% scaling - on a scaled display the difference is enough to
    /// put the panel in the wrong place.
    /// </summary>
    public static class CursorPosition
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr dc, int index);

        private const int LogPixelsX = 88;
        private const int LogPixelsY = 90;

        public static Point GetInDeviceIndependentPixels()
        {
            NativePoint native;
            if (!GetCursorPos(out native))
                return new Point(0, 0);

            double scaleX, scaleY;
            GetSystemScale(out scaleX, out scaleY);
            return new Point(native.X / scaleX, native.Y / scaleY);
        }

        private static void GetSystemScale(out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;

            IntPtr dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero)
                return;
            try
            {
                int dpiX = GetDeviceCaps(dc, LogPixelsX);
                int dpiY = GetDeviceCaps(dc, LogPixelsY);
                if (dpiX > 0) scaleX = dpiX / 96.0;
                if (dpiY > 0) scaleY = dpiY / 96.0;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, dc);
            }
        }
    }
}
