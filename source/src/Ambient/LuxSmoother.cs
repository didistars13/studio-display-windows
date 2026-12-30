using System;

namespace Gaffer.Ambient
{
    /// <summary>
    /// Asymmetric exponential smoother for ambient light.
    ///
    /// Two time constants, because the eye is not symmetric: when the room gets brighter a dim
    /// screen is immediately hard to read, so we follow quickly; when the room gets darker a bright
    /// screen is merely bright, so we follow slowly. The slow release also swallows transients - a
    /// hand passing over the sensor, a car's headlights - without a visible dip.
    ///
    /// Pure and frame-rate independent: the smoothing factor is derived from elapsed time, so a 200
    /// ms tick and a 2 s tick converge identically.
    /// </summary>
    public sealed class LuxSmoother
    {
        private readonly double _riseSeconds;
        private readonly double _fallSeconds;

        private double _value;

        public LuxSmoother(double riseSeconds, double fallSeconds)
        {
            _riseSeconds = Math.Max(0, riseSeconds);
            _fallSeconds = Math.Max(0, fallSeconds);
        }

        public bool HasValue { get; private set; }

        public double Value { get { return _value; } }

        public void Reset(double lux)
        {
            _value = Math.Max(0, lux);
            HasValue = true;
        }

        public double Update(double lux, double deltaSeconds)
        {
            double target = Math.Max(0, lux);

            if (!HasValue)
            {
                Reset(target);
                return _value;
            }

            double tau = target > _value ? _riseSeconds : _fallSeconds;
            double alpha = SmoothingFactor(tau, deltaSeconds);
            _value += alpha * (target - _value);
            return _value;
        }

        /// <summary>Exponential step for a first-order lag: 1 - e^(-dt/tau), saturating at 1.</summary>
        internal static double SmoothingFactor(double tau, double deltaSeconds)
        {
            if (tau <= 0 || deltaSeconds <= 0)
                return 1.0;
            return 1.0 - Math.Exp(-deltaSeconds / tau);
        }
    }
}
