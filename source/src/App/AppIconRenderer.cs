using System.Drawing;
using System.Drawing.Drawing2D;

namespace Gaffer.App
{
    /// <summary>
    /// The application icon: Studio Lid's little screen with its dot, in light blue on a dark tile.
    ///
    /// It carries its own tile because, unlike the tray glyph, it has to hold up in the Start menu
    /// and on a shortcut against a background of any colour.
    /// </summary>
    public static class AppIconRenderer
    {
        private static readonly Color TileTop = Color.FromArgb(0xFF, 0x2D, 0x2F, 0x34);
        private static readonly Color TileBottom = Color.FromArgb(0xFF, 0x1B, 0x1C, 0x1F);
        private static readonly Color Accent = Color.FromArgb(0xFF, 122, 212, 255);

        public static Bitmap RenderTile(int size)
        {
            if (size < 16) size = 16;

            var bitmap = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                DrawTile(g, size);

                // The sign sits in the middle of the tile, at two thirds of its size.
                float scale = size / 32f * 0.68f;
                g.TranslateTransform(size * 0.16f, size * 0.15f);
                g.ScaleTransform(scale, scale);
                TrayIconRenderer.DrawMonitor(g, Accent, 2.6f);
                using (var brush = new SolidBrush(Accent))
                    g.FillEllipse(brush, 11.5f, 9f, 9f, 9f);
            }
            return bitmap;
        }

        private static void DrawTile(Graphics g, int size)
        {
            var bounds = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
            using (GraphicsPath path = IconGeometry.RoundedRectangle(bounds, size * 0.22f))
            using (var fill = new LinearGradientBrush(
                new PointF(0, 0), new PointF(0, size), TileTop, TileBottom))
            {
                g.FillPath(fill, path);
            }
        }
    }
}
