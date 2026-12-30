using System.Windows;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// A still, cool gradient for the switch that promises stillness. Nothing animates.
    /// </summary>
    public static class CalmBrush
    {
        public static LinearGradientBrush CreateStill()
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x3F, 0x6E, 0x93), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x55, 0x96, 0xA0), 1.0));
            return brush;
        }
    }
}
