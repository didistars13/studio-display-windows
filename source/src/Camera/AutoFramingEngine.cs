using System;
using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// Keeps the camera framed on a face.
    ///
    /// Aiming and motion are separate, and neither is a control loop. Aiming is a direct
    /// calculation: a digital crop cannot move the subject on the sensor, so once the axis constant
    /// is measured the correct crop position is known in one step - no loop gain, nothing to
    /// oscillate. Motion is a critically damped spring driving that position at video rate.
    ///
    /// Around those sits the restraint: a dead zone with a dwell, so shifting in a chair is
    /// ignored.
    ///
    /// Clock-free - the caller supplies elapsed time - so the whole thing is deterministic in
    /// tests.
    /// </summary>
    public sealed class AutoFramingEngine
    {
        private const double ProbeFraction = 0.22;
        private const double ProbeTimeoutSeconds = 2.5;
        private const double SteadyRequiredSeconds = 0.4;


        private readonly Func<ICameraDevice> _cameraProvider;
        private readonly IFaceSource _faceSource;
        private readonly ICameraActivityGate _gate;
        private readonly AutoFramingOptions _options;
        private readonly SettleGate _settle;
        private FaceSmoother _face;
        private RestingAnchor _resting;
        private MotionLevel _motion;

        private readonly Dictionary<CameraProperty, DampedSpring> _springs =
            new Dictionary<CameraProperty, DampedSpring>();
        private readonly Dictionary<CameraProperty, AxisCalibration> _calibration =
            new Dictionary<CameraProperty, AxisCalibration>();
        private readonly Dictionary<CameraProperty, double> _targets =
            new Dictionary<CameraProperty, double>();
        private readonly Dictionary<CameraProperty, PendingMeasurement> _pending =
            new Dictionary<CameraProperty, PendingMeasurement>();

        private FramingSelection _restoreTo;
        private string _boundCameraId;
        private double _outsideDeadband;
        private double _withoutFace;
        private double _steadyFor;
        private bool _committed;
        private bool _beyondReach;
        private bool _returning;
        private bool _forceZoom;

        private CameraProperty _probingAxis;
        private bool _probing;
        private double _probeElapsed;
        private double _probeStartOffset;
        private int _probeStartValue;
        private int _probeAttempts;

        public AutoFramingEngine(Func<ICameraDevice> cameraProvider, IFaceSource faceSource, AutoFramingOptions options)
            : this(cameraProvider, faceSource, new AlwaysActiveCameraGate(), options)
        {
        }

        public AutoFramingEngine(
            Func<ICameraDevice> cameraProvider,
            IFaceSource faceSource,
            ICameraActivityGate gate,
            AutoFramingOptions options)
        {
            if (cameraProvider == null) throw new ArgumentNullException("cameraProvider");
            if (faceSource == null) throw new ArgumentNullException("faceSource");
            if (gate == null) throw new ArgumentNullException("gate");

            _cameraProvider = cameraProvider;
            _faceSource = faceSource;
            _gate = gate;
            _options = options ?? new AutoFramingOptions();
            _face = new FaceSmoother(_options.FaceSmoothingSeconds, _options.FaceHeightSmoothingSeconds);
            _resting = new RestingAnchor(_options.RestingSeconds);
            _motion = new MotionLevel(_options.SettleWindowSeconds);
            // Holds the options by reference, so live re-tuning reaches it without being rebuilt.
            _settle = new SettleGate(_options);
        }

        public event EventHandler Updated;

        /// <summary>Raised when an axis has been measured, so the result can be remembered.</summary>
        public event EventHandler<CalibrationEventArgs> Calibrated;

        public bool IsEnabled { get; private set; }
        public bool IsTracking { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsCalibrating { get { return _probing; } }

        /// <summary>
        /// Whether another application currently has a camera open, which is the only time this engine
        /// can do anything. Cheap to call: the gate polls on its own interval.
        /// </summary>
        public bool IsCallInProgress { get { return _gate.IsCameraInUseByAnotherApp; } }
        public int Corrections { get; private set; }

        /// <summary>
        /// Re-evaluates zoom on the next tick regardless of the deadband, so a small deliberate
        /// change to the requested framing is never swallowed.
        /// </summary>
        public void RequestZoomReframe()
        {
            _forceZoom = true;
        }

        /// <summary>Live tuning, so the panel's framing slider takes effect immediately.</summary>
        public AutoFramingOptions Options { get { return _options; } }

        /// <summary>
        /// Swaps the whole tuning while running. The filters are rebuilt because their time
        /// constants are fixed at construction; the motion policy is reset so a quiet period from
        /// the previous style does not silence the new one.
        /// </summary>
        public void ApplyOptions(AutoFramingOptions options)
        {
            if (options == null)
                return;

            _options.CopyFrom(options);
            _face = new FaceSmoother(_options.FaceSmoothingSeconds, _options.FaceHeightSmoothingSeconds);
            _resting = new RestingAnchor(_options.RestingSeconds);
            _motion = new MotionLevel(_options.SettleWindowSeconds);
            _settle.Reset();
        }

        public int FramesProcessed { get { return _faceSource.FramesProcessed; } }

        public string Status
        {
            get
            {
                if (!IsEnabled)
                    return "off";
                if (!IsSupported)
                    return "this camera cannot be reframed";
                if (!_gate.IsCameraInUseByAnotherApp)
                    return "waiting for a video call";
                if (_probing)
                    return "learning how this camera moves";
                if (IsTracking && _beyondReach)
                    return "as centred as this camera can reach";
                if (IsTracking && _options.MotionStyle == FramingMotionStyle.SettleAndHold)
                    return IsMoving ? "easing into place" : "holding the shot still";
                if (IsTracking)
                    return IsMoving ? "following" : "centred";
                return _faceSource.Status;
            }
        }

        public bool IsSupported
        {
            get
            {
                ICameraDevice camera = _cameraProvider();
                if (camera == null)
                    return false;
                return Supports(camera, CameraProperty.Zoom)
                       && (Supports(camera, CameraProperty.Pan) || Supports(camera, CameraProperty.Tilt));
            }
        }

        /// <summary>Seeds a previously measured axis constant so calibration is a one-time cost.</summary>
        public void SeedCalibration(CameraProperty property, AxisCalibration calibration)
        {
            if (calibration != null)
                _calibration[property] = calibration;
        }

        public void Enable()
        {
            if (IsEnabled)
                return;

            ICameraDevice camera = _cameraProvider();
            if (camera == null || !IsSupported)
                return;

            IsEnabled = true;
            _boundCameraId = camera.Id;
            _restoreTo = ReadFraming(camera);
            Corrections = 0;
            Bind(camera);
            Raise();
        }

        public void Disable()
        {
            if (!IsEnabled)
                return;

            IsEnabled = false;
            IsTracking = false;
            IsMoving = false;
            _probing = false;
            _faceSource.Stop();
            RestoreFraming();
            Raise();
        }

        public void Toggle()
        {
            if (IsEnabled) Disable();
            else Enable();
        }

        public void Tick(double deltaSeconds)
        {
            if (!IsEnabled || deltaSeconds <= 0)
                return;

            ICameraDevice camera = _cameraProvider();
            if (camera == null || !camera.IsAvailable)
            {
                IsTracking = false;
                IsMoving = false;
                Raise();
                return;
            }

            if (camera.Id != _boundCameraId)
            {
                _boundCameraId = camera.Id;
                _restoreTo = ReadFraming(camera);
                Bind(camera);
            }

            // Only read frames while another application already has the camera open. This is what
            // keeps Gaffer from turning the camera on, and its indicator light with it.
            if (!_gate.IsCameraInUseByAnotherApp)
            {
                if (_faceSource.IsRunning)
                {
                    _faceSource.Stop();
                    RestoreFraming();
                    Bind(camera);
                }
                IsTracking = false;
                IsMoving = false;
                Raise();
                return;
            }

            if (!_faceSource.IsRunning)
            {
                _faceSource.Start(camera.Id);
                Raise();
                return;
            }

            FaceObservation observation = _faceSource.Latest;
            bool fresh = observation.Found &&
                         (DateTime.UtcNow - observation.TimestampUtc).TotalSeconds <= _options.StaleObservationSeconds;

            if (fresh)
            {
                _withoutFace = 0;
                _returning = false;
                IsTracking = true;

                double previousX = _face.HasValue ? _face.CentreX : observation.CentreX;
                double previousY = _face.HasValue ? _face.CentreY : observation.CentreY;
                _face.Update(observation, deltaSeconds);

                double drift = Math.Abs(_face.CentreX - previousX) + Math.Abs(_face.CentreY - previousY);
                _steadyFor = drift < 0.01 ? _steadyFor + deltaSeconds : 0;
                _motion.Observe(_face.CentreX, _face.CentreY, deltaSeconds);

                if (_probing)
                    ContinueProbe(camera, deltaSeconds);
                else
                    PlanTargets(camera, deltaSeconds);
            }
            else if (_face.HasValue && _withoutFace + deltaSeconds <= _options.CoastSeconds)
            {
                // Coast. The subject has not gone anywhere - a detector lost them for a moment - so
                // every filter, the resting average and the quiet period are all kept, and the camera
                // simply does not aim until there is new information. Clearing them here is what made
                // a sip of coffee reframe the shot.
                _withoutFace += deltaSeconds;
                _steadyFor += deltaSeconds;
            }
            else
            {
                IsTracking = false;
                _face.Clear();
                _resting.Clear();
                _motion.Clear();
                _settle.Reset();
                _steadyFor = 0;
                _withoutFace += deltaSeconds;
                _committed = false;
                _outsideDeadband = 0;
                _beyondReach = false;
                AbandonProbe();

                if (_withoutFace >= _options.LostFaceSeconds && !_returning)
                {
                    _returning = true;
                    PlanReturn();
                }
            }

            Glide(camera, deltaSeconds);
            Raise();
        }

        // ---- aiming ------------------------------------------------------------------------

        private void PlanTargets(ICameraDevice camera, double deltaSeconds)
        {
            if (!_face.HasValue)
                return;

            int zoom = ValueOf(camera, CameraProperty.Zoom);
            CameraControlRange zoomRange = camera.FindControl(CameraProperty.Zoom);

            AxisCalibration panCalibration;
            AxisCalibration tiltCalibration;
            _calibration.TryGetValue(CameraProperty.Pan, out panCalibration);
            _calibration.TryGetValue(CameraProperty.Tilt, out tiltCalibration);

            bool deliberate = _forceZoom;
            _forceZoom = false;

            FramingTarget zoomTarget = FaceFramingController.PlanZoom(
                _face.Height, _face.OffsetX, _face.OffsetY, zoom, zoomRange, _options,
                panCalibration, tiltCalibration, deliberate);

            // Pan and tilt need crop margin to move within; leave them alone until zoom provides
            // it.
            int workingZoom = zoomRange == null ? 0 : FaceFramingController.WorkingZoom(zoomRange, _options);

            if (zoomTarget.HasTarget)
                ApplyZoomTarget(zoomTarget.Value, zoom < workingZoom, deliberate);

            if (zoom < workingZoom)
                return;

            double errorX = _face.OffsetX;
            double errorY = _face.OffsetY - _options.VerticalBias;

            if (!CorrectionAllowed(errorX, errorY, deltaSeconds))
                return;

            _beyondReach = false;

            // An unmeasured axis is probed first: one move, once, and then aiming is exact.
            CameraProperty needed = AxisNeedingCalibration(camera);
            if (needed != CameraProperty.Roll)
            {
                BeginProbe(camera, needed);
                return;
            }

            AimAxis(camera, CameraProperty.Pan, errorX, zoom);
            AimAxis(camera, CameraProperty.Tilt, errorY, zoom);
        }

        /// <summary>
        /// Commits a zoom change if the current style permits one now.
        ///
        /// Zoom scales the whole picture, so the still style will not move it on its own schedule:
        /// it rides along with a committed pan, or waits for the same stillness and then starts the
        /// same quiet period. Reaching the working zoom is exempt - without that crop margin
        /// nothing can be reframed.
        /// </summary>
        private void ApplyZoomTarget(double value, bool belowWorkingZoom, bool deliberate)
        {
            bool unrestricted = _options.MotionStyle != FramingMotionStyle.SettleAndHold
                                || belowWorkingZoom
                                || deliberate
                                || _settle.IsCorrecting;

            if (unrestricted)
            {
                _targets[CameraProperty.Zoom] = value;
                return;
            }

            if (!_settle.IsQuietPeriodOver || !IsSubjectAtRest)
                return;

            _targets[CameraProperty.Zoom] = value;
            _settle.Hold();
        }

        /// <summary>Whether the subject has stopped moving, for styles that require it.</summary>
        private bool IsSubjectAtRest
        {
            get { return _options.SettleSpeed <= 0 || _motion.Speed <= _options.SettleSpeed; }
        }

        /// <summary>
        /// Whether the camera may aim this tick. The two styles ask different questions - "is the
        /// framing off?" versus "has this person settled somewhere else?" - so they are separate
        /// rules rather than one parameterised one.
        /// </summary>
        private bool CorrectionAllowed(double errorX, double errorY, double deltaSeconds)
        {
            double worst = Math.Max(Math.Abs(errorX), Math.Abs(errorY));
            return _options.MotionStyle == FramingMotionStyle.SettleAndHold
                ? AllowedWhileHoldingStill(errorX, errorY, worst, deltaSeconds)
                : AllowedContinuously(worst, deltaSeconds);
        }

        private bool AllowedContinuously(double worst, double deltaSeconds)
        {
            if (worst > _options.EnterDeadband)
                _outsideDeadband += deltaSeconds;
            else if (worst < _options.ExitDeadband)
                _outsideDeadband = 0;

            if (!_committed && _outsideDeadband >= _options.DwellSeconds)
                _committed = true;
            else if (_committed && worst < _options.ExitDeadband)
                _committed = false;

            return _committed;
        }

        private bool AllowedWhileHoldingStill(double errorX, double errorY, double worst, double deltaSeconds)
        {
            // The resting position is only meaningful while the camera is still: once it moves, the
            // face's place in frame changes because of the crop rather than the subject.
            if (!_settle.IsCorrecting)
                _resting.Observe(errorX, errorY, deltaSeconds);

            bool allowed = _settle.Update(_resting.Offset, worst, _motion.Speed, deltaSeconds);

            // A completed move composed the shot around the subject, so their position now is the
            // baseline for the next decision.
            if (_settle.JustFinished)
                _resting.SnapTo(errorX, errorY);

            _committed = allowed;
            return allowed;
        }

        private void AimAxis(ICameraDevice camera, CameraProperty property, double error, int zoom)
        {
            CameraControlRange range = camera.FindControl(property);
            AxisCalibration calibration;
            if (range == null || !_calibration.TryGetValue(property, out calibration))
                return;

            int current = ValueOf(camera, property);

            // Every correction is also an experiment. Once the axis has travelled far enough to
            // divide by, the observed change in error gives the true units-per-offset. A constant
            // that only ever shrank on overshoot would stall short of centre; measuring in both
            // directions is what stops the hunting.
            CameraControlRange axisRange = range;
            double minimumUnits = Math.Max(1, axisRange.Span * 0.04);
            PendingMeasurement pending;
            if (!_options.RefineCalibration)
            {
                _pending.Remove(property);
            }
            else if (_pending.TryGetValue(property, out pending))
            {
                double moved = current - pending.StartValue;
                if (Math.Abs(moved) >= minimumUnits)
                {
                    double shift = error - pending.StartError;

                    if (Math.Abs(shift) >= AxisCalibration.MinimumProbeShift)
                    {
                        double measured = -moved / shift;
                        double existing = calibration.UnitsFor(1.0, zoom);
                        bool sameDirection = (measured > 0) == (existing > 0);
                        double ratio = Math.Abs(measured) / Math.Max(1.0, Math.Abs(existing));

                        // Refine the magnitude, never the direction. If the subject moved while the
                        // camera moved, the change in error cannot be attributed to the camera, and
                        // such a sample can appear to reverse the axis - which once sent pan to its
                        // end stop. Direction comes from the probe and is then trusted.
                        if (sameDirection && ratio > 0.2 && ratio < 5.0)
                        {
                            calibration = calibration.Blended(measured, zoom);
                            _calibration[property] = calibration;
                            RaiseCalibrated(property, calibration);
                        }
                    }
                    _pending.Remove(property);
                }
            }
            else
            {
                _pending[property] = new PendingMeasurement(current, error, minimumUnits);
            }

            // A gain below 1 leaves room for the constant to be wrong without overshooting; the
            // adaptation above removes the remaining error over the next few corrections.
            double wanted = current + calibration.UnitsFor(error, zoom) * _options.TargetGain;
            int reachable = range.Clamp((int)Math.Round(wanted));

            // A digital crop has finite travel. On a Studio Display the whole tilt range moves the
            // picture about a third of a frame, so a subject sitting well below the camera cannot
            // be centred. Go as far as the axis reaches and report it, rather than holding against
            // the end stop.
            if (Math.Abs(wanted - reachable) > 1)
                _beyondReach = true;

            _targets[property] = reachable;
        }

        /// <summary>Which axis still lacks a measured constant, or Roll to mean "none".</summary>
        private CameraProperty AxisNeedingCalibration(ICameraDevice camera)
        {
            if (Supports(camera, CameraProperty.Pan) && !_calibration.ContainsKey(CameraProperty.Pan))
                return CameraProperty.Pan;
            if (Supports(camera, CameraProperty.Tilt) && !_calibration.ContainsKey(CameraProperty.Tilt))
                return CameraProperty.Tilt;
            return CameraProperty.Roll;
        }

        // ---- calibration -------------------------------------------------------------------

        private void BeginProbe(ICameraDevice camera, CameraProperty property)
        {
            // Probe only against a subject holding still, or their movement is measured instead of
            // the camera's.
            if (_steadyFor < SteadyRequiredSeconds)
                return;

            CameraControlRange range = camera.FindControl(property);
            if (range == null)
                return;

            if (_probeAttempts >= 3)
            {
                // Fall back to geometry rather than probing forever.
                int zoom = ValueOf(camera, CameraProperty.Zoom);
                double visible = FaceFramingController.VisibleFraction(zoom, camera.FindControl(CameraProperty.Zoom));
                _calibration[property] = AxisCalibration.FromGeometry(range, visible, zoom);
                _probeAttempts = 0;
                return;
            }

            _probing = true;
            _probingAxis = property;
            _probeElapsed = 0;
            _probeAttempts++;
            _probeStartValue = ValueOf(camera, property);
            _probeStartOffset = OffsetOf(property);

            // Probe away from the nearer limit, so the move is not clipped.
            double units = range.Span * ProbeFraction;
            bool towardMaximum = (range.Maximum - _probeStartValue) > (_probeStartValue - range.Minimum);
            double probeTarget = _probeStartValue + (towardMaximum ? units : -units);
            _targets[property] = range.Clamp((int)Math.Round(probeTarget));
        }

        private void ContinueProbe(ICameraDevice camera, double deltaSeconds)
        {
            _probeElapsed += deltaSeconds;

            CameraControlRange range = camera.FindControl(_probingAxis);
            if (range == null)
            {
                AbandonProbe();
                return;
            }

            int current = ValueOf(camera, _probingAxis);
            double moved = current - _probeStartValue;
            double intended = range.Span * ProbeFraction;

            bool arrived = Math.Abs(moved) >= intended * 0.8;
            bool expired = _probeElapsed >= ProbeTimeoutSeconds;
            if (!arrived && !expired)
                return;

            // Let the smoothed position catch up with the new crop before measuring.
            if (_probeElapsed < ProbeTimeoutSeconds && _steadyFor < 0.2)
                return;

            int zoom = ValueOf(camera, CameraProperty.Zoom);
            AxisCalibration measured;
            if (AxisCalibration.TryMeasure(moved, _probeStartOffset, OffsetOf(_probingAxis),
                    range.Span, zoom, out measured))
            {
                _calibration[_probingAxis] = measured;
                _probeAttempts = 0;
                RaiseCalibrated(_probingAxis, measured);
            }

            _probing = false;
            _targets.Remove(_probingAxis);
        }

        private void AbandonProbe()
        {
            if (!_probing)
                return;
            _probing = false;
            _targets.Remove(_probingAxis);
        }

        private double OffsetOf(CameraProperty property)
        {
            if (!_face.HasValue)
                return 0;
            return property == CameraProperty.Pan ? _face.OffsetX : _face.OffsetY - _options.VerticalBias;
        }

        private void PlanReturn()
        {
            if (_restoreTo == null)
                return;
            foreach (KeyValuePair<CameraProperty, int> pair in _restoreTo.Values)
                _targets[pair.Key] = pair.Value;
        }

        // ---- motion ------------------------------------------------------------------------

        private void Glide(ICameraDevice camera, double deltaSeconds)
        {
            bool moving = false;

            foreach (CameraProperty property in CameraProperties.Framing)
            {
                double target;
                DampedSpring spring;
                if (!_targets.TryGetValue(property, out target) || !_springs.TryGetValue(property, out spring))
                    continue;

                CameraControlRange range = camera.FindControl(property);
                if (range == null)
                    continue;

                int before = (int)Math.Round(spring.Value);
                double next = spring.Advance(target, SmoothTimeFor(property),
                    range.Span * _options.MaxSpeedFraction, deltaSeconds);
                int rounded = range.Clamp((int)Math.Round(next));

                // Only write when the integer changes; the same value 30 times a second is USB
                // traffic for nothing.
                if (rounded == before)
                    continue;

                if (camera.TrySet(property, rounded, false))
                {
                    Corrections++;
                    moving = true;
                }
            }

            IsMoving = moving;
        }

        private double SmoothTimeFor(CameraProperty property)
        {
            if (_returning)
                return _options.ReturnSmoothTimeSeconds;
            if (_probing)
                return _options.SmoothTimeSeconds * 0.5;   // the probe is brisk
            return property == CameraProperty.Zoom
                ? _options.ZoomSmoothTimeSeconds
                : _options.SmoothTimeSeconds;
        }

        // ---- state -------------------------------------------------------------------------

        private void Bind(ICameraDevice camera)
        {
            _springs.Clear();
            _targets.Clear();
            _pending.Clear();
            _face.Clear();
            _resting.Clear();
            _motion.Clear();
            _settle.Reset();
            _committed = false;
            _beyondReach = false;
            _outsideDeadband = 0;
            _withoutFace = 0;
            _steadyFor = 0;
            _returning = false;
            _probing = false;
            _probeAttempts = 0;

            foreach (CameraProperty property in CameraProperties.Framing)
            {
                CameraControlRange range = camera.FindControl(property);
                if (range == null || !range.SupportsManual)
                    continue;
                _springs[property] = new DampedSpring(ValueOf(camera, property));
            }
        }

        private void RestoreFraming()
        {
            ICameraDevice camera = _cameraProvider();
            if (camera == null || _restoreTo == null || _restoreTo.IsEmpty || camera.Id != _boundCameraId)
                return;

            foreach (KeyValuePair<CameraProperty, int> pair in _restoreTo.Values)
                camera.TrySet(pair.Key, pair.Value, false);
        }

        private static int ValueOf(ICameraDevice camera, CameraProperty property)
        {
            int value;
            bool isAuto;
            return camera.TryGet(property, out value, out isAuto) ? value : 0;
        }

        private static FramingSelection ReadFraming(ICameraDevice camera)
        {
            var values = new Dictionary<CameraProperty, int>();
            foreach (CameraProperty property in CameraProperties.Framing)
            {
                if (camera.FindControl(property) == null)
                    continue;
                int value;
                bool isAuto;
                if (camera.TryGet(property, out value, out isAuto))
                    values[property] = value;
            }
            return new FramingSelection(values);
        }

        private static bool Supports(ICameraDevice camera, CameraProperty property)
        {
            CameraControlRange range = camera.FindControl(property);
            return range != null && range.SupportsManual;
        }

        private void Raise()
        {
            EventHandler handler = Updated;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private void RaiseCalibrated(CameraProperty property, AxisCalibration calibration)
        {
            EventHandler<CalibrationEventArgs> handler = Calibrated;
            if (handler != null)
                handler(this, new CalibrationEventArgs(property, calibration));
        }
    }

    /// <summary>
    /// A correction awaiting its outcome, held until the axis has travelled far enough for the
    /// resulting change in error to be worth dividing by.
    /// </summary>
    internal struct PendingMeasurement
    {
        public PendingMeasurement(int startValue, double startError, double minimumUnits)
        {
            StartValue = startValue;
            StartError = startError;
            MinimumUnits = minimumUnits;
        }

        public readonly int StartValue;
        public readonly double StartError;
        public readonly double MinimumUnits;
    }

    public sealed class CalibrationEventArgs : EventArgs
    {
        public CalibrationEventArgs(CameraProperty property, AxisCalibration calibration)
        {
            Property = property;
            Calibration = calibration;
        }

        public CameraProperty Property { get; private set; }
        public AxisCalibration Calibration { get; private set; }
    }
}
