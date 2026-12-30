namespace Gaffer.Camera
{
    /// <summary>Tuning for face-following. Every value is settings-file overridable.</summary>
    public sealed class AutoFramingOptions
    {
        public AutoFramingOptions()
        {
            EnterDeadband = 0.10;
            ExitDeadband = 0.025;
            DwellSeconds = 0.35;
            TargetFaceHeight = 0.36;
            ZoomDeadband = 0.05;
            ClipMargin = 0.46;
            VerticalBias = -0.04;
            EdgeMargin = 0.10;
            TargetGain = 0.6;
            ReachHeadroom = 1.4;
            SmoothTimeSeconds = 0.9;
            ZoomSmoothTimeSeconds = 1.6;
            MaxSpeedFraction = 0.5;
            FaceSmoothingSeconds = 0.25;
            FaceHeightSmoothingSeconds = 2.0;
            WorkingZoomFraction = 0.25;
            LostFaceSeconds = 6.0;
            CoastSeconds = 1.5;
            StaleObservationSeconds = 2.0;
            ReturnSmoothTimeSeconds = 2.0;
            RefineCalibration = true;

            // Defaults for the still style, set so that leaving MotionStyle alone leaves the
            // continuous behaviour unchanged: no quiet period, no stillness requirement, no
            // reachable escape threshold.
            MotionStyle = FramingMotionStyle.Continuous;
            RestingSeconds = 0;
            SettleSpeed = 0;
            SettleWindowSeconds = 0.5;
            HoldSeconds = 0;
            MaxCorrectionSeconds = 0;
            EscapeError = 1.0;
        }

        /// <summary>
        /// How far off centre a face must drift, as a fraction of the frame, before the camera
        /// commits to moving. Generous, because reacting to every shift is what makes tracking feel
        /// nervous.
        /// </summary>
        public double EnterDeadband { get; set; }

        /// <summary>
        /// Once moving, keep going until this much closer to centre. A lower exit than entry
        /// threshold stops the camera oscillating in and out of the dead zone.
        /// </summary>
        public double ExitDeadband { get; set; }

        /// <summary>How long the subject must stay outside the dead zone before the camera commits.</summary>
        public double DwellSeconds { get; set; }

        /// <summary>
        /// Desired face height as a fraction of frame height - the tightness of the shot. 0.36 is a
        /// head-and-shoulders portrait; lower is wider, higher is a close-up.
        /// </summary>
        public double TargetFaceHeight { get; set; }

        /// <summary>How close the subject may come to the frame edge before zoom stops tightening.</summary>
        public double ClipMargin { get; set; }

        /// <summary>Relative tolerance on face height before zoom re-targets.</summary>
        public double ZoomDeadband { get; set; }

        /// <summary>
        /// Where to put the face vertically, relative to centre. Slightly negative: conventional
        /// framing sits the eyes above the midline.
        /// </summary>
        public double VerticalBias { get; set; }

        /// <summary>
        /// How close a face may come to the frame edge before the view widens to keep them in, the
        /// way Center Stage expands when someone reaches the edge.
        /// </summary>
        public double EdgeMargin { get; set; }

        /// <summary>
        /// Fraction of the computed correction aimed for. Below 1 because the loop closes through
        /// the camera's own output: if the assumed units-per-offset scale is too large, a gain near
        /// 1 diverges. This leaves room for the estimate to be wrong by a factor of two and still
        /// settle.
        /// </summary>
        public double TargetGain { get; set; }

        /// <summary>
        /// Multiple of the current offset the axis should be able to reach before zoom stops
        /// tightening. Above 1 so there is margin left to follow further movement.
        /// </summary>
        public double ReachHeadroom { get; set; }

        /// <summary>Roughly how long a pan or tilt takes to complete. The main "feel" control.</summary>
        public double SmoothTimeSeconds { get; set; }

        /// <summary>Zoom glides more slowly than pan; a fast zoom is far more noticeable.</summary>
        public double ZoomSmoothTimeSeconds { get; set; }

        /// <summary>Speed cap as a fraction of an axis range per second, so nothing whip-pans.</summary>
        public double MaxSpeedFraction { get; set; }

        /// <summary>Time constant for filtering detector jitter out of the face position.</summary>
        public double FaceSmoothingSeconds { get; set; }

        /// <summary>Time constant for face size, which is far noisier and drives zoom.</summary>
        public double FaceHeightSmoothingSeconds { get; set; }

        /// <summary>
        /// Minimum zoom to hold while following, as a fraction into the zoom range. Digital pan and
        /// tilt only have somewhere to move once the crop is inside the sensor.
        /// </summary>
        public double WorkingZoomFraction { get; set; }

        /// <summary>How long to wait after a face vanishes before returning to the start framing.</summary>
        public double LostFaceSeconds { get; set; }

        /// <summary>
        /// How long a detection may drop out while the subject is still treated as present and all
        /// tracking state is kept.
        ///
        /// Looking down at notes, drinking, and turning towards another screen all lose a frontal face
        /// detector for a moment. Rebuilding the filters on each of those is what makes the shot lurch
        /// when the face reappears, so the gap is coasted through instead.
        /// </summary>
        public double CoastSeconds { get; set; }

        /// <summary>Sightings older than this are ignored - capture may have stalled.</summary>
        public double StaleObservationSeconds { get; set; }

        /// <summary>Time constant for the return to the start framing, slower than a correction.</summary>
        public double ReturnSmoothTimeSeconds { get; set; }

        /// <summary>
        /// Whether to keep measuring the axis constants from ordinary corrections.
        /// </summary>
        public bool RefineCalibration { get; set; }

        /// <summary>Whether to track continuously or hold the shot and move in discrete steps.</summary>
        public FramingMotionStyle MotionStyle { get; set; }

        /// <summary>
        /// Time constant for the resting position - the window over which "where they usually are"
        /// is worked out. Longer discounts gestures more heavily and takes longer to believe a real
        /// move.
        /// </summary>
        public double RestingSeconds { get; set; }

        /// <summary>
        /// Speed, in frames per second, below which the subject counts as being at rest. Zero means
        /// no stillness is required before moving.
        /// </summary>
        public double SettleSpeed { get; set; }

        /// <summary>Averaging window for that speed estimate.</summary>
        public double SettleWindowSeconds { get; set; }

        /// <summary>How long the shot is held perfectly still after a move completes.</summary>
        public double HoldSeconds { get; set; }

        /// <summary>
        /// Cap on how long one move may take before it is treated as done. A backstop: a correction
        /// normally ends because it arrived or stopped making progress. Zero means uncapped.
        /// </summary>
        public double MaxCorrectionSeconds { get; set; }

        /// <summary>
        /// Live offset at which restraint is abandoned and the camera corrects immediately, so
        /// holding still never costs the subject the frame.
        /// </summary>
        public double EscapeError { get; set; }

        /// <summary>
        /// Tracking tuned for the people watching: the same framing, reached with far less visible
        /// motion.
        ///
        /// The trade is accuracy at any instant for long stretches of a static shot. Decisions come
        /// from where the subject rests rather than where they are, a move additionally waits for
        /// them to stop, the shot is then locked for a few seconds, and zoom rides along with a pan
        /// rather than moving on its own schedule.
        ///
        /// The requested tightness is untouched - this changes when the camera moves, not how the
        /// shot is composed - and <see cref="EscapeError"/> still corrects anyone about to leave
        /// the frame.
        /// </summary>
        public static AutoFramingOptions CreateCalm(double targetFaceHeight)
        {
            return new AutoFramingOptions
            {
                MotionStyle = FramingMotionStyle.SettleAndHold,

                // Applied to the resting position, not the live one, so it is not comparable to the
                // continuous dead zone: exceeding it means the subject has settled this far off
                // centre.
                EnterDeadband = 0.11,
                ExitDeadband = 0.035,

                // The averaging window does most of the filtering; the dwell rejects the tail of a
                // lean that the average has not finished discounting.
                RestingSeconds = 1.8,
                DwellSeconds = 0.6,

                SettleSpeed = 0.07,
                SettleWindowSeconds = 0.5,
                HoldSeconds = 3.5,
                MaxCorrectionSeconds = 4.0,
                EscapeError = 0.26,

                TargetFaceHeight = targetFaceHeight,
                VerticalBias = -0.04,
                EdgeMargin = 0.12,
                ClipMargin = 0.46,

                // Wide enough that only a real change of distance - standing up, sitting back -
                // reaches it.
                ZoomDeadband = 0.14,

                // More reach headroom than usual, so a shot composed now can follow later movement
                // without re-zooming for it.
                ReachHeadroom = 1.6,

                // Higher than the continuous gain: a correction gets one window to converge in,
                // rather than an indefinite series of small ones.
                TargetGain = 0.8,

                SmoothTimeSeconds = 1.1,
                ZoomSmoothTimeSeconds = 2.0,
                MaxSpeedFraction = 0.25,

                FaceSmoothingSeconds = 0.5,
                FaceHeightSmoothingSeconds = 3.0,
                WorkingZoomFraction = 0.25,

                // Looking away should not throw the framing back to where it started; that return
                // is itself a distraction.
                LostFaceSeconds = 10.0,
                CoastSeconds = 2.5,
                StaleObservationSeconds = 2.0,
                ReturnSmoothTimeSeconds = 3.5,

                RefineCalibration = true
            };
        }

        /// <summary>Copies every value in place, so a live engine can be re-tuned without rebuilding.</summary>
        public void CopyFrom(AutoFramingOptions other)
        {
            if (other == null)
                return;

            EnterDeadband = other.EnterDeadband;
            ExitDeadband = other.ExitDeadband;
            DwellSeconds = other.DwellSeconds;
            TargetFaceHeight = other.TargetFaceHeight;
            ZoomDeadband = other.ZoomDeadband;
            VerticalBias = other.VerticalBias;
            EdgeMargin = other.EdgeMargin;
            ClipMargin = other.ClipMargin;
            ReachHeadroom = other.ReachHeadroom;
            TargetGain = other.TargetGain;
            SmoothTimeSeconds = other.SmoothTimeSeconds;
            ZoomSmoothTimeSeconds = other.ZoomSmoothTimeSeconds;
            MaxSpeedFraction = other.MaxSpeedFraction;
            FaceSmoothingSeconds = other.FaceSmoothingSeconds;
            FaceHeightSmoothingSeconds = other.FaceHeightSmoothingSeconds;
            WorkingZoomFraction = other.WorkingZoomFraction;
            LostFaceSeconds = other.LostFaceSeconds;
            StaleObservationSeconds = other.StaleObservationSeconds;
            ReturnSmoothTimeSeconds = other.ReturnSmoothTimeSeconds;
            RefineCalibration = other.RefineCalibration;
            MotionStyle = other.MotionStyle;
            CoastSeconds = other.CoastSeconds;
            RestingSeconds = other.RestingSeconds;
            SettleSpeed = other.SettleSpeed;
            SettleWindowSeconds = other.SettleWindowSeconds;
            HoldSeconds = other.HoldSeconds;
            MaxCorrectionSeconds = other.MaxCorrectionSeconds;
            EscapeError = other.EscapeError;
        }
    }
}
