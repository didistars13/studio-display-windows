using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// The whole panel, in the look of the old Studio Lid panel it grew out of: the little screen
    /// sign and the name on top, then one softly tinted card for each thing the app does, and
    /// quiet text links at the bottom.
    ///
    /// Everything wanted in the middle of a call is one click from the tray icon; nothing hides
    /// behind a menu.
    /// </summary>
    public sealed class MainPanel : Border
    {
        public const double PanelWidth = 340;

        private readonly MonitorGlyph _glyph;
        private readonly TextBlock _name;
        private readonly TextBlock _subtitle;
        private readonly Border _brightnessCard;
        private readonly BrightnessSection _display;
        private readonly SwitchRow _lid;
        private readonly TextBlock _lidLabel;
        private readonly TextBlock _lidStatus;
        private readonly SwitchRow _camera;
        private readonly SwitchRow _microphone;
        private readonly SwitchRow _blur;
        private readonly Grid _blurRow;
        private readonly SliderTrack _blurSlider;
        private readonly TextBlock _softLabel;
        private readonly TextBlock _strongLabel;
        private readonly Grid _framingRow;
        private readonly SliderTrack _framingSlider;
        private readonly TextBlock _wideLabel;
        private readonly TextBlock _closeLabel;
        private readonly Border _divider;
        private readonly LinkText _settingsLink;
        private readonly LinkText _previewLink;
        private readonly LinkText _quitLink;
        private readonly ChipButton _darkChip;

        private Theme _theme;
        private bool _lidAwake;
        private bool _lidAttention;
        private bool _suppressFraming;
        private bool _suppressBlur;

        public MainPanel(Theme theme, double stepPercent)
        {
            Width = PanelWidth;
            CornerRadius = new CornerRadius(8);
            BorderThickness = new Thickness(1);
            Padding = new Thickness(10, 12, 10, 8);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            // Border is not a Control, so the inherited text property is set directly; it then
            // flows down to every TextBlock in the card.
            SetValue(TextElement.FontFamilyProperty, new FontFamily("Segoe UI"));

            // ---- the sign and the name ----
            _glyph = new MonitorGlyph { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 12, 0) };
            _name = new TextBlock { Text = AppPaths.ProductName, FontSize = 16, FontWeight = FontWeights.SemiBold };
            _subtitle = new TextBlock { FontSize = 12, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(_name);
            names.Children.Add(_subtitle);
            // The screen has no button of its own: this is it.
            _darkChip = new ChipButton("Screen off")
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 3, 0),
                ToolTip = "Makes the screen black and as dim as it goes. The laptop keeps working. Any key brings it back."
            };
            _darkChip.Clicked += (s, e) => Raise(DarkRequested, EventArgs.Empty);
            var header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_glyph, 0);
            Grid.SetColumn(names, 1);
            Grid.SetColumn(_darkChip, 2);
            header.Children.Add(_glyph);
            header.Children.Add(names);
            header.Children.Add(_darkChip);

            // ---- brightness ----
            _display = new BrightnessSection(theme, stepPercent);
            _brightnessCard = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 10),
                Margin = new Thickness(0, 8, 0, 0),
                Child = _display
            };

            // ---- the lid, with Studio Lid's own words ----
            _lid = new SwitchRow("Automatic mode on", theme);
            _lidLabel = new TextBlock { Text = "On lid close", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            _lidStatus = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
            var lidRow = new Grid { Margin = new Thickness(9, 9, 9, 2) };
            lidRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lidRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_lidLabel, 0);
            Grid.SetColumn(_lidStatus, 1);
            lidRow.Children.Add(_lidLabel);
            lidRow.Children.Add(_lidStatus);

            // ---- the camera ----
            _camera = new SwitchRow("Camera follows me", theme);
            _wideLabel = new TextBlock { Text = "Wide", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _closeLabel = new TextBlock { Text = "Close", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            _framingSlider = new SliderTrack { Step = 0.05, VerticalAlignment = VerticalAlignment.Center };
            _framingSlider.ValueChanged += OnFramingSliderChanged;
            _framingRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            _framingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _framingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _framingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_wideLabel, 0);
            Grid.SetColumn(_framingSlider, 1);
            Grid.SetColumn(_closeLabel, 2);
            _framingRow.Children.Add(_wideLabel);
            _framingRow.Children.Add(_framingSlider);
            _framingRow.Children.Add(_closeLabel);
            _camera.AddBelow(_framingRow);

            // ---- the blurred room, part of the same camera ----
            _blur = new SwitchRow("Blur the room behind me", theme);
            _softLabel = new TextBlock { Text = "Soft", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _strongLabel = new TextBlock { Text = "Strong", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            _blurSlider = new SliderTrack { Step = 0.05, VerticalAlignment = VerticalAlignment.Center };
            _blurSlider.ValueChanged += OnBlurSliderChanged;
            _blurRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            _blurRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _blurRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _blurRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_softLabel, 0);
            Grid.SetColumn(_blurSlider, 1);
            Grid.SetColumn(_strongLabel, 2);
            _blurRow.Children.Add(_softLabel);
            _blurRow.Children.Add(_blurSlider);
            _blurRow.Children.Add(_strongLabel);
            _blur.AddBelow(_blurRow);

            // ---- the microphone ----
            _microphone = new SwitchRow("Screen's microphone for calls", theme);

            // ---- the quiet links at the bottom ----
            _divider = new Border { Height = 1, Margin = new Thickness(6, 12, 6, 4) };
            _settingsLink = new LinkText("Settings") { HorizontalAlignment = HorizontalAlignment.Left };
            _previewLink = new LinkText("Show camera")
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                ToolTip = "Opens a window with the camera's picture, to see it follow you without a call."
            };
            _quitLink = new LinkText("Quit and restore sleep") { HorizontalAlignment = HorizontalAlignment.Right };
            _settingsLink.Clicked += (s, e) => Raise(SettingsRequested, EventArgs.Empty);
            _previewLink.Clicked += (s, e) => Raise(PreviewRequested, EventArgs.Empty);
            _quitLink.Clicked += (s, e) => Raise(QuitRequested, EventArgs.Empty);
            var footer = new Grid { Margin = new Thickness(9, 0, 9, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_settingsLink, 0);
            Grid.SetColumn(_previewLink, 1);
            Grid.SetColumn(_quitLink, 2);
            footer.Children.Add(_settingsLink);
            footer.Children.Add(_previewLink);
            footer.Children.Add(_quitLink);

            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(_lid);
            stack.Children.Add(lidRow);
            stack.Children.Add(_brightnessCard);
            stack.Children.Add(_camera);
            stack.Children.Add(_blur);
            stack.Children.Add(_microphone);
            stack.Children.Add(_divider);
            stack.Children.Add(footer);
            Child = stack;

            _display.LevelChanged += (s, e) => Raise(LevelChanged, e);
            _display.ModeChanged += (s, e) => Raise(ModeChanged, e);
            _display.ScheduleChanged += (s, e) => Raise(ScheduleChanged, e);
            _lid.Toggled += (s, e) => Raise(LidToggled, e);
            _camera.Toggled += (s, e) => Raise(CameraToggled, e);
            _blur.Toggled += (s, e) => Raise(BlurToggled, e);
            _microphone.Toggled += (s, e) => Raise(MicrophoneToggled, e);

            ApplyTheme(theme);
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

        public bool IsSliderEnabled { get { return _display.IsSliderEnabled; } }

        public void FocusSlider()
        {
            _display.FocusSlider();
        }

        public void NudgeSlider(bool up)
        {
            _display.NudgeSlider(up);
        }

        /// <summary>Kept for the window that hosts the panel; Studio Lid's panel is solid, not see-through.</summary>
        public bool UseTranslucentSurface { get; set; }

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;
            Background = new SolidColorBrush(theme.SurfaceOpaque);
            BorderBrush = new SolidColorBrush(theme.Border);
            _divider.Background = new SolidColorBrush(theme.Border);
            _brightnessCard.Background = new SolidColorBrush(theme.CardOff);

            var foreground = new SolidColorBrush(theme.Foreground);
            var muted = new SolidColorBrush(theme.Muted);
            _name.Foreground = foreground;
            _subtitle.Foreground = muted;
            _lidLabel.Foreground = muted;
            _wideLabel.Foreground = muted;
            _closeLabel.Foreground = muted;
            _softLabel.Foreground = muted;
            _strongLabel.Foreground = muted;

            _display.ApplyTheme(theme);
            _lid.ApplyTheme(theme);
            _camera.ApplyTheme(theme);
            _blur.ApplyTheme(theme);
            _microphone.ApplyTheme(theme);
            _darkChip.ApplyTheme(theme);
            _settingsLink.ApplyTheme(theme);
            _previewLink.ApplyTheme(theme);
            _quitLink.ApplyTheme(theme);

            PaintSlider(_framingSlider, theme);
            PaintSlider(_blurSlider, theme);

            PaintLid();
        }

        private static void PaintSlider(SliderTrack slider, Theme theme)
        {
            slider.FillBrush = new SolidColorBrush(theme.Accent);
            slider.TrackBrush = new SolidColorBrush(theme.TrackBackground);
            slider.ThumbBrush = new SolidColorBrush(theme.IsDark ? Color.FromRgb(0x45, 0x47, 0x4C) : Colors.White);
            slider.ThumbBorderBrush = new SolidColorBrush(theme.IsDark
                ? Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0x30, 0x00, 0x00, 0x00));
            slider.InvalidateVisual();
        }

        // ---- display -----------------------------------------------------------------------

        public void SetBrightness(double level, double nits, bool animate)
        {
            _display.SetBrightness(level, nits, animate);
        }

        public void SetDevice(string name, bool connected)
        {
            _display.SetDevice(name, connected);
        }

        public void SetMode(
            BrightnessMode mode, bool sensorAvailable, bool sensorReporting,
            double lux, double targetNits, bool paused, string scheduleText, bool scheduleHeld)
        {
            _display.SetMode(mode, sensorAvailable, sensorReporting, lux, targetNits, paused, scheduleText, scheduleHeld);
        }

        public void SetSchedule(TimeSpan dayStart, double dayLevel, TimeSpan nightStart, double nightLevel)
        {
            _display.SetSchedule(dayStart, dayLevel, nightStart, nightLevel);
        }

        // ---- lid, camera, microphone -------------------------------------------------------

        /// <param name="subtitle">The line under the name: which screen is connected.</param>
        /// <param name="shortStatus">Stays awake, Goes to sleep, or Check power settings.</param>
        /// <param name="attention">Something is not as it should be (shown in orange).</param>
        /// <param name="hint">Under the switch while it is on: which screens keep the laptop awake.</param>
        public void SetLid(bool on, string subtitle, string shortStatus, bool awake, bool attention, string hint = null)
        {
            _lid.Set(on, true,
                on ? "Automatic mode on" : "Automatic mode off",
                on ? (hint ?? "Stay awake with the Studio Display") : "Sleep even with a display attached");
            _subtitle.Text = subtitle;
            _lidStatus.Text = shortStatus;
            _lidAwake = awake;
            _lidAttention = attention;
            PaintLid();
        }

        private void PaintLid()
        {
            if (_theme == null)
                return;
            var accent = new SolidColorBrush(_theme.Accent);
            _lidStatus.Foreground = _lidAttention
                ? new SolidColorBrush(Colors.Orange)
                : (_lidAwake ? accent : new SolidColorBrush(_theme.Foreground));
            _glyph.Stroke = _lidAwake ? accent : new SolidColorBrush(_theme.Muted);
            _glyph.Dot = _lidAttention ? new SolidColorBrush(Colors.Orange) : accent;
            _glyph.ShowDot = _lidAwake || _lidAttention;
            _glyph.InvalidateVisual();
        }

        /// <param name="followZoom">How far in the picture stays while it follows.</param>
        public void SetCamera(bool on, bool installed, string status, double followZoom)
        {
            _camera.Set(on, installed, status);
            _framingRow.Visibility = on && installed ? Visibility.Visible : Visibility.Collapsed;
            _previewLink.Visibility = on && installed ? Visibility.Visible : Visibility.Hidden;

            double span = CameraFollowHost.ClosestFollowZoom - CameraFollowHost.WidestFollowZoom;
            double position = (followZoom - CameraFollowHost.WidestFollowZoom) / span;
            _suppressFraming = true;
            _framingSlider.AnimateTo(Math.Max(0, Math.Min(1, position)), TimeSpan.Zero);
            _suppressFraming = false;
        }

        /// <param name="cameraOn">The blur lives in our own camera: without it there is nothing to blur.</param>
        /// <param name="strength">0: only a little soft. 1: the room is shapes and light.</param>
        public void SetBlur(bool cameraOn, bool on, string status, double strength)
        {
            _blur.Visibility = cameraOn ? Visibility.Visible : Visibility.Collapsed;
            _blur.Set(on, true, status);
            _blurRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            _suppressBlur = true;
            _blurSlider.AnimateTo(Math.Max(0, Math.Min(1, strength)), TimeSpan.Zero);
            _suppressBlur = false;
        }

        private void OnBlurSliderChanged(object sender, SliderValueEventArgs e)
        {
            if (!_suppressBlur)
                Raise(BlurStrengthChanged, e);
        }

        public void SetMicrophone(bool on, bool present, string status)
        {
            _microphone.Set(on, present, status);
        }

        private void OnFramingSliderChanged(object sender, SliderValueEventArgs e)
        {
            if (_suppressFraming)
                return;
            // The event keeps its old name; what it carries now is how far in the picture stays.
            double span = CameraFollowHost.ClosestFollowZoom - CameraFollowHost.WidestFollowZoom;
            Raise(TightnessChanged, new TightnessChangedEventArgs(
                CameraFollowHost.WidestFollowZoom + e.Value * span, e.IsDragging));
        }

        private void Raise<T>(EventHandler<T> handler, T args) where T : EventArgs
        {
            if (handler != null)
                handler(this, args);
        }
    }
}
