using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gaffer.Camera
{
    /// <summary>
    /// Maps ambient lux to a signed offset, in -1..+1 units of a control's total travel.
    ///
    /// Offsets rather than absolute positions, because a control's neutral point is wherever the
    /// manufacturer put its default: the laptop camera defaults to contrast 32 of 0..100, so
    /// "absolute 0.5" would be a large increase rather than the no-op it looks like. An offset of
    /// zero always means "leave it where the vendor set it", on every camera.
    ///
    /// Distinct from the display's AdaptiveCurve: that interpolates in log-nits because luminance
    /// spans orders of magnitude, whereas these are already fractions of a fixed travel and are not
    /// necessarily increasing - camera brightness should come *down* as the room brightens. So
    /// interpolation is linear in the value, logarithmic only in lux, and monotonicity is not
    /// enforced.
    /// </summary>
    public sealed class NormalisedLuxCurve
    {
        private readonly List<KeyValuePair<double, double>> _anchors;

        public NormalisedLuxCurve(IEnumerable<KeyValuePair<double, double>> anchors)
        {
            _anchors = new List<KeyValuePair<double, double>>(anchors);
            _anchors.Sort((a, b) => a.Key.CompareTo(b.Key));
            if (_anchors.Count == 0)
                throw new ArgumentException("A curve needs at least one anchor.", "anchors");
        }

        public IList<KeyValuePair<double, double>> Anchors { get { return _anchors.AsReadOnly(); } }

        public double ValueAt(double lux)
        {
            double x = LogLux(lux);

            if (x <= LogLux(_anchors[0].Key))
                return ClampSigned(_anchors[0].Value);

            for (int i = 1; i < _anchors.Count; i++)
            {
                double upper = LogLux(_anchors[i].Key);
                if (x > upper)
                    continue;

                double lower = LogLux(_anchors[i - 1].Key);
                double span = upper - lower;
                double t = span <= 0 ? 1.0 : (x - lower) / span;
                return ClampSigned(_anchors[i - 1].Value + (_anchors[i].Value - _anchors[i - 1].Value) * t);
            }

            return ClampSigned(_anchors[_anchors.Count - 1].Value);
        }

        public string Format()
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<double, double> anchor in _anchors)
            {
                if (text.Length > 0)
                    text.Append(',');
                text.Append(anchor.Key.ToString("0.##", CultureInfo.InvariantCulture));
                text.Append(':');
                text.Append(anchor.Value.ToString("0.###", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        public static NormalisedLuxCurve Parse(string specification, NormalisedLuxCurve fallback)
        {
            if (string.IsNullOrEmpty(specification))
                return fallback;

            var anchors = new List<KeyValuePair<double, double>>();
            foreach (string pair in specification.Split(','))
            {
                string[] parts = pair.Split(':');
                double lux, value;
                if (parts.Length != 2) continue;
                if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lux)) continue;
                if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;
                anchors.Add(new KeyValuePair<double, double>(Math.Max(0, lux), ClampSigned(value)));
            }

            return anchors.Count == 0 ? fallback : new NormalisedLuxCurve(anchors);
        }

        private static double LogLux(double lux)
        {
            return Math.Log10(Math.Max(0, lux) + 1.0);
        }

        private static double ClampSigned(double value)
        {
            if (double.IsNaN(value)) return 0;
            if (value < -1) return -1;
            if (value > 1) return 1;
            return value;
        }
    }
}
