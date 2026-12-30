using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// The display part of the panel: name, level readout, slider, and the three ways brightness
    /// can be decided (by hand, by the clock, by the light sensor).
    ///
    /// A section rather than a card, so it and the camera section share one surface instead of
    /// stacking two bordered panels inside each other.
    /// </summary>
    public sealed class BrightnessSection : StackPanel
    {
        /// <summary>Segoe Fluent Icons "Brightness".</summary>
        private const string BrightnessGlyph = "";
        private const string IconFontStack = "Segoe Fluent Icons, Segoe MDL2 Assets";
        private const string Separator = "  ·  ";

        private readonly TextBlock _deviceLabel;
        private readonly TextBlock _percentLabel;
        private readonly TextBlock _glyph;
        private readonly SliderTrack _slider;
        private readonly TextBlock _detailLabel;
        private readonly ChipButton _manualChip;
        private readonly ChipButton _scheduleChip;
        private readonly ChipButton _autoChip;
        private readonly ScheduleEditor _schedule;

        private bool _connected = true;
        private bool _sensorAvailable = true;
        private bool _byHand = true;

        public BrightnessSection(Theme theme, double stepPercent)
        {
            _deviceLabel = new TextBlock
            {
                Text = "Brightness",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            _percentLabel = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            _glyph = new TextBlock
            {
                FontFamily = new FontFamily(IconFontStack),
                Text = BrightnessGlyph,
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };

            _slider = new SliderTrack { Step = stepPercent / 100.0, VerticalAlignment = VerticalAlignment.Center };
            _slider.ValueChanged += OnSliderValueChanged;

            _detailLabel = new TextBlock
            {
                FontSize = 12,
                Margin = new Thickness(0, 8, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            _manualChip = new ChipButton("Manual");
            _scheduleChip = new ChipButton("Schedule");
            _autoChip = new ChipButton("Auto");
            _manualChip.Clicked += (s, e) => RaiseMode(BrightnessMode.Manual);
            _scheduleChip.Clicked += (s, e) => RaiseMode(BrightnessMode.Schedule);
            _autoChip.Clicked += (s, e) => { if (_sensorAvailable) RaiseMode(BrightnessMode.Auto); };

            _schedule = new ScheduleEditor(theme) { Visibility = Visibility.Collapsed };
            _schedule.Changed += (s, e) =>
            {
                EventHandler<ScheduleEditEventArgs> handler = ScheduleChanged;
                if (handler != null)
                    handler(this, e);
            };

            Build();
            ApplyTheme(theme);
        }

        public event EventHandler<SliderValueEventArgs> LevelChanged;
        public event EventHandler<BrightnessModeEventArgs> ModeChanged;
        public event EventHandler<ScheduleEditEventArgs> ScheduleChanged;

        /// <summary>The clock's four values, shown (and changed) under the three chips while Schedule is chosen.</summary>
        public void SetSchedule(TimeSpan dayStart, double dayLevel, TimeSpan nightStart, double nightLevel)
        {
            _schedule.Set(dayStart, dayLevel, nightStart, nightLevel);
        }

        public bool IsSliderEnabled { get { return _slider.IsEnabled; } }

        public void FocusSlider()
        {
            _slider.Focus();
        }

        public void NudgeSlider(bool up)
        {
            _slider.Nudge(up);
        }

        public void ApplyTheme(Theme theme)
        {
            var foreground = new SolidColorBrush(theme.Foreground);
            var muted = new SolidColorBrush(theme.Muted);
            var accent = new SolidColorBrush(theme.Accent);

            _deviceLabel.Foreground = foreground;
            _percentLabel.Foreground = accent;
            _glyph.Foreground = foreground;
            _detailLabel.Foreground = muted;
            _manualChip.ApplyTheme(theme);
            _scheduleChip.ApplyTheme(theme);
            _autoChip.ApplyTheme(theme);
            _schedule.ApplyTheme(theme);

            _slider.FillBrush = accent;
            _slider.TrackBrush = new SolidColorBrush(theme.TrackBackground);
            _slider.ThumbBrush = new SolidColorBrush(theme.IsDark ? Color.FromRgb(0x45, 0x45, 0x45) : Colors.White);
            _slider.ThumbBorderBrush = new SolidColorBrush(theme.IsDark
                ? Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0x30, 0x00, 0x00, 0x00));
            _slider.InvalidateVisual();

        }

        public void SetBrightness(double level, double nits, bool animate)
        {
            _slider.AnimateTo(level, animate ? TimeSpan.FromMilliseconds(280) : TimeSpan.Zero);
            _percentLabel.Text = _connected
                ? string.Format(CultureInfo.CurrentCulture, "{0:0}%{1}{2:0} nits", level * 100, Separator, nits)
                : "unavailable";
        }

        public void SetDevice(string name, bool connected)
        {
            _connected = connected;
            _deviceLabel.Text = connected ? "Brightness" : "Brightness: screen not found";
            LockSlider();
            if (!connected)
                _percentLabel.Text = "unavailable";
        }

        /// <summary>
        /// Shows which of the three ways is in force, and one sentence on what it is doing.
        /// </summary>
        public void SetMode(
            BrightnessMode mode, bool sensorAvailable, bool sensorReporting,
            double lux, double targetNits, bool paused, string scheduleText, bool scheduleHeld)
        {
            _sensorAvailable = sensorAvailable;
            if (mode == BrightnessMode.Auto && !sensorAvailable)
                mode = BrightnessMode.Manual;

            _byHand = mode == BrightnessMode.Manual;
            LockSlider();

            _manualChip.IsSelected = mode == BrightnessMode.Manual;
            _scheduleChip.IsSelected = mode == BrightnessMode.Schedule;
            _autoChip.IsSelected = mode == BrightnessMode.Auto;
            _autoChip.Opacity = sensorAvailable ? 1.0 : 0.4;
            _schedule.Visibility = mode == BrightnessMode.Schedule ? Visibility.Visible : Visibility.Collapsed;

            string ambient = sensorAvailable
                ? string.Format(CultureInfo.CurrentCulture, "{0:0} lux in the room", lux)
                : "No light sensor found";

            string text;
            switch (mode)
            {
                case BrightnessMode.Schedule:
                    text = scheduleHeld
                        ? "Your own level holds until the next change"
                        : "By the clock: " + scheduleText;
                    break;

                case BrightnessMode.Auto:
                    if (!sensorReporting)
                        // The sensor speaks only when the light changes, so in a steady room it is
                        // quiet for long stretches. Say so, rather than show a number as if it were live.
                        text = "By itself: " + ambient + Separator + "no change lately";
                    else if (paused)
                        text = ambient + Separator + "holding after your change";
                    else
                        text = string.Format(CultureInfo.CurrentCulture, "By itself: {0}{1}aiming at {2:0} nits",
                            ambient, Separator, targetNits);
                    break;

                default:
                    text = "By hand";       // the room's light is only measured while Auto is on
                    break;
            }

            _detailLabel.Text = text;
            _detailLabel.ToolTip = text;
        }

        /// <summary>
        /// The slider can only be moved in Manual. In Auto and Schedule it shows the level and is
        /// greyed out: there the sensor or the clock decides, and a hand on the slider would only
        /// turn them into Manual by the back door.
        /// </summary>
        private void LockSlider()
        {
            bool free = _connected && _byHand;
            _slider.IsEnabled = free;
            _slider.Opacity = free ? 1.0 : 0.45;
            _glyph.Opacity = _connected ? 1.0 : 0.4;
            _slider.ToolTip = _connected && !_byHand ? "Choose Manual to set the brightness by hand." : null;
        }

        private void Build()
        {
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_deviceLabel, 0);
            Grid.SetColumn(_percentLabel, 1);
            header.Children.Add(_deviceLabel);
            header.Children.Add(_percentLabel);

            var sliderRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(_glyph, 0);
            Grid.SetColumn(_slider, 1);
            sliderRow.Children.Add(_glyph);
            sliderRow.Children.Add(_slider);

            var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            modeRow.Children.Add(_manualChip);
            modeRow.Children.Add(_scheduleChip);
            modeRow.Children.Add(_autoChip);

            Children.Add(header);
            Children.Add(sliderRow);
            Children.Add(modeRow);
            Children.Add(_detailLabel);
            Children.Add(_schedule);
        }

        private void OnSliderValueChanged(object sender, SliderValueEventArgs e)
        {
            EventHandler<SliderValueEventArgs> handler = LevelChanged;
            if (handler != null)
                handler(this, e);
        }

        private void RaiseMode(BrightnessMode mode)
        {
            EventHandler<BrightnessModeEventArgs> handler = ModeChanged;
            if (handler != null)
                handler(this, new BrightnessModeEventArgs(mode));
        }
    }
}
