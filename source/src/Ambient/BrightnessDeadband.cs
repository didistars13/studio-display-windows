using System;

namespace Gaffer.Ambient
{
    /// <summary>
    /// Decides whether a new target is worth acting on.
    ///
    /// Two gates, both of which must open. The relative gate means "don't chase noise" - the
    /// ambient sensor jitters a few percent even in a still room, and a display that keeps nudging
    /// itself is more distracting than one that is slightly wrong. The absolute gate stops sub-nit
    /// writes at the dim end, where a small relative change is invisible.
    ///
    /// Pure: no state, no clock. Same inputs, same answer.
    /// </summary>
    public sealed class BrightnessDeadband
    {
        private readonly double _relativeThreshold;
        private readonly double _minimumNitsStep;

        public BrightnessDeadband(double relativeThreshold, double minimumNitsStep)
        {
            _relativeThreshold = Math.Max(0, relativeThreshold);
            _minimumNitsStep = Math.Max(0, minimumNitsStep);
        }

        public bool ShouldApply(double targetNits, double currentNits)
        {
            double difference = Math.Abs(targetNits - currentNits);
            if (difference < _minimumNitsStep)
                return false;

            double relativeFloor = Math.Abs(currentNits) * _relativeThreshold;
            return difference >= relativeFloor;
        }
    }
}
