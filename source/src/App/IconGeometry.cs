using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Gaffer.App
{
    /// <summary>
    /// The shared mark: a ring with an arc filled in proportion to brightness, and a solid centre.
    /// The tray glyph and the application icon are the same drawing in different clothes.
    ///
    /// Every proportion is a fraction of the icon size, so it is drawn rather than scaled and stays
    /// crisp at every size Windows asks for.
    /// </summary>
    internal static class IconGeometry
    {
        /// <summary>Sweep of a full dial. A complete ring reads more cleanly at 16px than a gapped one.</summary>
        private const float FullSweep = 360f;

        private const float RingRadius = 0.33f;
        private const float RingStroke = 0.095f;
        private const float CentreRadius = 0.095f;

        public static void DrawDial(Graphics g, int size, float level, Color mark, Color track, Color centre)
        {
            float clamped = level < 0 ? 0 : (level > 1 ? 1 : level);
            float radius = size * RingRadius;
            float stroke = Math.Max(1.15f, size * RingStroke);
            var bounds = new RectangleF(size / 2f - radius, size / 2f - radius, radius * 2, radius * 2);

            using (var trackPen = new Pen(track, stroke))
                g.DrawEllipse(trackPen, bounds);

            if (clamped > 0.01f)
            {
                using (var pen = new Pen(mark, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, bounds, -90f, FullSweep * clamped);
                }
            }

            float dot = Math.Max(1.15f, size * CentreRadius);
            using (var brush = new SolidBrush(centre))
                g.FillEllipse(brush, size / 2f - dot, size / 2f - dot, dot * 2, dot * 2);
        }

        /// <summary>Diagonal stroke over the mark, for a display that is not there.</summary>
        public static void DrawSlash(Graphics g, int size, Color colour)
        {
            using (var pen = new Pen(colour, Math.Max(1.15f, size * 0.075f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, size * 0.24f, size * 0.76f, size * 0.76f, size * 0.24f);
            }
        }

        public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
        {
            float diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
