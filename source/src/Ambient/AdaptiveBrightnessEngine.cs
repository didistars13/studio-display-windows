using System;
using Gaffer.Brightness;

namespace Gaffer.Ambient
{
    /// <summary>
    /// Drives brightness from ambient light: sample, smooth, map through the curve, apply the
    /// learned preference, then write only if the change clears the deadband.
    ///
    /// Clock-free - the caller supplies elapsed time to <see cref="Tick"/> - so the control loop is
    /// deterministic in tests and the app picks its own cadence.
    /// </summary>
    public sealed class AdaptiveBrightnessEngine
    {
        private const double ExternalChangeToleranceNits = 2.0;

        private readonly BrightnessService _brightness;
        private readonly IAmbientLightSensor _sensor;
        private readonly AdaptiveOptions _options;

        private LuxSmoother _smoother;
        private BrightnessDeadband _deadband;

        private AdaptiveCurve _curve;
        private double _pauseRemaining;
        private double _lastAppliedNits;
        private bool _hasApplied;

        public AdaptiveBrightnessEngine(
            BrightnessService brightness,
            IAmbientLightSensor sensor,
            AdaptiveCurve curve,
            AdaptiveOptions options)
        {
            if (brightness == null) throw new ArgumentNullException("brightness");
            if (sensor == null) throw new ArgumentNullException("sensor");

            _brightness = brightness;
            _sensor = sensor;
            _options = options ?? new AdaptiveOptions();
            _curve = curve ?? AdaptiveCurve.CreateDefault();
            _smoother = new LuxSmoother(_options.RiseSeconds, _options.FallSeconds);
            _deadband = new BrightnessDeadband(_options.RelativeDeadband, _options.MinimumNitsStep);
        }

        public event EventHandler Updated;

        public bool IsEnabled { get; private set; }

        public bool SensorAvailable { get { return _sensor.IsAvailable; } }

        /// <summary>
        /// Whether the sensor is producing new samples. A sensor can be present and answer readings
        /// while never updating them, in which case adaptive mode is holding a value from startup and
        /// should say so rather than looking like it is tracking the room.
        /// </summary>
        public bool SensorReporting
        {
            get
            {
                var reporting = _sensor as IReportingAmbientLightSensor;
                return reporting == null || reporting.IsReporting;
            }
        }

        /// <summary>Most recent raw sensor sample, in lux.</summary>
        public double Lux { get; private set; }

        /// <summary>Smoothed illuminance actually feeding the curve.</summary>
        public double SmoothedLux { get { return _smoother.HasValue ? _smoother.Value : double.NaN; } }

        /// <summary>Luminance adaptive mode currently wants, in nits.</summary>
        public double TargetNits { get; private set; }

        /// <summary>Learned preference in stops; positive means the user likes it brighter than the curve.</summary>
        public double OffsetEv { get; set; }

        public bool IsPaused { get { return _pauseRemaining > 0; } }

        public AdaptiveOptions Options { get { return _options; } }

        public AdaptiveCurve Curve
        {
            get { return _curve; }
            set { _curve = value ?? AdaptiveCurve.CreateDefault(); }
        }

        /// <summary>
        /// Swaps the tuning while running. The smoother and deadband are rebuilt because their
        /// constants are fixed at construction; the smoothed illuminance is carried across so a
        /// settings change does not read as the room suddenly changing.
        /// </summary>
        public void ApplyOptions(AdaptiveOptions options)
        {
            if (options == null)
                return;

            _options.CopyFrom(options);

            double carried = _smoother.HasValue ? _smoother.Value : double.NaN;
            _smoother = new LuxSmoother(_options.RiseSeconds, _options.FallSeconds);
            if (!double.IsNaN(carried))
                _smoother.Reset(carried);

            _deadband = new BrightnessDeadband(_options.RelativeDeadband, _options.MinimumNitsStep);
        }

        public void Enable()
        {
            if (IsEnabled)
                return;

            IsEnabled = true;
            _pauseRemaining = 0;
            _hasApplied = false;

            // Start from the room as it is now rather than ramping up from nothing.
            double lux = _sensor.ReadLux();
            if (!double.IsNaN(lux))
            {
                Lux = lux;
                _smoother.Reset(lux);
            }

            Apply(immediate: false);
            Raise();
        }

        public void Disable()
        {
            if (!IsEnabled)
                return;
            IsEnabled = false;
            _pauseRemaining = 0;
            Raise();
        }

