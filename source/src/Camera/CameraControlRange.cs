using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// What a camera reports about one control. Ranges differ wildly between devices - the Studio
    /// Display's tilt spans +/-1700 while a laptop camera's spans +/-16 - so the app works in
    /// normalised 0..1 terms and converts through this.
    /// </summary>
    public sealed class CameraControlRange
    {
        public CameraControlRange(CameraProperty property, int minimum, int maximum, int step, int defaultValue, int capabilityFlags)
        {
            Property = property;
            Minimum = minimum;
            Maximum = maximum;
            Step = step < 1 ? 1 : step;
            Default = defaultValue;
            CapabilityFlags = capabilityFlags;
        }

        public CameraProperty Property { get; private set; }
        public int Minimum { get; private set; }
        public int Maximum { get; private set; }
        public int Step { get; private set; }
        public int Default { get; private set; }
        public int CapabilityFlags { get; private set; }

        public bool SupportsAuto { get { return (CapabilityFlags & CameraNative.FlagAuto) != 0; } }
        public bool SupportsManual { get { return (CapabilityFlags & CameraNative.FlagManual) != 0; } }

        public int Span { get { return Maximum - Minimum; } }

        public int Clamp(int value)
        {
            if (value < Minimum) return Minimum;
            if (value > Maximum) return Maximum;
            return value;
        }

        /// <summary>Snaps to the control's step grid, measured from the minimum.</summary>
        public int Quantise(int value)
        {
            int clamped = Clamp(value);
            if (Step <= 1)
                return clamped;
            int steps = (int)Math.Round((clamped - Minimum) / (double)Step);
            return Clamp(Minimum + steps * Step);
        }

        public double ToNormalised(int value)
        {
            if (Span <= 0)
                return 0;
            double normalised = (Clamp(value) - Minimum) / (double)Span;
            return normalised < 0 ? 0 : (normalised > 1 ? 1 : normalised);
        }

        public int FromNormalised(double normalised)
        {
            if (double.IsNaN(normalised))
                return Default;
            double bounded = normalised < 0 ? 0 : (normalised > 1 ? 1 : normalised);
            return Quantise((int)Math.Round(Minimum + bounded * Span));
        }

        /// <summary>Where the manufacturer's default sits on the 0..1 scale.</summary>
        public double NormalisedDefault { get { return ToNormalised(Default); } }
    }
}
