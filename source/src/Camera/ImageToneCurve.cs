using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// How the camera image should sit at a given ambient light level, expressed as signed offsets
    /// from each control's factory default so the same curve suits any camera's ranges.
    ///
    /// The defaults encode three judgements. In a dim room lift brightness and ease contrast, so
    /// the picture stays readable without crushing what little shadow detail the sensor caught. In
    /// a bright room pull brightness back below the factory default and firm contrast up, because
    /// auto-exposure tends to wash out. And raise backlight compensation only once the room is
    /// genuinely bright, which is when a window behind you turns you into a silhouette.
    ///
    /// The offsets are small - a tenth of the travel or so. This is assistance for a
    /// camera's own auto-exposure, not a replacement for it.
    /// </summary>
    public sealed class ImageToneCurve
    {
        private readonly Dictionary<CameraProperty, NormalisedLuxCurve> _curves;

        public ImageToneCurve(Dictionary<CameraProperty, NormalisedLuxCurve> curves)
        {
            _curves = curves;
        }

        public static ImageToneCurve CreateDefault()
        {
            return new ImageToneCurve(new Dictionary<CameraProperty, NormalisedLuxCurve>
            {
                { CameraProperty.Brightness, DefaultBrightness() },
                { CameraProperty.Contrast, DefaultContrast() },
                { CameraProperty.BacklightCompensation, DefaultBacklightCompensation() }
            });
        }

        public static NormalisedLuxCurve DefaultBrightness()
        {
            return Curve(0, 0.12, 50, 0.06, 150, 0.00, 500, -0.03, 2000, -0.05);
        }

        public static NormalisedLuxCurve DefaultContrast()
        {
            return Curve(0, -0.06, 150, 0.00, 2000, 0.06);
        }

        /// <summary>Off until the room is bright enough for a window to backlight you, then full.</summary>
        public static NormalisedLuxCurve DefaultBacklightCompensation()
        {
            return Curve(0, 0.00, 400, 0.00, 800, 1.00, 3000, 1.00);
        }

        public IEnumerable<CameraProperty> Properties { get { return _curves.Keys; } }

        public NormalisedLuxCurve CurveFor(CameraProperty property)
        {
            NormalisedLuxCurve curve;
            return _curves.TryGetValue(property, out curve) ? curve : null;
        }

        /// <summary>Signed offset from the factory default at a given ambient level, or NaN if not driven.</summary>
        public double OffsetAt(CameraProperty property, double lux)
        {
            NormalisedLuxCurve curve = CurveFor(property);
            return curve == null ? double.NaN : curve.ValueAt(lux);
        }

        /// <summary>Resolves the offset against a specific control's range and default position.</summary>
        public double TargetFor(CameraProperty property, double lux, CameraControlRange range)
        {
            if (range == null)
                return double.NaN;
            double offset = OffsetAt(property, lux);
            if (double.IsNaN(offset))
                return double.NaN;

            double target = range.NormalisedDefault + offset;
            return target < 0 ? 0 : (target > 1 ? 1 : target);
        }

        private static NormalisedLuxCurve Curve(params double[] pairs)
        {
            var anchors = new List<KeyValuePair<double, double>>();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                anchors.Add(new KeyValuePair<double, double>(pairs[i], pairs[i + 1]));
            return new NormalisedLuxCurve(anchors);
        }
    }
}
