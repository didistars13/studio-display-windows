using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Gaffer.App
{
    /// <summary>
    /// Draws the notification-area glyph: the dial from <see cref="IconGeometry"/>, filled to the
    /// current brightness, so the icon is a gauge as well as a mark.
    ///
    /// Monochrome, as taskbar icons should be; adaptive mode is the one exception and tints the
    /// centre with the system accent. A missing display greys the mark and adds a slash.
    /// </summary>
    public static class TrayIconRenderer
    {
        /// <summary>
        /// The glyph is drawn this many times larger and then reduced. A 16-pixel ring drawn
        /// directly lands its curves between pixels and anti-aliases into a smudge; supersampling
        /// gives the downsampler enough coverage to produce a dense, even edge instead.
        /// </summary>
        private const int Oversample = 4;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr handle);

        /// <summary>
        /// Studio Lid's sign, drawn as that app drew it: a screen on a stand, with a dot in it
        /// while the laptop is kept awake (orange when something needs a look), and a dash while
        /// the lid would send it to sleep.
        /// </summary>
        public static Icon Render(bool awake, bool attention, bool lightTaskbar, int size)
        {
            if (size < 8) size = 16;

            Color line = lightTaskbar ? Color.FromArgb(28, 30, 34) : Color.FromArgb(245, 246, 248);
            Color accent = lightTaskbar ? Color.FromArgb(0, 98, 156) : Color.FromArgb(122, 212, 255);

            using (var large = new Bitmap(size * Oversample, size * Oversample))
            using (var bitmap = new Bitmap(size, size))
            {
                using (Graphics g = Graphics.FromImage(large))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    g.ScaleTransform(large.Width / 32f, large.Height / 32f);
                    DrawMonitor(g, line, 3f);
                    if (awake || attention)
                    {
                        using (var brush = new SolidBrush(attention ? Color.Orange : accent))
                            g.FillEllipse(brush, 11, 8, 10, 10);
                    }
                    else
                    {
                        using (var pen = new Pen(line, 3f))
                            g.DrawLine(pen, 10, 14, 22, 14);
                    }
                }

                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(large, new Rectangle(0, 0, size, size));
                }

                IntPtr handle = bitmap.GetHicon();
                try
                {
                    // Clone so the icon survives destroying the native handle we own here.
                    using (Icon temporary = Icon.FromHandle(handle))
                        return (Icon)temporary.Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }

        /// <summary>The screen on its stand, in a box of 32 by 32.</summary>
        internal static void DrawMonitor(Graphics g, Color colour, float width)
        {
            using (var pen = new Pen(colour, width) { LineJoin = LineJoin.Round })
            {
                g.DrawRectangle(pen, 2, 4, 28, 19);
                g.DrawLine(pen, 16, 23, 16, 28);
                g.DrawLine(pen, 9, 28, 23, 28);
            }
        }
    }
}
