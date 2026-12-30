using System;
using System.Runtime.InteropServices;

namespace Gaffer.App
{
    /// <summary>
    /// Windows 11 window materials: rounded corners, the acrylic backdrop used by system flyouts,
    /// dark-mode frame, and keeping the panel out of Alt-Tab. Every call degrades quietly on older
    /// builds - the caller learns whether acrylic took so it can pick an appropriate background.
    /// </summary>
    public static class WindowEffects
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaSystemBackdropType = 38;

        private const int CornerPreferenceRound = 2;
        private const int BackdropTransientWindow = 3; // acrylic

        private const int GwlExStyle = -20;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern IntPtr SetProcessDpiAwarenessContext(IntPtr context);

        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref OsVersionInfo version);

        [StructLayout(LayoutKind.Sequential)]
        private struct OsVersionInfo
        {
            public int Size;
            public int MajorVersion;
            public int MinorVersion;
            public int BuildNumber;
            public int PlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string CsdVersion;
        }

        /// <summary>
        /// Whether this build draws the system backdrop materials. Windows 11 22H2 (22621) is the
        /// first build with DWMWA_SYSTEMBACKDROP_TYPE; earlier ones ignore it silently, which would
        /// leave a window that had given up its own background with nothing drawn behind it.
        /// </summary>
        public static bool SupportsSystemBackdrop
        {
            get { return BuildNumber >= 22621; }
        }

        /// <summary>
        /// Real OS build. Environment.OSVersion reports 6.2 for a process without an
        /// OS-compatibility manifest, and the PowerShell host that loads this assembly does not
        /// carry one.
        /// </summary>
        public static int BuildNumber
        {
            get
            {
                var info = new OsVersionInfo { Size = Marshal.SizeOf(typeof(OsVersionInfo)) };
                try
                {
                    return RtlGetVersion(ref info) == 0 ? info.BuildNumber : 0;
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        /// <summary>
        /// Opts the process into per-monitor DPI. Must run before the first window is created.
        /// Without it the panel is a blurry bitmap stretch on any monitor whose scaling differs
        /// from the one the process started on - a common desk with a Studio Display beside a
        /// laptop.
        /// </summary>
        public static void TryUsePerMonitorDpi()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch (EntryPointNotFoundException)
            {
                // Windows 10 1607 and earlier: the process stays system-DPI aware.
            }
        }

        public static void UseRoundedCorners(IntPtr hwnd)
        {
            int preference = CornerPreferenceRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int));
        }

        public static void UseDarkFrame(IntPtr hwnd, bool dark)
        {
            int enabled = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
        }

        /// <summary>Requests the system acrylic material. Returns false when the OS declines.</summary>
        public static bool TryUseAcrylicBackdrop(IntPtr hwnd)
        {
            int backdrop = BackdropTransientWindow;
            if (DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int)) != 0)
                return false;

            // The backdrop is only visible where the frame extends into the client area.
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            return DwmExtendFrameIntoClientArea(hwnd, ref margins) == 0;
        }

        /// <summary>Hides the panel from Alt-Tab and the taskbar, the way a flyout should behave.</summary>
        public static void MakeToolWindow(IntPtr hwnd)
        {
            int style = GetWindowLong(hwnd, GwlExStyle);
            SetWindowLong(hwnd, GwlExStyle, style | WsExToolWindow);
        }
    }
}
