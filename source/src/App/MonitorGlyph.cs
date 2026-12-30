using System.Windows;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// The little screen on a stand that was Studio Lid's sign, drawn the same way: an outline,
    /// and a dot in its middle while the laptop is being kept awake.
    /// </summary>
    public sealed class MonitorGlyph : FrameworkElement
    {
        public MonitorGlyph()
        {
            Width = 32;
            Height = 32;
            SnapsToDevicePixels = true;
        }

        public Brush Stroke { get; set; }
        public Brush Dot { get; set; }
        public bool ShowDot { get; set; }

        protected override void OnRender(DrawingContext context)
        {
            if (Stroke == null)
                return;
            var pen = new Pen(Stroke, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            context.DrawRoundedRectangle(null, pen, new Rect(2, 4, 28, 19), 1.5, 1.5);
            context.DrawLine(pen, new Point(16, 23), new Point(16, 28));
            context.DrawLine(pen, new Point(9, 28), new Point(23, 28));
            if (ShowDot && Dot != null)
                context.DrawEllipse(Dot, null, new Point(16, 13.5), 4, 4);
        }
    }
}
