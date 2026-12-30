using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gaffer.Ambient
{
    public struct AdaptiveAnchor
    {
        public AdaptiveAnchor(double lux, double nits)
        {
            Lux = lux;
            Nits = nits;
        }

        public double Lux;
        public double Nits;
    }

    /// <summary>
    /// Maps ambient lux to a target screen luminance through a small table of anchor points.
    ///
    /// Interpolation happens in log-lux / log-nits space. Both quantities span orders of magnitude
    /// and both are perceived roughly logarithmically, so a straight line there is a smooth,
    /// natural ramp - where interpolating linearly would lurch through the dim end.
    ///
    /// Pure and monotonic by construction (anchors are sorted and clamped at both ends).
    /// </summary>
    public sealed class AdaptiveCurve
    {
        private readonly List<AdaptiveAnchor> _anchors;

        public AdaptiveCurve(IEnumerable<AdaptiveAnchor> anchors)
        {
            _anchors = new List<AdaptiveAnchor>(anchors);
            _anchors.Sort((a, b) => a.Lux.CompareTo(b.Lux));
            if (_anchors.Count == 0)
                throw new ArgumentException("An adaptive curve needs at least one anchor.", "anchors");
            EnforceMonotonicNits();
        }

        /// <summary>
        /// Defaults tuned for a 600-nit desktop display at arm's length: comfortable in a dark room
        /// without being a lamp, and able to reach full output in direct daylight.
        /// </summary>
        public static AdaptiveCurve CreateDefault()
        {
            return new AdaptiveCurve(new[]
            {
                new AdaptiveAnchor(0, 20),        // unlit room
                new AdaptiveAnchor(10, 45),       // late evening, one lamp
                new AdaptiveAnchor(50, 90),       // dim living room
                new AdaptiveAnchor(150, 150),     // typical office
                new AdaptiveAnchor(400, 250),     // bright office
                new AdaptiveAnchor(1000, 380),    // overcast daylight indoors
                new AdaptiveAnchor(3000, 500),    // sunlit room
                new AdaptiveAnchor(10000, 600)    // direct sun on the desk
            });
        }

        public IList<AdaptiveAnchor> Anchors { get { return _anchors.AsReadOnly(); } }

        public double MinNits { get { return _anchors[0].Nits; } }

        public double MaxNits { get { return _anchors[_anchors.Count - 1].Nits; } }

        public double NitsForLux(double lux)
        {
            double x = LogLux(lux);

            if (x <= LogLux(_anchors[0].Lux))
                return _anchors[0].Nits;

            for (int i = 1; i < _anchors.Count; i++)
            {
                double upper = LogLux(_anchors[i].Lux);
                if (x > upper)
                    continue;

                double lower = LogLux(_anchors[i - 1].Lux);
                double span = upper - lower;
                double t = span <= 0 ? 1.0 : (x - lower) / span;

                double logNits = Lerp(Math.Log10(_anchors[i - 1].Nits), Math.Log10(_anchors[i].Nits), t);
                return Math.Pow(10, logNits);
            }

            return _anchors[_anchors.Count - 1].Nits;
        }

        /// <summary>Serialises as "lux:nits,lux:nits,..." so the settings file stays hand-editable.</summary>
        public string Format()
        {
            var text = new StringBuilder();
            for (int i = 0; i < _anchors.Count; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(_anchors[i].Lux.ToString("0.##", CultureInfo.InvariantCulture));
                text.Append(':');
                text.Append(_anchors[i].Nits.ToString("0.##", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        /// <summary>
        /// Reads a spec, falling back to the default when it yields nothing usable. Forgiving
        /// because it parses a hand-edited file, where the sane response to a typo is to keep
        /// working.
        /// </summary>
        public static AdaptiveCurve Parse(string spec)
        {
            AdaptiveCurve parsed;
            return TryParse(spec, out parsed) ? parsed : CreateDefault();
        }

        /// <summary>
        /// Reads a spec and says whether it actually described a curve. Used where silence would be
        /// wrong - a settings field that accepted nonsense and quietly used the default would be
        /// showing the user something untrue.
        /// </summary>
        public static bool TryParse(string spec, out AdaptiveCurve curve)
        {
            curve = null;
            if (string.IsNullOrEmpty(spec))
                return false;

            var anchors = new List<AdaptiveAnchor>();
            foreach (string pair in spec.Split(','))
            {
                string[] parts = pair.Split(':');
                double lux, nits;
                if (parts.Length != 2) return false;
                if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lux)) return false;
                if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out nits)) return false;
                if (nits <= 0) return false;
                anchors.Add(new AdaptiveAnchor(Math.Max(0, lux), nits));
            }

            if (anchors.Count == 0)
                return false;

            curve = new AdaptiveCurve(anchors);
            return true;
        }

        /// <summary>Compresses the whole curve toward or away from a ceiling, preserving shape.</summary>
        public AdaptiveCurve ScaledToMax(double maxNits)
        {
            if (maxNits <= 0 || MaxNits <= 0)
                return this;

            double factor = maxNits / MaxNits;
            var scaled = new List<AdaptiveAnchor>(_anchors.Count);
            foreach (AdaptiveAnchor anchor in _anchors)
                scaled.Add(new AdaptiveAnchor(anchor.Lux, anchor.Nits * factor));
            return new AdaptiveCurve(scaled);
        }

        /// <summary>log10(lux + 1) keeps zero lux finite and preserves ordering.</summary>
        private static double LogLux(double lux)
        {
            return Math.Log10(Math.Max(0, lux) + 1.0);
        }

        private static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        private void EnforceMonotonicNits()
        {
            for (int i = 1; i < _anchors.Count; i++)
            {
                if (_anchors[i].Nits < _anchors[i - 1].Nits)
                    _anchors[i] = new AdaptiveAnchor(_anchors[i].Lux, _anchors[i - 1].Nits);
            }
        }
    }
}
