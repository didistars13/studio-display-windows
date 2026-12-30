using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// A small pill-shaped button. A Border rather than a styled Button: retemplating a Button with
    /// no XAML to declare the template in is more ceremony than the two states here need.
    /// </summary>
    public sealed class ChipButton : Border
    {
        private readonly TextBlock _label;

        private Brush _idleBrush;
        private Brush _hoverBrush;
        private Theme _theme;
        private bool _isSelected;

        public ChipButton(string text)
        {
            _label = new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Child = _label;
            CornerRadius = new CornerRadius(13);
            Padding = new Thickness(11, 5, 11, 6);
            Margin = new Thickness(0, 0, 6, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;

            MouseEnter += (s, e) => Background = _hoverBrush;
            MouseLeave += (s, e) => Background = _idleBrush;
            MouseLeftButtonUp += OnClick;
        }

        public event EventHandler Clicked;

        /// <summary>Marks the chip as the current choice, for chips used as a segmented control.</summary>
        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value)
                    return;
                _isSelected = value;
                if (_theme != null)
                    ApplyTheme(_theme);
            }
        }

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;
            _idleBrush = new SolidColorBrush(_isSelected ? theme.Accent : theme.TrackBackground);
            _hoverBrush = _isSelected
                ? _idleBrush
                : new SolidColorBrush(theme.IsDark
                    ? Color.FromArgb(0x4A, 0xFF, 0xFF, 0xFF)
                    : Color.FromArgb(0x48, 0x00, 0x00, 0x00));

            Background = IsMouseOver ? _hoverBrush : _idleBrush;
            _label.Foreground = new SolidColorBrush(_isSelected ? theme.AccentForeground : theme.Foreground);
        }

        private void OnClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            EventHandler handler = Clicked;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}
