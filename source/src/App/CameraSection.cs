using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Gaffer.Camera;

namespace Gaffer.App
{
    public sealed class FramingChangedEventArgs : EventArgs
    {
        public FramingChangedEventArgs(CameraProperty property, int value, bool isDragging)
        {
            Property = property;
            Value = value;
            IsDragging = isDragging;
        }

        public CameraProperty Property { get; private set; }
        public int Value { get; private set; }
        public bool IsDragging { get; private set; }
    }

    public sealed class FramingPresetEventArgs : EventArgs
    {
        public FramingPresetEventArgs(FramingPreset preset)
        {
            Preset = preset;
        }

        public FramingPreset Preset { get; private set; }
    }

    /// <summary>
    /// The camera card: framing controls for whatever the camera exposes, plus face-following and
    /// the adaptive image row.
    ///
    /// Rows are built from the camera's reported controls rather than a fixed list, because the two
    /// cameras on a typical desk are nothing alike - a Studio Display exposes wide pan, tilt and
    /// zoom but no image controls, a laptop camera close to the reverse.
    /// </summary>
    public sealed class CameraSection : StackPanel
    {
        private const string Separator = "  \u00B7  ";

        private readonly TextBlock _titleLabel;
        private readonly TextBlock _cameraLabel;
        private readonly StackPanel _framingRows;
        private readonly TextBlock _framingEmptyLabel;
        private readonly StackPanel _presetRow;
        private readonly List<ChipButton> _presetButtons = new List<ChipButton>();
        private readonly TextBlock _adaptiveLabel;
        private readonly TextBlock _detailLabel;
        private readonly ToggleSwitch _adaptiveToggle;
        private readonly TextBlock _tightnessLabel;
        private readonly TextBlock _tightnessValue;
        private readonly SliderTrack _tightnessSlider;
        private readonly Grid _tightnessRow;
        private readonly TextBlock _calmLabel;
        private readonly TextBlock _calmDetail;
        private readonly ToggleSwitch _calmToggle;
        private readonly Grid _calmRow;
        private readonly TextBlock _followLabel;
        private readonly TextBlock _followDetail;
        private readonly ToggleSwitch _followToggle;
        private readonly Grid _followRow;

        private readonly Dictionary<CameraProperty, FramingRow> _rows = new Dictionary<CameraProperty, FramingRow>();

        private Theme _theme;
        private bool _suppressToggleEvents;
        private bool _hasCamera;
        private bool _suppressTightnessEvents;
        private bool _calmActive;

        public CameraSection(Theme theme)
        {
            _theme = theme;


            _titleLabel = new TextBlock
            {
                Text = "Camera",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };

            _cameraLabel = new TextBlock
            {
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 200
            };

            _framingRows = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            _framingEmptyLabel = new TextBlock
            {
                FontSize = 11.5,
                Margin = new Thickness(0, 10, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };

            _presetRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0)
            };
            AddPreset("Widest", FramingPreset.FullWide);
            AddPreset("Centre", FramingPreset.Centre);
            AddPreset("Reset", FramingPreset.FactoryDefault);

            _adaptiveLabel = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            _detailLabel = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 240
            };

