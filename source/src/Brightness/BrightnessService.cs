using System;
using Gaffer.Hid;

namespace Gaffer.Brightness
{
    /// <summary>Where a brightness change came from. Adaptive mode needs to tell its own writes apart from the user's.</summary>
    public enum BrightnessOrigin
    {
        Device,
        User,
        Adaptive
    }

    public sealed class BrightnessChangedEventArgs : EventArgs
    {
        public BrightnessChangedEventArgs(double level, double nits, BrightnessOrigin origin)
        {
            Level = level;
            Nits = nits;
            Origin = origin;
        }

        public double Level { get; private set; }
        public double Nits { get; private set; }
        public BrightnessOrigin Origin { get; private set; }
    }

    /// <summary>
    /// Domain facade: speaks levels (0..1) and nits, and translates to raw units using the active
    /// curve. Everything above this line is unit-agnostic.
    /// </summary>
    public sealed class BrightnessService
    {
        private readonly IBrightnessController _controller;

        private double _level;
        private uint _lastWrittenRaw;
        private bool _hasLevel;

        public BrightnessService(IBrightnessController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            _controller = controller;
            Curve = BrightnessCurve.Gamma;
            Gamma = BrightnessScale.DefaultGamma;
        }

        public event EventHandler<BrightnessChangedEventArgs> Changed;

        public BrightnessCurve Curve { get; set; }
        public double Gamma { get; set; }

        public bool IsConnected { get { return _controller.IsConnected; } }
        public string DeviceName { get { return _controller.DeviceName; } }

        public double Level { get { return _level; } }
        public double Nits { get { return LevelToNits(_level); } }

        public double MinNits { get { HidValueField f = Field; return f == null ? 0 : f.LogicalMin * f.UnitScale; } }
        public double MaxNits { get { HidValueField f = Field; return f == null ? 0 : f.LogicalMax * f.UnitScale; } }

        private HidValueField Field { get { return _controller.LuminanceField; } }

        /// <summary>Re-reads the display. Returns false when nothing is attached.</summary>
        public bool Refresh()
        {
            uint raw;
            if (!_controller.TryReadRaw(out raw))
            {
                _hasLevel = false;
                return false;
            }

            double level = RawToLevel(raw);
            bool changed = !_hasLevel || Math.Abs(level - _level) > 0.0005;
            _level = level;
            _hasLevel = true;

            if (changed)
                RaiseChanged(BrightnessOrigin.Device);
            return true;
        }

        /// <summary>
        /// While set, nobody changes the brightness: the dark screen holds it at its lowest, and
        /// neither the clock, the light sensor nor a key may raise it behind its back.
        /// </summary>
        public bool Held { get; set; }

        /// <summary>Raw value last written by this app - lets callers detect external changes.</summary>
        public uint LastWrittenRaw { get { return _lastWrittenRaw; } }

        public bool TryReadRaw(out uint raw)
        {
            return _controller.TryReadRaw(out raw);
        }

        public bool SetLevel(double level, int fadeMilliseconds, BrightnessOrigin origin)
        {
            HidValueField field = Field;
            if (field == null || Held)
                return false;

            double clamped = BrightnessScale.Clamp01(level);
            uint raw = field.Clamp((long)Math.Round(
                BrightnessScale.ToRaw(clamped, field.LogicalMin, field.LogicalMax, Curve, Gamma)));

            if (!_controller.TryWriteRaw(raw, fadeMilliseconds))
                return false;

            _lastWrittenRaw = raw;
            _level = RawToLevel(raw);
            _hasLevel = true;
            RaiseChanged(origin);
            return true;
        }

        public bool SetNits(double nits, int fadeMilliseconds, BrightnessOrigin origin)
        {
            HidValueField field = Field;
            if (field == null)
                return false;
            return SetLevel(NitsToLevel(nits), fadeMilliseconds, origin);
        }

        public bool Step(double delta, int fadeMilliseconds)
        {
            if (!_hasLevel && !Refresh())
                return false;
            return SetLevel(_level + delta, fadeMilliseconds, BrightnessOrigin.User);
        }

        public double RawToLevel(uint raw)
        {
            HidValueField field = Field;
            if (field == null)
                return 0;
            return BrightnessScale.ToLevel(raw, field.LogicalMin, field.LogicalMax, Curve, Gamma);
        }

        public double RawToNits(uint raw)
        {
            HidValueField field = Field;
            return field == null ? 0 : raw * field.UnitScale;
        }

        public double LevelToNits(double level)
        {
            HidValueField field = Field;
            if (field == null)
                return 0;
            return BrightnessScale.ToRaw(level, field.LogicalMin, field.LogicalMax, Curve, Gamma) * field.UnitScale;
        }

        public double NitsToLevel(double nits)
        {
            HidValueField field = Field;
            if (field == null)
                return 0;
            double raw = nits / field.UnitScale;
            return BrightnessScale.ToLevel(raw, field.LogicalMin, field.LogicalMax, Curve, Gamma);
        }

        private void RaiseChanged(BrightnessOrigin origin)
        {
            EventHandler<BrightnessChangedEventArgs> handler = Changed;
            if (handler != null)
                handler(this, new BrightnessChangedEventArgs(_level, Nits, origin));
        }
    }
}
