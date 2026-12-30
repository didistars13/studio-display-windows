using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// A long exponential average of the subject's position: where they sit, not where they are.
    ///
    /// An excursion contributes in proportion to its duration, so a brief lean barely moves the
    /// average while a change of seat converges on it. Drives the decision to move, so gesturing
    /// cannot trigger one.
    /// </summary>
    public sealed class RestingAnchor
    {
        private readonly double _timeConstant;
        private double _x;
        private double _y;

        public RestingAnchor(double timeConstantSeconds)
        {
            _timeConstant = Math.Max(0, timeConstantSeconds);
        }

        public bool HasValue { get; private set; }

        public double X { get { return _x; } }
        public double Y { get { return _y; } }

        /// <summary>How far the resting position is from where the subject ought to sit.</summary>
        public double Offset { get { return Math.Max(Math.Abs(_x), Math.Abs(_y)); } }

        public void Observe(double x, double y, double deltaSeconds)
        {
            if (!HasValue)
            {
                SnapTo(x, y);
                return;
            }

            double alpha = SmoothingFactor(deltaSeconds);
            _x += alpha * (x - _x);
            _y += alpha * (y - _y);
        }

        /// <summary>
        /// Declares a resting position outright, discarding the average. Called when a correction
        /// completes: carrying the pre-move average over would ask for the same correction again.
        /// </summary>
        public void SnapTo(double x, double y)
        {
            _x = x;
            _y = y;
            HasValue = true;
        }

        public void Clear()
        {
            HasValue = false;
            _x = 0;
            _y = 0;
        }

        private double SmoothingFactor(double deltaSeconds)
        {
            if (_timeConstant <= 0 || deltaSeconds <= 0)
                return 1.0;
            return 1.0 - Math.Exp(-deltaSeconds / _timeConstant);
        }
    }
}