            _adaptiveToggle = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center };
            _adaptiveToggle.Toggled += OnAdaptiveToggled;

            _followLabel = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            _followDetail = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 240
            };
            _followToggle = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center };
            _followToggle.Toggled += OnFollowToggled;
            _followRow = BuildFollowRow();

            _tightnessLabel = new TextBlock
            {
                Text = "How close",
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            _tightnessValue = new TextBlock
            {
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _tightnessSlider = new SliderTrack { Step = 0.015, VerticalAlignment = VerticalAlignment.Center };
            _tightnessSlider.ValueChanged += OnTightnessChanged;
            _tightnessRow = BuildTightnessRow();

            _calmLabel = new TextBlock
            {
                Text = "Calm mode",
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            _calmDetail = new TextBlock
            {
                Text = "hold the shot still for everyone else",
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 240
            };
            _calmToggle = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center };
            _calmToggle.Toggled += OnCalmToggled;
            _calmRow = BuildCalmRow();

            Build();
            ApplyTheme(theme);
        }

        public event EventHandler<FramingChangedEventArgs> FramingChanged;
        public event EventHandler<FramingPresetEventArgs> PresetRequested;
        public event EventHandler<AdaptiveToggleEventArgs> AdaptiveImageToggled;
        public event EventHandler<AdaptiveToggleEventArgs> AutoFramingToggled;
        public event EventHandler<TightnessChangedEventArgs> TightnessChanged;
        public event EventHandler<AdaptiveToggleEventArgs> CalmModeToggled;

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;

            var foreground = new SolidColorBrush(theme.Foreground);
            var muted = new SolidColorBrush(theme.Muted);
            var accent = new SolidColorBrush(theme.Accent);

            _titleLabel.Foreground = foreground;
            _cameraLabel.Foreground = muted;
            _framingEmptyLabel.Foreground = muted;
            _adaptiveLabel.Foreground = foreground;
            _detailLabel.Foreground = muted;
            _followLabel.Foreground = foreground;
            _followDetail.Foreground = muted;
            _tightnessLabel.Foreground = muted;
            _tightnessValue.Foreground = muted;
            _tightnessSlider.FillBrush = accent;
            _tightnessSlider.TrackBrush = new SolidColorBrush(theme.TrackBackground);
            _tightnessSlider.ThumbBrush = new SolidColorBrush(theme.IsDark ? Color.FromRgb(0x45, 0x45, 0x45) : Colors.White);
            _tightnessSlider.ThumbBorderBrush = new SolidColorBrush(theme.Border);
            _tightnessSlider.InvalidateVisual();

            _calmLabel.Foreground = foreground;
            _calmDetail.Foreground = muted;
            // Its own colour rather than the accent: this is one of a pair of motion styles, and
            // the still one should not be mistaken for a plain on/off setting.
            _calmToggle.OnBrush = CalmBrush.CreateStill();
            _calmToggle.OffBrush = new SolidColorBrush(theme.TrackBackground);
            _calmToggle.OnKnobBrush = new SolidColorBrush(Colors.White);
            _calmToggle.OffKnobBrush = muted;
            _calmToggle.BorderBrush = muted;
            _calmToggle.InvalidateVisual();

            _followToggle.OnBrush = accent;
            _followToggle.OffBrush = new SolidColorBrush(theme.TrackBackground);
            _followToggle.OnKnobBrush = new SolidColorBrush(theme.AccentForeground);
            _followToggle.OffKnobBrush = muted;
            _followToggle.BorderBrush = muted;
            _followToggle.InvalidateVisual();

            foreach (ChipButton button in _presetButtons)
                button.ApplyTheme(theme);

            foreach (FramingRow row in _rows.Values)
                row.ApplyTheme(theme);

            _adaptiveToggle.OnBrush = accent;
            _adaptiveToggle.OffBrush = new SolidColorBrush(theme.TrackBackground);
            _adaptiveToggle.OnKnobBrush = new SolidColorBrush(theme.AccentForeground);
            _adaptiveToggle.OffKnobBrush = muted;
            _adaptiveToggle.BorderBrush = muted;
            _adaptiveToggle.InvalidateVisual();
        }

        public void SetCamera(string cameraName)
        {
            _hasCamera = !string.IsNullOrEmpty(cameraName);
            _cameraLabel.Text = _hasCamera ? cameraName : "no camera found";
        }

        /// <summary>Rebuilds the framing rows to match the controls this camera actually has.</summary>
        public void SetFramingControls(IList<CameraControlRange> ranges, IDictionary<CameraProperty, int> current)
        {
            bool signatureChanged = ranges.Count != _rows.Count;
            if (!signatureChanged)
            {
                foreach (CameraControlRange range in ranges)
                {
                    if (!_rows.ContainsKey(range.Property))
                    {
                        signatureChanged = true;
                        break;
                    }
                }
            }

            if (signatureChanged)
                RebuildFramingRows(ranges);

            foreach (CameraControlRange range in ranges)
            {
                FramingRow row;
                if (!_rows.TryGetValue(range.Property, out row))
                    continue;
                int value;
                if (current != null && current.TryGetValue(range.Property, out value))
                    row.SetValue(value);
            }

            bool hasFraming = ranges.Count > 0;
            _framingRows.Visibility = hasFraming ? Visibility.Visible : Visibility.Collapsed;
            _presetRow.Visibility = hasFraming ? Visibility.Visible : Visibility.Collapsed;
            _framingEmptyLabel.Visibility = hasFraming ? Visibility.Collapsed : Visibility.Visible;
            if (!hasFraming)
            {
                _framingEmptyLabel.Text = _hasCamera
                    ? "This camera exposes no framing controls."
                    : "No camera is attached.";
            }
        }

        public void SetAdaptiveImage(bool enabled, bool supported, bool sensorAvailable, double lux, IList<AppliedTone> applied, string cameraName)
        {
            _suppressToggleEvents = true;
            _adaptiveToggle.IsOn = enabled && supported && sensorAvailable;
            _suppressToggleEvents = false;

            _adaptiveLabel.Text = "Adaptive image";
            bool usable = supported && sensorAvailable;
            _adaptiveToggle.IsEnabled = usable;
            _adaptiveToggle.Opacity = usable ? 1.0 : 0.4;

            if (!sensorAvailable)
            {
                _detailLabel.Text = "No ambient light sensor detected";
                return;
            }

            if (!supported)
            {
                _detailLabel.Text = string.IsNullOrEmpty(cameraName)
                    ? "No camera exposes adjustable image controls"
                    : cameraName + " exposes no adjustable image controls";
                return;
            }

            string ambient = string.Format(CultureInfo.CurrentCulture, "{0:0} lux", lux);
            if (!enabled)
            {
                _detailLabel.Text = ambient + Separator + cameraName;
                return;
            }

            _detailLabel.Text = ambient + Separator + DescribeApplied(applied);
        }

        private static string DescribeApplied(IList<AppliedTone> applied)
        {
            if (applied == null || applied.Count == 0)
                return "no adjustment needed";

            var text = new System.Text.StringBuilder();
            foreach (AppliedTone tone in applied)
            {
                if (text.Length > 0)
                    text.Append(", ");
                text.Append(CameraProperties.DisplayName(tone.Property).ToLowerInvariant());
                text.Append(' ');
                text.Append(tone.Value.ToString(CultureInfo.CurrentCulture));
            }
            return text.ToString();
        }

        private void RebuildFramingRows(IList<CameraControlRange> ranges)
        {
            _framingRows.Children.Clear();
            _rows.Clear();

            foreach (CameraControlRange range in ranges)
            {
                var row = new FramingRow(range);
                row.Changed += (s, e) =>
                {
                    EventHandler<FramingChangedEventArgs> handler = FramingChanged;
                    if (handler != null)
                        handler(this, e);
                };
                row.ApplyTheme(_theme);
                _rows[range.Property] = row;
                _framingRows.Children.Add(row.Element);
            }
        }

        private void AddPreset(string text, FramingPreset preset)
        {
            var button = new ChipButton(text);
            button.Clicked += (s, e) =>
            {
                EventHandler<FramingPresetEventArgs> handler = PresetRequested;
                if (handler != null)
                    handler(this, new FramingPresetEventArgs(preset));
            };
            _presetButtons.Add(button);
            _presetRow.Children.Add(button);
        }

        /// <summary>Reflects face-following state, including why it is unavailable when it is.</summary>
        public void SetAutoFraming(bool enabled, bool supported, bool tracking, string status, int frames)
        {
            _suppressToggleEvents = true;
            _followToggle.IsOn = enabled && supported;
            _suppressToggleEvents = false;

            _followLabel.Text = "Follow my face";
            _followToggle.IsEnabled = supported;
            _followToggle.Opacity = supported ? 1.0 : 0.4;

            if (!supported)
            {
                _followDetail.Text = _hasCamera
                    ? "This camera cannot be reframed"
                    : "No camera is attached";
                return;
            }

            if (!enabled)
            {
                _followDetail.Text = "Off" + Separator + "uses the camera to find you";
                return;
            }

            // While following continuously "Following" says everything. In the still style what the
            // camera is doing at this second - holding, or easing into a new position - is the
            // whole point of the mode, so the engine's own words are shown instead.
            _followDetail.Text = tracking
                ? string.Format(CultureInfo.CurrentCulture, "{0}{1}{2} frames examined",
                    _calmActive ? Capitalise(status) : "Following", Separator, frames)
                : status;
        }

        private static string Capitalise(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            return char.ToUpper(text[0], CultureInfo.CurrentCulture) + text.Substring(1);
        }

        /// <summary>Shows how tightly following should frame you, and lets it be dragged.</summary>
        public void SetTightness(double targetFaceHeight, bool supported)
        {
            _suppressTightnessEvents = true;
            _tightnessSlider.AnimateTo(FramingTightness.ToSlider(targetFaceHeight), TimeSpan.Zero);
            _suppressTightnessEvents = false;

            _tightnessValue.Text = string.Format(CultureInfo.CurrentCulture, "{0:0.0}%", targetFaceHeight * 100);
            _tightnessRow.IsEnabled = supported;
            _tightnessRow.Opacity = supported ? 1.0 : 0.4;
        }

        /// <summary>
        /// Reflects the still framing style. The two style switches are mutually exclusive, which
        /// the caller enforces - the panel only ever shows what is actually in effect.
        /// </summary>
        public void SetCalmMode(bool enabled, bool supported)
        {
            _calmActive = enabled && supported;

            _suppressToggleEvents = true;
            _calmToggle.IsOn = _calmActive;
            _suppressToggleEvents = false;

            _calmToggle.IsEnabled = supported;
            _calmToggle.Opacity = supported ? 1.0 : 0.4;
            _calmDetail.Text = _calmActive
                ? "moves once you settle, then stays put"
                : "hold the shot still for everyone else";
        }

        private Grid BuildCalmRow()
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(_calmLabel);
            text.Children.Add(_calmDetail);

            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 0);
            Grid.SetColumn(_calmToggle, 1);
            row.Children.Add(text);
            row.Children.Add(_calmToggle);
            return row;
        }

        private void OnCalmToggled(object sender, EventArgs e)
        {
            if (_suppressToggleEvents)
                return;
            EventHandler<AdaptiveToggleEventArgs> handler = CalmModeToggled;
            if (handler != null)
                handler(this, new AdaptiveToggleEventArgs(_calmToggle.IsOn));
        }

        private Grid BuildTightnessRow()
        {
            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            Grid.SetColumn(_tightnessLabel, 0);
            Grid.SetColumn(_tightnessSlider, 1);
            Grid.SetColumn(_tightnessValue, 2);
            row.Children.Add(_tightnessLabel);
            row.Children.Add(_tightnessSlider);
            row.Children.Add(_tightnessValue);
            return row;
        }

        private void OnTightnessChanged(object sender, SliderValueEventArgs e)
        {
            if (_suppressTightnessEvents)
                return;

            double target = FramingTightness.FromSlider(e.Value);
            _tightnessValue.Text = string.Format(CultureInfo.CurrentCulture, "{0:0}%", target * 100);

            EventHandler<TightnessChangedEventArgs> handler = TightnessChanged;
            if (handler != null)
                handler(this, new TightnessChangedEventArgs(target, e.IsDragging));
        }

        private Grid BuildFollowRow()
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(_followLabel);
            text.Children.Add(_followDetail);

            var row = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 0);
            Grid.SetColumn(_followToggle, 1);
            row.Children.Add(text);
            row.Children.Add(_followToggle);
            return row;
        }

        private void OnFollowToggled(object sender, EventArgs e)
        {
            if (_suppressToggleEvents)
                return;
            EventHandler<AdaptiveToggleEventArgs> handler = AutoFramingToggled;
            if (handler != null)
                handler(this, new AdaptiveToggleEventArgs(_followToggle.IsOn));
        }

        private void Build()
        {
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(_titleLabel, 0);
            Grid.SetColumn(_cameraLabel, 1);
            header.Children.Add(_titleLabel);
            header.Children.Add(_cameraLabel);

            var adaptiveText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            adaptiveText.Children.Add(_adaptiveLabel);
            adaptiveText.Children.Add(_detailLabel);

var adaptiveRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            adaptiveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            adaptiveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(adaptiveText, 0);
            Grid.SetColumn(_adaptiveToggle, 1);
            adaptiveRow.Children.Add(adaptiveText);
            adaptiveRow.Children.Add(_adaptiveToggle);

            Children.Add(header);
            Children.Add(_framingRows);
            Children.Add(_framingEmptyLabel);
            Children.Add(_presetRow);
            Children.Add(_followRow);
            Children.Add(_tightnessRow);
            Children.Add(_calmRow);
            Children.Add(adaptiveRow);
        }

        private void OnAdaptiveToggled(object sender, EventArgs e)
        {
            if (_suppressToggleEvents)
                return;
            EventHandler<AdaptiveToggleEventArgs> handler = AdaptiveImageToggled;
            if (handler != null)
                handler(this, new AdaptiveToggleEventArgs(_adaptiveToggle.IsOn));
        }

        /// <summary>One labelled slider bound to a single camera control's real range.</summary>
        private sealed class FramingRow
        {
            private readonly CameraControlRange _range;
            private readonly TextBlock _label;
            private readonly TextBlock _value;
            private readonly SliderTrack _slider;
            private readonly Grid _grid;

            private bool _suppress;

            public FramingRow(CameraControlRange range)
            {
                _range = range;

                _label = new TextBlock
                {
                    Text = range.Property.ToString(),
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center
                };

                _value = new TextBlock
                {
                    FontSize = 11.5,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };

                _slider = new SliderTrack { Step = 0.05, VerticalAlignment = VerticalAlignment.Center };
                _slider.ValueChanged += OnSliderChanged;

                _grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
                _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
                Grid.SetColumn(_label, 0);
                Grid.SetColumn(_slider, 1);
                Grid.SetColumn(_value, 2);
                _grid.Children.Add(_label);
                _grid.Children.Add(_slider);
                _grid.Children.Add(_value);
            }

            public event EventHandler<FramingChangedEventArgs> Changed;

            public UIElement Element { get { return _grid; } }

            public void ApplyTheme(Theme theme)
            {
                _label.Foreground = new SolidColorBrush(theme.Muted);
                _value.Foreground = new SolidColorBrush(theme.Muted);
                _slider.FillBrush = new SolidColorBrush(theme.Accent);
                _slider.TrackBrush = new SolidColorBrush(theme.TrackBackground);
                _slider.ThumbBrush = new SolidColorBrush(theme.IsDark ? Color.FromRgb(0x45, 0x45, 0x45) : Colors.White);
                _slider.ThumbBorderBrush = new SolidColorBrush(theme.Border);
                _slider.InvalidateVisual();
            }

            public void SetValue(int value)
            {
                _suppress = true;
                _slider.AnimateTo(_range.ToNormalised(value), TimeSpan.Zero);
                _suppress = false;
                _value.Text = value.ToString(CultureInfo.CurrentCulture);
            }

            private void OnSliderChanged(object sender, SliderValueEventArgs e)
            {
                if (_suppress)
                    return;

                int value = _range.FromNormalised(e.Value);
                _value.Text = value.ToString(CultureInfo.CurrentCulture);

                EventHandler<FramingChangedEventArgs> handler = Changed;
                if (handler != null)
                    handler(this, new FramingChangedEventArgs(_range.Property, value, e.IsDragging));
            }
        }
    }
}
