using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gaffer.App
{
    /// <summary>
    /// The app's own icon (the little screen with its dot) for its windows and their buttons on
    /// the taskbar. Without it they carry the icon of PowerShell, the program the app runs inside.
    /// </summary>
    public static class AppIconSource
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string id);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        private static ImageSource _icon;

        /// <summary>
        /// Tells Windows this is an app of its own, not "one more PowerShell window": the taskbar
        /// then shows our windows under our icon instead of grouping them under PowerShell's.
        /// </summary>
        public static void ClaimTaskbarIdentity()
        {
            try { SetCurrentProcessExplicitAppUserModelID("StudioDisplay.TrayApp"); }
            catch (Exception) { }
        }

        public static ImageSource Get()
        {
            if (_icon != null)
                return _icon;

            try
            {
                // The icon file holds every size Windows asks for (title bar, taskbar, Alt+Tab).
                string path = Path.Combine(AppPaths.InstallDirectory, "StudioDisplay.ico");
                if (File.Exists(path))
                {
                    _icon = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    return _icon;
                }
            }
            catch (Exception)
            {
            }

            try
            {
                using (System.Drawing.Bitmap tile = AppIconRenderer.RenderTile(64))
                {
                    IntPtr handle = tile.GetHbitmap(System.Drawing.Color.FromArgb(0, 0, 0, 0));
                    try
                    {
                        _icon = Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        _icon.Freeze();
                    }
                    finally
                    {
                        DeleteObject(handle);
                    }
                }
            }
            catch (Exception)
            {
            }
            return _icon;
        }
    }
}
