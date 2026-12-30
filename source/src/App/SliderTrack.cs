using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Gaffer.App
{
    public sealed class SliderValueEventArgs : EventArgs
    {
        public SliderValueEventArgs(double value, bool isDragging)
        {
            Value = value;
            IsDragging = isDragging;
        }

        public double Value { get; private set; }

        /// <summary>True while the pointer is still down, so callers can throttle writes and commit on release.</summary>
        public bool IsDragging { get; private set; }
    }

    /// <summary>
    /// A brightness slider drawn directly rather than templated.
    ///
    /// Written as a custom element for three reasons: the Windows 11 thumb behaviour (inner dot
    /// grows on hover, shrinks on press) is a handful of lines here versus a large control
    /// template; the value can be animated when adaptive mode moves it, so the UI glides instead of
    /// jumping; and clicking the track jumps straight to that position, which the stock slider does
    /// not do by default.
    /// </summary>
    public sealed class SliderTrack : FrameworkElement
    {
        private const double TrackHeight = 6;
        private const double ThumbRadius = 10;

        private static readonly Duration DotDuration = new Duration(TimeSpan.FromMilliseconds(120));

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            "Value", typeof(double), typeof(SliderTrack),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private static readonly DependencyProperty DotRadiusProperty = DependencyProperty.Register(
            "DotRadius", typeof(double), typeof(SliderTrack),
            new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private bool _dragging;

        public SliderTrack()
        {
            Height = ThumbRadius * 2 + 4;
            Focusable = true;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
        }

        public event EventHandler<SliderValueEventArgs> ValueChanged;

        /// <summary>Normalised 0..1 position.</summary>
        public double Value
        {
            get { return (double)GetValue(ValueProperty); }
            set { SetValue(ValueProperty, Clamp01(value)); }
        }

        private double DotRadius
        {
            get { return (double)GetValue(DotRadiusProperty); }
            set { SetValue(DotRadiusProperty, value); }
        }

        public Brush FillBrush { get; set; }
        public Brush TrackBrush { get; set; }
        public Brush ThumbBrush { get; set; }
        public Brush ThumbBorderBrush { get; set; }

        /// <summary>Step applied by arrow keys and the scroll wheel.</summary>
        public double Step { get; set; }

        /// <summary>Applies one step, as the scroll wheel does. Raises ValueChanged.</summary>
        public void Nudge(bool up)
        {
            double step = Step > 0 ? Step : 0.05;
            Commit(Value + (up ? step : -step), false);
        }

        /// <summary>Sets the value the way a drag would, so assistive technology has the same reach.</summary>
        public void SetValueFromAutomation(double value)
        {
            Commit(value, false);
        }

        /// <summary>Moves the slider without raising ValueChanged, gliding to the new position.</summary>
        public void AnimateTo(double value, TimeSpan duration)
        {
            if (_dragging)
                return;

            double target = Clamp01(value);
            if (duration <= TimeSpan.Zero || Math.Abs(target - Value) < 0.0005)
            {
                BeginAnimation(ValueProperty, null);
                Value = target;
                return;
            }

            var animation = new DoubleAnimation(target, new Duration(duration))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            };
            BeginAnimation(ValueProperty, animation);
        }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        {
            return new SliderTrackAutomationPeer(this);
        }

        protected override void OnRender(DrawingContext context)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 0 || height <= 0)
                return;

            double usable = Math.Max(0, width - ThumbRadius * 2);
            double centreY = height / 2;
            double thumbX = ThumbRadius + usable * Clamp01(Value);
            double trackRadius = TrackHeight / 2;

            // Unfilled remainder, then the accent fill up to the thumb.
            context.DrawRoundedRectangle(TrackBrush, null,
                new Rect(ThumbRadius - trackRadius, centreY - trackRadius, Math.Max(0, width - ThumbRadius * 2 + TrackHeight), TrackHeight),
                trackRadius, trackRadius);

            double fillWidth = thumbX - (ThumbRadius - trackRadius);
            if (fillWidth > 0)
            {
                context.DrawRoundedRectangle(FillBrush, null,
                    new Rect(ThumbRadius - trackRadius, centreY - trackRadius, fillWidth, TrackHeight),
                    trackRadius, trackRadius);
            }

            var thumbCentre = new Point(thumbX, centreY);
            var border = ThumbBorderBrush == null ? null : new Pen(ThumbBorderBrush, 1);
            context.DrawEllipse(ThumbBrush, border, thumbCentre, ThumbRadius, ThumbRadius);
            context.DrawEllipse(FillBrush, null, thumbCentre, DotRadius, DotRadius);
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            AnimateDot(5.0);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_dragging)
                AnimateDot(4.0);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _dragging = true;
            Focus();
            CaptureMouse();
            AnimateDot(3.2);
            Commit(PositionToValue(e.GetPosition(this).X), true);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
                Commit(PositionToValue(e.GetPosition(this).X), true);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_dragging)
                return;

            _dragging = false;
            ReleaseMouseCapture();
            AnimateDot(IsMouseOver ? 5.0 : 4.0);
            Commit(Value, false);
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            double step = Step > 0 ? Step : 0.05;
            Commit(Value + (e.Delta > 0 ? step : -step), false);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            double step = Step > 0 ? Step : 0.05;
            switch (e.Key)
            {
                case Key.Left:
                case Key.Down:
                    Commit(Value - step, false);
                    e.Handled = true;
                    break;
                case Key.Right:
                case Key.Up:
                    Commit(Value + step, false);
                    e.Handled = true;
                    break;
                case Key.Home:
                    Commit(0, false);
                    e.Handled = true;
                    break;
                case Key.End:
                    Commit(1, false);
                    e.Handled = true;
                    break;
            }
        }

        private void Commit(double value, bool dragging)
        {
            BeginAnimation(ValueProperty, null);
            double clamped = Clamp01(value);
            Value = clamped;

            EventHandler<SliderValueEventArgs> handler = ValueChanged;
            if (handler != null)
                handler(this, new SliderValueEventArgs(clamped, dragging));
        }

        private double PositionToValue(double x)
        {
            double usable = Math.Max(1, ActualWidth - ThumbRadius * 2);
            return (x - ThumbRadius) / usable;
        }

        private void AnimateDot(double radius)
        {
            BeginAnimation(DotRadiusProperty, new DoubleAnimation(radius, DotDuration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        private static double Clamp01(double value)
        {
            if (double.IsNaN(value)) return 0;
            if (value < 0) return 0;
            if (value > 1) return 1;
            return value;
        }
    }
}
