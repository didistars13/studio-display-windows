using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// A critically damped spring: glides a value to a target and settles without overshoot.
    ///
    /// Supplies the acceleration and deceleration that stepping straight to a computed position
    /// lacks, and because the target may move mid-flight, a subject who keeps moving produces one
    /// continuous glide instead of a series of steps.
    ///
    /// The standard closed-form solution, which is unconditionally stable at any time step - ticks
    /// occasionally arrive late under load.
    /// </summary>
    public sealed class DampedSpring
    {
        private double _value;
        private double _velocity;

        public DampedSpring(double initialValue)
        {
            _value = initialValue;
        }

        public double Value { get { return _value; } }

        public double Velocity { get { return _velocity; } }

        public void Reset(double value)
        {
            _value = value;
            _velocity = 0;
        }

        /// <summary>
        /// Advances toward <paramref name="target"/>. <paramref name="smoothTime"/> is roughly how
        /// long the journey takes; <paramref name="maxSpeed"/> caps units per second, keeping a
        /// large jump from becoming a whip-pan.
        /// </summary>
        public double Advance(double target, double smoothTime, double maxSpeed, double deltaSeconds)
        {
            if (deltaSeconds <= 0)
                return _value;

            if (smoothTime <= 0.0001)
            {
                _value = target;
                _velocity = 0;
                return _value;
            }

            // omega is the natural frequency; the polynomial is a stable rational approximation of
            // e^-x.
            double omega = 2.0 / smoothTime;
            double x = omega * deltaSeconds;
            double decay = 1.0 / (1.0 + x + 0.48 * x * x + 0.235 * x * x * x);

            double change = _value - target;

            if (maxSpeed > 0)
            {
                double limit = maxSpeed * smoothTime;
                if (change > limit) change = limit;
                if (change < -limit) change = -limit;
            }

            double adjustedTarget = _value - change;
            double temp = (_velocity + omega * change) * deltaSeconds;
            _velocity = (_velocity - omega * temp) * decay;
            double result = adjustedTarget + (change + temp) * decay;

            // Guard against creeping past the target on a very long step.
            if ((target - _value > 0) == (result > target))
            {
                result = target;
                _velocity = 0;
            }

            _value = result;
            return _value;
        }
    }
}
