using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>What the user set for brightness by the clock.</summary>
    public sealed class ScheduleEditEventArgs : EventArgs
    {
        public TimeSpan DayStart { get; set; }
        public TimeSpan NightStart { get; set; }

        /// <summary>Slider positions, 0..1.</summary>
        public double DayLevel { get; set; }
        public double NightLevel { get; set; }

        /// <summary>A level slider is being dragged right now: this is its level, to show it on the screen.</summary>
        public double? PreviewLevel { get; set; }

        public bool IsDragging { get; set; }
    }

    /// <summary>
    /// The two lines under "Schedule" in the panel: when the day begins and how bright it is,
    /// when the night begins and how bright that is. Changed right here, without the settings
    /// window.
    /// </summary>
    public sealed class ScheduleEditor : StackPanel
    {
        private const int MinutesPerStep = 30;

        private readonly Row _day;
        private readonly Row _night;

        public ScheduleEditor(Theme theme)
        {
            Margin = new Thickness(0, 10, 0, 0);
            _day = new Row("Day", this);
            _night = new Row("Night", this);
            _night.Margin = new Thickness(0, 8, 0, 0);
            Children.Add(_day);
            Children.Add(_night);
            ApplyTheme(theme);
        }

        public event EventHandler<ScheduleEditEventArgs> Changed;

        public void ApplyTheme(Theme theme)
        {
            _day.ApplyTheme(theme);
            _night.ApplyTheme(theme);
        }

        /// <summary>Shows the values in force. A slider under the user's finger is left alone.</summary>
        public void Set(TimeSpan dayStart, double dayLevel, TimeSpan nightStart, double nightLevel)
        {
            _day.Set(dayStart, dayLevel);
            _night.Set(nightStart, nightLevel);
        }

        private void Raise(Row source, bool dragging)
        {
            EventHandler<ScheduleEditEventArgs> handler = Changed;
            if (handler == null)
                return;
            handler(this, new ScheduleEditEventArgs
            {
                DayStart = _day.Time,
                NightStart = _night.Time,
                DayLevel = _day.Level,
                NightLevel = _night.Level,
                PreviewLevel = source != null ? source.Level : (double?)null,
                IsDragging = dragging
            });
        }

        /// <summary>One line: a name, a time with a button on each side, a level slider and its percent.</summary>
        private sealed class Row : Grid
        {
            private readonly ScheduleEditor _owner;
            private readonly TextBlock _name;
            private readonly TextBlock _time;
            private readonly TextBlock _percent;
            private readonly Border _earlier;
            private readonly Border _later;
            private readonly SliderTrack _slider;
            private bool _dragging;
            private bool _suppress;

            public Row(string name, ScheduleEditor owner)
            {
                _owner = owner;
                _name = new TextBlock { Text = name, FontSize = 12, Width = 40, VerticalAlignment = VerticalAlignment.Center };
                _time = new TextBlock
                {
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Width = 42,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _percent = new TextBlock
                {
                    FontSize = 12,
                    Width = 36,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _earlier = StepButton("\u2212", "Half an hour earlier", () => Shift(-MinutesPerStep));
                _later = StepButton("+", "Half an hour later", () => Shift(MinutesPerStep));
                _slider = new SliderTrack { Step = 0.05, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
                _slider.ValueChanged += OnSlider;

                UIElement[] cells = { _name, _earlier, _time, _later, _slider, _percent };
                for (int i = 0; i < cells.Length; i++)
                {
                    ColumnDefinitions.Add(new ColumnDefinition
                    {
                        Width = cells[i] == _slider ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
                    });
                    SetColumn(cells[i], i);
                    Children.Add(cells[i]);
                }
            }

            public TimeSpan Time { get; private set; }
            public double Level { get { return _slider.Value; } }

            public void Set(TimeSpan time, double level)
            {
                Time = time;
                _time.Text = BrightnessSchedule.FormatTime(time);
                if (_dragging)
                    return;
                _suppress = true;
                _slider.AnimateTo(level, TimeSpan.Zero);
                _suppress = false;
                ShowPercent(level);
            }

            public void ApplyTheme(Theme theme)
            {
                var foreground = new SolidColorBrush(theme.Foreground);
                var muted = new SolidColorBrush(theme.Muted);
                _name.Foreground = muted;
                _time.Foreground = foreground;
                _percent.Foreground = muted;
                foreach (Border button in new[] { _earlier, _later })
                {
                    button.Background = new SolidColorBrush(theme.TrackBackground);
                    ((TextBlock)button.Child).Foreground = foreground;
                    button.Tag = theme;
                }
                _slider.FillBrush = new SolidColorBrush(theme.Accent);
                _slider.TrackBrush = new SolidColorBrush(theme.TrackBackground);
                _slider.ThumbBrush = new SolidColorBrush(theme.IsDark ? Color.FromRgb(0x45, 0x47, 0x4C) : Colors.White);
                _slider.ThumbBorderBrush = new SolidColorBrush(theme.IsDark
                    ? Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)
                    : Color.FromArgb(0x30, 0x00, 0x00, 0x00));
                _slider.InvalidateVisual();
            }

            private void ShowPercent(double level)
            {
                _percent.Text = string.Format(CultureInfo.CurrentCulture, "{0:0}%", level * 100);
            }

            private void Shift(int minutes)
            {
                double total = (Time.TotalMinutes + minutes) % (24 * 60);
                if (total < 0) total += 24 * 60;
                Time = TimeSpan.FromMinutes(total);
                _time.Text = BrightnessSchedule.FormatTime(Time);
                _owner.Raise(null, false);
            }

            private void OnSlider(object sender, SliderValueEventArgs e)
            {
                if (_suppress)
                    return;
                _dragging = e.IsDragging;
                ShowPercent(e.Value);
                _owner.Raise(this, e.IsDragging);
            }

            private static Border StepButton(string sign, string tip, Action click)
            {
                var button = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Cursor = Cursors.Hand,
                    ToolTip = tip,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = sign,
                        FontSize = 14,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, -2, 0, 0)
                    }
                };
                button.MouseEnter += (s, e) =>
                {
                    var theme = button.Tag as Theme;
                    if (theme != null)
                        button.Background = new SolidColorBrush(Color.FromArgb(90, theme.Accent.R, theme.Accent.G, theme.Accent.B));
                };
                button.MouseLeave += (s, e) =>
                {
                    var theme = button.Tag as Theme;
                    if (theme != null)
                        button.Background = new SolidColorBrush(theme.TrackBackground);
                };
                button.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    click();
                };
                return button;
            }
        }
    }
}
