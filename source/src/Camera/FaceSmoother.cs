using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// Smooths the detector's output before anything acts on it.
    ///
    /// A face detector's box jitters by a few percent every frame even on a still subject, and
    /// occasionally reports a frame or two adrift. Position and size are filtered so the spring
    /// downstream has a steady target.
    ///
    /// Frame-rate independent: the smoothing factor comes from elapsed time.
    /// </summary>
    public sealed class FaceSmoother
    {
        /// <summary>Relative change in box shape taken to mean the head has turned.</summary>
        private const double TurnTolerance = 0.18;

        /// <summary>
        /// Time constant for learning this subject's frontal box shape. Far longer than any glance, so
        /// a turn cannot become the new normal and quietly re-enable the size updates it suppresses.
        /// </summary>
        private const double ShapeTimeConstant = 15.0;

        /// <summary>
        /// After this long the turn is accepted as the new posture and size updates resume. Somebody
        /// who works at an angle all afternoon still needs their zoom to follow them.
        /// </summary>
        private const double TurnGraceSeconds = 6.0;

        private readonly double _timeConstant;
        private readonly double _heightTimeConstant;

        private double _centreX;
        private double _centreY;
        private double _height;
        private double _shape;
        private double _lastShape;
        private double _turnedFor;

        public FaceSmoother(double timeConstantSeconds, double heightTimeConstantSeconds)
        {
            _timeConstant = Math.Max(0, timeConstantSeconds);
            // Height is filtered far more slowly than position: the detector's box grows and
            // shrinks by a third frame to frame even when nobody moves, and height drives zoom.
            _heightTimeConstant = Math.Max(0, heightTimeConstantSeconds);
        }

        public bool HasValue { get; private set; }

        public double CentreX { get { return _centreX; } }
        public double CentreY { get { return _centreY; } }
        public double Height { get { return _height; } }

        public double OffsetX { get { return _centreX - 0.5; } }
        public double OffsetY { get { return _centreY - 0.5; } }

        public void Reset(FaceObservation observation)
        {
            _centreX = observation.CentreX;
            _centreY = observation.CentreY;
            _height = observation.Height;
            _shape = Shape(observation);
            _lastShape = _shape;
            _turnedFor = 0;
            HasValue = true;
        }

        /// <summary>
        /// Whether the head appears turned, judged against this subject's own usual box shape rather
        /// than an assumed constant, since detectors differ and so do faces.
        /// </summary>
        public bool IsTurned
        {
            get
            {
                if (_shape <= 0 || _lastShape <= 0)
                    return false;
                return Math.Abs(_lastShape - _shape) / _shape > TurnTolerance;
            }
        }

        /// <summary>Width relative to height. Narrows as the head turns away from the camera.</summary>
        private static double Shape(FaceObservation observation)
        {
            if (observation.Height <= 0)
                return 0;
            return observation.Width / observation.Height;
        }

        public void Clear()
        {
            HasValue = false;
        }

        public void Update(FaceObservation observation, double deltaSeconds)
        {
            if (!observation.Found)
                return;

            if (!HasValue)
            {
                Reset(observation);
                return;
            }

            double alpha = SmoothingFactor(_timeConstant, deltaSeconds);
            _centreX += alpha * (observation.CentreX - _centreX);
            _centreY += alpha * (observation.CentreY - _centreY);

            // Track the box's shape, and stop believing its size while that shape is changing.
            //
            // A face turned towards a second monitor is detected as a narrower, smaller box even though
            // the person has not moved an inch. Height drives zoom, so taken at face value a glance
            // sideways slowly zooms the camera in and then back out again. Position is still good in
            // that state, which is why only the size is held.
            double shape = Shape(observation);
            _lastShape = shape > 0 ? shape : _lastShape;

            bool turned = IsTurned;
            _turnedFor = turned ? _turnedFor + deltaSeconds : 0;
            bool suppressSize = turned && _turnedFor < TurnGraceSeconds;

            // The baseline is only learned while the head looks frontal. Letting a turn drag it would
            // make the suppression expire partway through the turn, which is exactly the shrinking
            // zoom this is here to prevent.
            if (shape > 0 && !suppressSize)
            {
                double shapeAlpha = SmoothingFactor(ShapeTimeConstant, deltaSeconds);
                _shape = _shape <= 0 ? shape : _shape + shapeAlpha * (shape - _shape);
            }

            if (!suppressSize)
            {
                double heightAlpha = SmoothingFactor(_heightTimeConstant, deltaSeconds);
                _height += heightAlpha * (observation.Height - _height);
            }
        }

        private static double SmoothingFactor(double timeConstant, double deltaSeconds)
        {
            if (timeConstant <= 0 || deltaSeconds <= 0)
                return 1.0;
            return 1.0 - Math.Exp(-deltaSeconds / timeConstant);
        }
    }
}
