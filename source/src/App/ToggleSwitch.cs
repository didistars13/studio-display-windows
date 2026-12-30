using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Gaffer.App
{
    /// <summary>
    /// Windows 11 style switch, drawn rather than templated so the knob can slide and swell on
    /// press. The animated knob position is what makes a toggle feel physical instead of binary; a
    /// snapped state change reads as a glitch at this size.
    /// </summary>
    public sealed class ToggleSwitch : FrameworkElement
    {
        private const double SwitchWidth = 46;
        private const double SwitchHeight = 23;

        private static readonly Duration SlideDuration = new Duration(TimeSpan.FromMilliseconds(160));

        private static readonly DependencyProperty KnobProgressProperty = DependencyProperty.Register(
            "KnobProgress", typeof(double), typeof(ToggleSwitch),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private static readonly DependencyProperty KnobRadiusProperty = DependencyProperty.Register(
            "KnobRadius", typeof(double), typeof(ToggleSwitch),
            new FrameworkPropertyMetadata(8.5, FrameworkPropertyMetadataOptions.AffectsRender));

        private bool _isOn;

        public ToggleSwitch()
        {
            Width = SwitchWidth;
            Height = SwitchHeight;
            Focusable = true;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
        }

        public event EventHandler Toggled;

        public Brush OnBrush { get; set; }
        public Brush OffBrush { get; set; }
        public Brush OnKnobBrush { get; set; }
        public Brush OffKnobBrush { get; set; }
        public Brush BorderBrush { get; set; }

        public bool IsOn
        {
            get { return _isOn; }
            set { SetState(value, animate: true, notify: false); }
        }

        /// <summary>
        /// Flips the switch exactly as a click does, notification included. Setting <see
        /// cref="IsOn"/> does not notify - that path reflects state the
        /// app already knows about, and raising Toggled there would feed it straight back.
        /// </summary>
        public void ToggleFromUser()
        {
            SetState(!_isOn, animate: true, notify: true);
        }

        /// <summary>Sets the visual state without animation, for first paint.</summary>
        public void InitialiseState(bool isOn)
        {
            SetState(isOn, animate: false, notify: false);
        }

        private double KnobProgress
        {
            get { return (double)GetValue(KnobProgressProperty); }
            set { SetValue(KnobProgressProperty, value); }
        }

        private double KnobRadius
        {
            get { return (double)GetValue(KnobRadiusProperty); }
            set { SetValue(KnobRadiusProperty, value); }
        }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        {
            return new ToggleSwitchAutomationPeer(this);
        }

        protected override void OnRender(DrawingContext context)
        {
            double radius = SwitchHeight / 2;
            var bounds = new Rect(0, 0, SwitchWidth, SwitchHeight);

            Brush track = _isOn ? OnBrush : OffBrush;
            var pen = BorderBrush == null || _isOn ? null : new Pen(BorderBrush, 1);
            context.DrawRoundedRectangle(track, pen, bounds, radius, radius);

            double travel = SwitchWidth - SwitchHeight;
            double knobX = radius + travel * KnobProgress;
            Brush knob = _isOn ? OnKnobBrush : OffKnobBrush;
            context.DrawEllipse(knob, null, new Point(knobX, radius), KnobRadius, KnobRadius);
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            AnimateKnob(9.0);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            AnimateKnob(8.5);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            AnimateKnob(9.5);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            AnimateKnob(IsMouseOver ? 9.0 : 8.5);
            SetState(!_isOn, animate: true, notify: true);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key != Key.Space && e.Key != Key.Enter)
                return;
            SetState(!_isOn, animate: true, notify: true);
            e.Handled = true;
        }

        private void SetState(bool isOn, bool animate, bool notify)
        {
            bool changed = _isOn != isOn;
            _isOn = isOn;

            if (animate)
            {
                BeginAnimation(KnobProgressProperty, new DoubleAnimation(isOn ? 1.0 : 0.0, SlideDuration)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            }
            else
            {
                BeginAnimation(KnobProgressProperty, null);
                KnobProgress = isOn ? 1.0 : 0.0;
            }

            InvalidateVisual();

            if (!notify || !changed)
                return;

            EventHandler handler = Toggled;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private void AnimateKnob(double radius)
        {
            BeginAnimation(KnobRadiusProperty, new DoubleAnimation(radius, new Duration(TimeSpan.FromMilliseconds(110)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
    }
}
