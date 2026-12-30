using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// One card of the panel, in Studio Lid's manner: a softly tinted rounded box with a bold
    /// line saying what it is, a quieter line saying what it is doing, and a big switch.
    /// The lid, the camera and the microphone each get one. More can be put under the two lines.
    /// </summary>
    public sealed class SwitchRow : Border
    {
        private readonly TextBlock _title;
        private readonly TextBlock _detail;
        private readonly ToggleSwitch _toggle;
        private readonly StackPanel _body;
        private Theme _theme;
        private bool _suppress;

        public SwitchRow(string title, Theme theme)
        {
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(12, 8, 12, 10);
            Margin = new Thickness(0, 8, 0, 0);
            SnapsToDevicePixels = true;

            _title = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold };
            _detail = new TextBlock
            {
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _toggle = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            _toggle.Toggled += OnToggled;

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(_title);
            text.Children.Add(_detail);

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 0);
            Grid.SetColumn(_toggle, 1);
            head.Children.Add(text);
            head.Children.Add(_toggle);

            _body = new StackPanel();
            _body.Children.Add(head);
            Child = _body;

            ApplyTheme(theme);
        }

        public event EventHandler<AdaptiveToggleEventArgs> Toggled;

        public bool IsOn { get { return _toggle.IsOn; } }

        /// <summary>Puts something more into the card, under its two lines.</summary>
        public void AddBelow(UIElement element)
        {
            _body.Children.Add(element);
        }

        public void Set(bool on, bool available, string detail)
        {
            Set(on, available, null, detail);
        }

        public void Set(bool on, bool available, string title, string detail)
        {
            _suppress = true;
            _toggle.IsOn = on && available;
            _suppress = false;

            _toggle.IsEnabled = available;
            _toggle.Opacity = available ? 1.0 : 0.4;
            if (title != null)
                _title.Text = title;
            _detail.Text = detail ?? string.Empty;
            _detail.ToolTip = detail;
            Tint();
        }

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;
            _title.Foreground = new SolidColorBrush(theme.Foreground);
            _detail.Foreground = new SolidColorBrush(theme.Muted);

            _toggle.OnBrush = new SolidColorBrush(theme.Accent);
            _toggle.OffBrush = new SolidColorBrush(theme.Muted);
            _toggle.OnKnobBrush = new SolidColorBrush(theme.SurfaceOpaque);
            _toggle.OffKnobBrush = new SolidColorBrush(theme.SurfaceOpaque);
            _toggle.BorderBrush = null;
            _toggle.InvalidateVisual();
            Tint();
        }

        /// <summary>The card takes a breath of the accent colour while its switch is on.</summary>
        private void Tint()
        {
            if (_theme != null)
                Background = new SolidColorBrush(_toggle.IsOn ? _theme.CardOn : _theme.CardOff);
        }

        private void OnToggled(object sender, EventArgs e)
        {
            Tint();
            if (_suppress)
                return;
            EventHandler<AdaptiveToggleEventArgs> handler = Toggled;
            if (handler != null)
                handler(this, new AdaptiveToggleEventArgs(_toggle.IsOn));
        }
    }
}
