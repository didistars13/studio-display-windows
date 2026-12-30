using System;

namespace Gaffer.App
{
    /// <summary>Hosts <see cref="MainPanel"/> as the app's single flyout.</summary>
    public sealed class BrightnessFlyout : FlyoutWindow
    {
        private readonly MainPanel _panel;

        public BrightnessFlyout(Theme theme, double stepPercent)
            : this(new MainPanel(theme, stepPercent), theme)
        {
        }

        private BrightnessFlyout(MainPanel panel, Theme theme)
            : base(panel, theme.IsDark)
        {
            _panel = panel;
            _panel.UseTranslucentSurface = UsesSystemBackdrop;
            _panel.LevelChanged += (s, e) => Raise(LevelChanged, e);
            _panel.ModeChanged += (s, e) => Raise(ModeChanged, e);
            _panel.ScheduleChanged += (s, e) => Raise(ScheduleChanged, e);
            _panel.LidToggled += (s, e) => Raise(LidToggled, e);
            _panel.CameraToggled += (s, e) => Raise(CameraToggled, e);
            _panel.MicrophoneToggled += (s, e) => Raise(MicrophoneToggled, e);
            _panel.TightnessChanged += (s, e) => Raise(TightnessChanged, e);
            _panel.BlurToggled += (s, e) => Raise(BlurToggled, e);
            _panel.BlurStrengthChanged += (s, e) => Raise(BlurStrengthChanged, e);
            _panel.DarkRequested += (s, e) => Raise(DarkRequested, e);
            _panel.SettingsRequested += (s, e) => Raise(SettingsRequested, e);
            _panel.PreviewRequested += (s, e) => Raise(PreviewRequested, e);
            _panel.QuitRequested += (s, e) => Raise(QuitRequested, e);
        }

        public event EventHandler<SliderValueEventArgs> LevelChanged;
        public event EventHandler<BrightnessModeEventArgs> ModeChanged;
        public event EventHandler<ScheduleEditEventArgs> ScheduleChanged;
        public event EventHandler<AdaptiveToggleEventArgs> LidToggled;
        public event EventHandler<AdaptiveToggleEventArgs> CameraToggled;
        public event EventHandler<AdaptiveToggleEventArgs> MicrophoneToggled;
        public event EventHandler<TightnessChangedEventArgs> TightnessChanged;
        public event EventHandler<AdaptiveToggleEventArgs> BlurToggled;
        public event EventHandler<SliderValueEventArgs> BlurStrengthChanged;
        public event EventHandler<EventArgs> DarkRequested;
        public event EventHandler<EventArgs> SettingsRequested;
        public event EventHandler<EventArgs> PreviewRequested;
        public event EventHandler<EventArgs> QuitRequested;

        public void ApplyTheme(Theme theme)
        {
            _panel.ApplyTheme(theme);
            ApplyShadowForTheme(theme.IsDark);
        }

        public void SetBrightness(double level, double nits, bool animate)
        {
            _panel.SetBrightness(level, nits, animate);
        }

        public void SetDevice(string name, bool connected)
        {
            _panel.SetDevice(name, connected);
        }

        public void SetMode(
            BrightnessMode mode, bool sensorAvailable, bool sensorReporting,
            double lux, double targetNits, bool paused, string scheduleText, bool scheduleHeld)
        {
            _panel.SetMode(mode, sensorAvailable, sensorReporting, lux, targetNits, paused, scheduleText, scheduleHeld);
        }

        public void SetSchedule(TimeSpan dayStart, double dayLevel, TimeSpan nightStart, double nightLevel)
        {
            _panel.SetSchedule(dayStart, dayLevel, nightStart, nightLevel);
        }

        public void SetLid(bool on, string subtitle, string shortStatus, bool awake, bool attention, string hint = null)
        {
            _panel.SetLid(on, subtitle, shortStatus, awake, attention, hint);
        }

        public void SetCamera(bool on, bool installed, string status, double tightness)
        {
            _panel.SetCamera(on, installed, status, tightness);
        }

        public void SetBlur(bool cameraOn, bool on, string status, double strength)
        {
            _panel.SetBlur(cameraOn, on, status, strength);
        }

        public void SetMicrophone(bool on, bool present, string status)
        {
            _panel.SetMicrophone(on, present, status);
        }

        protected override void OnShown()
        {
            _panel.FocusSlider();
        }

        protected override void OnWheel(bool up)
        {
            if (_panel.IsSliderEnabled)
                _panel.NudgeSlider(up);
        }

        private void Raise<T>(EventHandler<T> handler, T args) where T : EventArgs
        {
            if (handler != null)
                handler(this, args);
        }
    }
}
