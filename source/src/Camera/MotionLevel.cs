using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// Smoothed speed of the subject, in frame-widths per second. Answers "have they stopped?".
    ///
    /// Speed rather than displacement, because it holds wherever the subject is: someone gesturing
    /// reads as moving whether they are centred or not, and someone who has just changed seats
    /// reads as still immediately, without waiting for an average to catch up.
    ///
    /// Fed from the filtered face position rather than raw detector output, whose per-frame jitter
    /// of a percent or two would swamp real movement.
    /// </summary>
    public sealed class MotionLevel
    {
        private readonly double _timeConstant;

        private double _lastX;
        private double _lastY;
        private double _speed;
        private bool _seeded;

        public MotionLevel(double timeConstantSeconds)
        {
            _timeConstant = Math.Max(0, timeConstantSeconds);
        }

        /// <summary>Recent average speed, in fractions of the frame per second.</summary>
        public double Speed { get { return _speed; } }

        public void Observe(double x, double y, double deltaSeconds)
        {
            if (deltaSeconds <= 0)
                return;

            if (!_seeded)
            {
                _lastX = x;
                _lastY = y;
                _seeded = true;
                return;
            }

            double dx = x - _lastX;
            double dy = y - _lastY;
            _lastX = x;
            _lastY = y;

            double instant = Math.Sqrt(dx * dx + dy * dy) / deltaSeconds;
            double alpha = SmoothingFactor(deltaSeconds);
            _speed += alpha * (instant - _speed);
        }

        public void Clear()
        {
            _seeded = false;
            _speed = 0;
        }

        private double SmoothingFactor(double deltaSeconds)
        {
            if (_timeConstant <= 0)
                return 1.0;
            return 1.0 - Math.Exp(-deltaSeconds / _timeConstant);
        }
    }
}
