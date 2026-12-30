using System;

namespace Gaffer.Brightness
{
    public enum BrightnessCurve
    {
        /// <summary>Perceptual power curve. Slider position feels evenly spaced to the eye.</summary>
        Gamma,
        /// <summary>Slider position maps straight to luminance.</summary>
        Linear,
        /// <summary>Constant ratio per step; very fine control at the dim end.</summary>
        Logarithmic
    }

    /// <summary>
    /// Pure conversions between a 0..1 UI level and the display's raw luminance units. No device
    /// access, no state - this is the piece worth unit testing.
    /// </summary>
    public static class BrightnessScale
    {
        public const double DefaultGamma = 2.2;

        public static double ToLevel(double raw, int min, int max, BrightnessCurve curve, double gamma)
        {
            if (max <= min)
                return 0.0;

            double clamped = Clamp(raw, min, max);
            double fraction = (clamped - min) / (max - min);

            switch (curve)
            {
                case BrightnessCurve.Linear:
                    return Clamp01(fraction);
                case BrightnessCurve.Logarithmic:
                    return min <= 0
                        ? Clamp01(fraction)
                        : Clamp01(Math.Log(clamped / min) / Math.Log((double)max / min));
                default:
                    return Clamp01(Math.Pow(fraction, 1.0 / SafeGamma(gamma)));
            }
        }

        public static double ToRaw(double level, int min, int max, BrightnessCurve curve, double gamma)
        {
            if (max <= min)
                return min;

            double clamped = Clamp01(level);

            switch (curve)
            {
                case BrightnessCurve.Linear:
                    return min + clamped * (max - min);
                case BrightnessCurve.Logarithmic:
                    return min <= 0
                        ? min + clamped * (max - min)
                        : min * Math.Pow((double)max / min, clamped);
                default:
                    return min + Math.Pow(clamped, SafeGamma(gamma)) * (max - min);
            }
        }

        /// <summary>Round-trip helper: nudge a level by a delta and clamp to the slider domain.</summary>
        public static double Step(double level, double delta)
        {
            return Clamp01(level + delta);
        }

        public static double Clamp01(double value)
        {
            return Clamp(value, 0.0, 1.0);
        }

        public static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value)) return min;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static double SafeGamma(double gamma)
        {
            return gamma < 0.1 ? 0.1 : (gamma > 10.0 ? 10.0 : gamma);
        }
    }
}
