using System;
using System.Collections.Generic;
using Gaffer.Ambient;

namespace Gaffer.Camera
{
    public sealed class AppliedTone
    {
        public AppliedTone(CameraProperty property, int value, double normalised)
        {
            Property = property;
            Value = value;
            Normalised = normalised;
        }

        public CameraProperty Property { get; private set; }
        public int Value { get; private set; }
        public double Normalised { get; private set; }
    }

    /// <summary>
    /// Drives a camera's image controls from ambient light.
    ///
    /// Clock-free like the display engine - the caller supplies elapsed time - and it resolves its
    /// camera through a delegate on every tick, so a camera being unplugged and reattached, or the
    /// user pointing it at a different device, needs no rebuild.
    ///
    /// It records each control's original value when enabled and puts them all back when disabled.
    /// Leaving a webcam permanently altered by a feature that was switched off is hard to diagnose,
    /// and hard for them to diagnose.
    /// </summary>
    public sealed class AdaptiveImageEngine
    {
        private readonly Func<ICameraDevice> _cameraProvider;
        private readonly IAmbientLightSensor _sensor;
        private readonly AdaptiveImageOptions _options;

        private LuxSmoother _smoother;
        private readonly Dictionary<CameraProperty, OriginalSetting> _originals =
            new Dictionary<CameraProperty, OriginalSetting>();
        private readonly List<AppliedTone> _applied = new List<AppliedTone>();

        private ImageToneCurve _curve;
        private string _boundCameraId;

        public AdaptiveImageEngine(
            Func<ICameraDevice> cameraProvider,
            IAmbientLightSensor sensor,
            ImageToneCurve curve,
            AdaptiveImageOptions options)
        {
            if (cameraProvider == null) throw new ArgumentNullException("cameraProvider");
            if (sensor == null) throw new ArgumentNullException("sensor");

            _cameraProvider = cameraProvider;
            _sensor = sensor;
            _options = options ?? new AdaptiveImageOptions();
            _curve = curve ?? ImageToneCurve.CreateDefault();
            _smoother = new LuxSmoother(_options.RiseSeconds, _options.FallSeconds);
        }

        public event EventHandler Updated;

        public bool IsEnabled { get; private set; }

        public double Lux { get; private set; }

        public double SmoothedLux { get { return _smoother.HasValue ? _smoother.Value : double.NaN; } }

        public string CameraName
        {
            get
            {
                ICameraDevice camera = _cameraProvider();
                return camera == null ? null : camera.Name;
            }
        }

        /// <summary>True when the current camera exposes at least one control this engine can drive.</summary>
        public bool IsSupported
        {
            get { return DrivableProperties(_cameraProvider()).Count > 0; }
        }

        public IList<AppliedTone> Applied { get { return _applied.ToArray(); } }

        /// <summary>Swaps the tuning while running; the smoother is rebuilt around the new constants.</summary>
        public void ApplyOptions(AdaptiveImageOptions options)
        {
            if (options == null)
                return;

            _options.CopyFrom(options);

            double carried = _smoother.HasValue ? _smoother.Value : double.NaN;
            _smoother = new LuxSmoother(_options.RiseSeconds, _options.FallSeconds);
            if (!double.IsNaN(carried))
                _smoother.Reset(carried);
        }

        public ImageToneCurve Curve
        {
            get { return _curve; }
            set { _curve = value ?? ImageToneCurve.CreateDefault(); }
        }

        public void Enable()
        {
            if (IsEnabled)
                return;
            IsEnabled = true;

            double lux = _sensor.ReadLux();
            if (!double.IsNaN(lux))
            {
                Lux = lux;
                _smoother.Reset(lux);
            }

            Bind(_cameraProvider());
            Apply(force: true);
            Raise();
        }

        public void Disable()
        {
            if (!IsEnabled)
                return;
            IsEnabled = false;
            Restore();
            _applied.Clear();
            Raise();
        }

        public void Toggle()
        {
            if (IsEnabled) Disable();
            else Enable();
        }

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

            ICameraDevice camera = _cameraProvider();
            if (camera == null || !camera.IsAvailable)
            {
                Raise();
                return;
            }

            // A different camera than the one we captured originals for: re-baseline against it.
            if (camera.Id != _boundCameraId)
            {
                Bind(camera);
                Apply(force: true);
                Raise();
                return;
            }

            Apply(force: false);
            Raise();
        }

        private void Apply(bool force)
        {
            if (!_smoother.HasValue)
                return;

            ICameraDevice camera = _cameraProvider();
            if (camera == null)
                return;

            double lux = _smoother.Value;
            _applied.Clear();

            foreach (CameraProperty property in DrivableProperties(camera))
            {
                CameraControlRange range = camera.FindControl(property);
                if (range == null)
                    continue;

                double target = _curve.TargetFor(property, lux, range);
                if (double.IsNaN(target))
                    continue;

                int desired = range.FromNormalised(target);

                int current;
                bool isAuto;
                bool read = camera.TryGet(property, out current, out isAuto);
                if (read && !force)
                {
                    double drift = Math.Abs(range.ToNormalised(desired) - range.ToNormalised(current));
                    if (drift < _options.Deadband)
                    {
                        _applied.Add(new AppliedTone(property, current, range.ToNormalised(current)));
                        continue;
                    }
                }

                if (camera.TrySet(property, desired, false))
                    _applied.Add(new AppliedTone(property, desired, range.ToNormalised(desired)));
            }
        }

        private void Bind(ICameraDevice camera)
        {
            _originals.Clear();
            _boundCameraId = camera == null ? null : camera.Id;
            if (camera == null)
                return;

            foreach (CameraProperty property in DrivableProperties(camera))
            {
                int value;
                bool isAuto;
                if (camera.TryGet(property, out value, out isAuto))
                    _originals[property] = new OriginalSetting(value, isAuto);
            }
        }

        private void Restore()
        {
            ICameraDevice camera = _cameraProvider();
            if (camera == null || camera.Id != _boundCameraId)
                return;

            foreach (KeyValuePair<CameraProperty, OriginalSetting> original in _originals)
                camera.TrySet(original.Key, original.Value.Value, original.Value.IsAuto);
            _originals.Clear();
        }

        /// <summary>Controls the curve wants to drive and the camera actually implements.</summary>
        private List<CameraProperty> DrivableProperties(ICameraDevice camera)
        {
            var drivable = new List<CameraProperty>();
            if (camera == null)
                return drivable;

            foreach (CameraProperty property in CameraProperties.ImageTone)
            {
                if (_curve.CurveFor(property) == null)
                    continue;
                CameraControlRange range = camera.FindControl(property);
                if (range != null && range.SupportsManual)
                    drivable.Add(property);
            }
            return drivable;
        }

        private void Raise()
        {
            EventHandler handler = Updated;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private struct OriginalSetting
        {
            public OriginalSetting(int value, bool isAuto)
            {
                Value = value;
                IsAuto = isAuto;
            }

            public readonly int Value;
            public readonly bool IsAuto;
        }
    }
}
