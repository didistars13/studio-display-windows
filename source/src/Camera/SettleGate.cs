using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// Decides when the camera may move, turning continuous correction into occasional discrete
    /// moves. Four conditions must hold:
    ///
    ///   - the subject's resting position is off centre, not just their hands;
    ///   - it has been so for the dwell period;
    ///   - they are not moving right now, so the move will not need redoing;
    ///   - the quiet period since the last move has expired.
    ///
    /// A live offset past <see cref="AutoFramingOptions.EscapeError"/> overrides all four.
    ///
    /// A move runs to completion through the normal aiming path, then latches. It also latches once
    /// the error stops improving, so a subject the crop cannot reach does not re-trigger a move
    /// every few seconds for a whole call.
    ///
    /// Clock-free and camera-free, so the policy is testable on its own.
    /// </summary>
    public sealed class SettleGate
    {
        /// <summary>Reduction in error that counts as progress.</summary>
        private const double Progress = 0.004;

        /// <summary>How long without progress before a correction is treated as finished.</summary>
        private const double StallSeconds = 1.2;

        private readonly AutoFramingOptions _options;

        private double _quietRemaining;
        private double _displacedFor;
        private double _correctingFor;
        private double _stalledFor;
        private double _bestError;

        public SettleGate(AutoFramingOptions options)
        {
            if (options == null) throw new ArgumentNullException("options");
            _options = options;
        }

        /// <summary>True while a committed move is under way.</summary>
        public bool IsCorrecting { get; private set; }

        /// <summary>True while the shot is being held still.</summary>
        public bool IsHolding { get { return !IsCorrecting && _quietRemaining > 0; } }

        /// <summary>Set for the single tick on which a move completed.</summary>
        public bool JustFinished { get; private set; }

        /// <summary>Whether the quiet period since the last move has run out.</summary>
        public bool IsQuietPeriodOver { get { return _quietRemaining <= 0; } }

        /// <summary>
        /// Advances the policy. <paramref name="restingError"/> is how far the subject's habitual
        /// position sits from where it should be; <paramref name="liveError"/> is where they are
        /// this instant; <paramref name="motionSpeed"/> is how fast they are moving, in frames per
        /// second. Returns whether the camera may aim on this tick.
        /// </summary>
        public bool Update(double restingError, double liveError, double motionSpeed, double deltaSeconds)
        {
            JustFinished = false;

            if (deltaSeconds > 0 && _quietRemaining > 0)
                _quietRemaining -= deltaSeconds;

            if (IsCorrecting)
                return ContinueCorrection(liveError, deltaSeconds);

            bool escaping = _options.EscapeError > 0 && liveError >= _options.EscapeError;
            if (!escaping && !ShouldBegin(restingError, motionSpeed, deltaSeconds))
                return false;

            IsCorrecting = true;
            _correctingFor = 0;
            _stalledFor = 0;
            _bestError = liveError;
            _displacedFor = 0;
            return true;
        }

        /// <summary>
        /// Starts a quiet period without a correction, so a change made elsewhere - a zoom
        /// adjustment - counts as the move.
        /// </summary>
        public void Hold()
        {
            IsCorrecting = false;
            _quietRemaining = _options.HoldSeconds;
            _displacedFor = 0;
        }

        public void Reset()
        {
            IsCorrecting = false;
            JustFinished = false;
            _quietRemaining = 0;
            _displacedFor = 0;
            _correctingFor = 0;
            _stalledFor = 0;
            _bestError = 0;
        }

        private bool ShouldBegin(double restingError, double motionSpeed, double deltaSeconds)
        {
            if (restingError > _options.EnterDeadband)
                _displacedFor += deltaSeconds;
            else
                _displacedFor = 0;

            bool displaced = _displacedFor >= _options.DwellSeconds;
            bool still = _options.SettleSpeed <= 0 || motionSpeed <= _options.SettleSpeed;
            return displaced && still && IsQuietPeriodOver;
        }

        private bool ContinueCorrection(double liveError, double deltaSeconds)
        {
            _correctingFor += deltaSeconds;

            if (liveError < _bestError - Progress)
            {
                _bestError = liveError;
                _stalledFor = 0;
            }
            else
            {
                _stalledFor += deltaSeconds;
            }

            bool arrived = liveError <= _options.ExitDeadband;
            bool stalled = _stalledFor >= StallSeconds;
            bool overrun = _options.MaxCorrectionSeconds > 0 && _correctingFor >= _options.MaxCorrectionSeconds;

            if (!arrived && !stalled && !overrun)
                return true;

            IsCorrecting = false;
            JustFinished = true;
            _quietRemaining = _options.HoldSeconds;
            _displacedFor = 0;
            return false;
        }
    }
}