        public void Toggle()
        {
            if (IsEnabled) Disable();
            else Enable();
        }

        /// <summary>One step of the control loop. <paramref name="deltaSeconds"/> is wall time since the last call.</summary>
        public void Tick(double deltaSeconds)
        {
            if (!IsEnabled)
                return;

            double lux = _sensor.ReadLux();
            if (double.IsNaN(lux))
            {
                Raise();
                return;
            }

            Lux = lux;
            _smoother.Update(lux, deltaSeconds);

            DetectManualOverride();

            if (_pauseRemaining > 0)
            {
                _pauseRemaining = Math.Max(0, _pauseRemaining - deltaSeconds);
                Raise();
                return;
            }

            Apply(immediate: false);
            Raise();
        }

        /// <summary>
        /// Holds adaptive corrections off without learning anything - used while a slider drag is
        /// still in flight, where intermediate positions are not a considered preference.
        /// </summary>
        public void PauseForUser()
        {
            _pauseRemaining = _options.PauseAfterUserSeconds;
        }

        /// <summary>
        /// Records that the user chose a luminance, turning it into a lasting preference and
        /// holding adaptive corrections off for a moment so the two never tug against each other.
        /// </summary>
        public void NoteUserPreference(double nits)
        {
            _pauseRemaining = _options.PauseAfterUserSeconds;

            if (!IsEnabled || !_smoother.HasValue)
                return;

            double curveNits = _curve.NitsForLux(_smoother.Value);
            OffsetEv = AdaptiveOffset.FromPreference(nits, curveNits, _options.OffsetLimitEv);

            // Re-baseline from what the display actually reports rather than from the requested
            // value. The two can differ - by rounding, by clamping, or because the caller learned a
            // preference without writing it - and treating a stale baseline as an external change
            // would immediately unlearn the preference just recorded.
            SyncBaseline();
            Raise();
        }

        public void ResetOffset()
        {
            OffsetEv = 0;
            _pauseRemaining = 0;
            if (IsEnabled)
                Apply(immediate: false);
            Raise();
        }

        /// <summary>Recomputes and writes the target immediately, ignoring the deadband.</summary>
        public void Reapply()
        {
            if (IsEnabled)
                Apply(immediate: true);
        }

        private void Apply(bool immediate)
        {
            if (!_smoother.HasValue)
                return;

            double target = ResolveTargetNits();
            TargetNits = target;

            uint raw;
            if (!_brightness.TryReadRaw(out raw))
                return;

            double currentNits = _brightness.RawToNits(raw);
            if (!immediate && !_deadband.ShouldApply(target, currentNits))
                return;

            if (_brightness.SetNits(target, _options.FadeMilliseconds, BrightnessOrigin.Adaptive))
            {
                _lastAppliedNits = _brightness.Nits;
                _hasApplied = true;
            }
        }

        private double ResolveTargetNits()
        {
            double curveNits = _curve.NitsForLux(_smoother.Value);
            double adjusted = AdaptiveOffset.Apply(curveNits, OffsetEv);

            double floor = Math.Max(_options.MinNits, _brightness.MinNits);
            double ceiling = _options.MaxNits;
            if (_brightness.MaxNits > 0)
                ceiling = Math.Min(ceiling, _brightness.MaxNits);
            if (ceiling < floor)
                ceiling = floor;

            return BrightnessScale.Clamp(adjusted, floor, ceiling);
        }

        /// <summary>
        /// Safety net for brightness changed behind our back - Apple's own controls, another
        /// utility, a hotkey we did not handle. Treated exactly like a manual preference.
        /// </summary>
        private void DetectManualOverride()
        {
            if (!_hasApplied)
                return;

            uint raw;
            if (!_brightness.TryReadRaw(out raw))
                return;

            double currentNits = _brightness.RawToNits(raw);
            if (Math.Abs(currentNits - _lastAppliedNits) <= ExternalChangeToleranceNits)
                return;

            NoteUserPreference(currentNits);
        }

        /// <summary>Anchors the external-change detector to the display's present state.</summary>
        private void SyncBaseline()
        {
            uint raw;
            if (!_brightness.TryReadRaw(out raw))
                return;
            _lastAppliedNits = _brightness.RawToNits(raw);
            _hasApplied = true;
        }

        private void Raise()
        {
            EventHandler handler = Updated;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}
