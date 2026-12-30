using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// Learns how far one axis actually moves the picture: the number of control units per unit of
    /// framing error, carrying its own sign.
    ///
    /// This exists because the obvious geometric model - a pan range spanning exactly the croppable
    /// margin of the sensor - is only a guess, and on real hardware it was wrong enough on the
    /// vertical axis to drive tilt into its end stop. Rather than trust the model, each correction
    /// is treated as an experiment: apply a known number of units, see how much the error actually
    /// changed, and divide. One observation yields both the scale and the direction, so no separate
    /// sign-guessing is needed.
    ///
    /// Pure: no clock, no device. The geometry only ever supplies a starting estimate.
    /// </summary>
    public sealed class AxisEstimator
    {
        /// <summary>Error change below this is indistinguishable from the subject simply moving.</summary>
        private const double MinimumObservableChange = 0.01;

        /// <summary>Weight given to a fresh measurement. Half keeps it responsive but not twitchy.</summary>
        private const double LearningRate = 0.5;

        private readonly double _span;
        private double _scale;

        public AxisEstimator(double span, double initialScale)
        {
            _span = Math.Abs(span) < 1 ? 1 : Math.Abs(span);
            _scale = Clamp(initialScale);
        }

        /// <summary>Control units per unit of framing error. Negative means the axis works inverted.</summary>
        public double Scale { get { return _scale; } }

        public bool HasLearned { get; private set; }

        /// <summary>Times in a row a correction produced no measurable change.</summary>
        public int InertCount { get; private set; }

        /// <summary>
        /// Folds in the outcome of one correction. <paramref name="appliedDelta"/> is the units
        /// actually written, and the two errors bracket it.
        /// </summary>
        public void Observe(double appliedDelta, double errorBefore, double errorAfter)
        {
            if (Math.Abs(appliedDelta) < 1)
                return;

            double change = errorAfter - errorBefore;
            if (Math.Abs(change) < MinimumObservableChange)
            {
                InertCount++;
                return;
            }

            InertCount = 0;

            // Applying +delta moved the error by `change`, so the units needed to remove one unit
            // of error is -delta/change. The sign of that is the axis direction.
            double measured = -appliedDelta / change;
            _scale = Clamp(HasLearned ? _scale * (1 - LearningRate) + measured * LearningRate : measured);
            HasLearned = true;
        }

        /// <summary>
        /// Called when the axis is jammed against a limit while the error is still large. Being at
        /// an end stop and still wrong means the correction was going the wrong way, and no further
        /// observation can teach us that - pushing harder changes nothing to measure.
        /// </summary>
        public void ReverseAfterSaturation()
        {
            _scale = -_scale;
            HasLearned = true;
            InertCount = 0;
        }

        /// <summary>Units to apply for a given error, before any per-step cap.</summary>
        public double Suggest(double error, double gain)
        {
            return error * _scale * gain;
        }

        /// <summary>
        /// Keeps the estimate physically plausible. A whole-frame error should never demand more
        /// than a few times the axis range, nor less than a fraction of it.
        /// </summary>
        private double Clamp(double scale)
        {
            if (double.IsNaN(scale) || double.IsInfinity(scale))
                return _span;

            double magnitude = Math.Abs(scale);
            double floor = _span * 0.1;
            double ceiling = _span * 3.0;

            if (magnitude < floor) magnitude = floor;
            if (magnitude > ceiling) magnitude = ceiling;

            return scale < 0 ? -magnitude : magnitude;
        }
    }
}
