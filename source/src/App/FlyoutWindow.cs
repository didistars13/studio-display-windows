using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Gaffer.App
{
    /// <summary>
    /// Window behaviour shared by every Gaffer flyout: placement, the entrance animation, light
    /// dismiss on Escape or focus loss, and staying out of Alt-Tab and the taskbar.
    ///
    /// Two rendering paths. On Windows 11 22H2 and later the window asks DWM for the acrylic
    /// material and rounded corners the system's own flyouts use. Older builds cannot, so the
    /// window turns transparent and draws its own card and shadow.
    ///
    /// The choice is made in the constructor: AllowsTransparency uses a layered window, which
    /// suppresses DWM materials, and it cannot change once the handle exists.
    /// </summary>
    public abstract class FlyoutWindow : Window
    {
        protected const double ShadowMargin = 16;

        private readonly bool _useSystemBackdrop;
        private readonly DropShadowEffect _shadow;
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly FrameworkElement _card;

        protected FlyoutWindow(FrameworkElement card, bool dark)
        {
            if (card == null) throw new ArgumentNullException("card");
            _card = card;
            _useSystemBackdrop = WindowEffects.SupportsSystemBackdrop;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = !_useSystemBackdrop;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            double gutter = _useSystemBackdrop ? 0 : ShadowMargin;
            card.Margin = new Thickness(gutter);
            card.RenderTransform = _slide;

            if (!_useSystemBackdrop)
            {
                _shadow = new DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 3,
                    Direction = 270,
                    Color = Colors.Black,
                    Opacity = ShadowOpacity(dark)
                };
                card.Effect = _shadow;
            }

            Content = card;
            Width = card.Width + gutter * 2;

            PreviewKeyDown += OnPreviewKeyDown;
            MouseWheel += OnMouseWheelReceived;
            Deactivated += (s, e) => Hide();
        }

        /// <summary>True when DWM is drawing the background, so the card must not paint over it.</summary>
        public bool UsesSystemBackdrop { get { return _useSystemBackdrop; } }

        /// <summary>
        /// Opens the window once where nobody sees it and closes it again. Making a window for the
        /// first time is the slow part (about a third of a second); done at start, the first click
        /// on the icon finds it ready.
        /// </summary>
        public void Prewarm()
        {
            if (IsVisible)
                return;
            try
            {
                Left = -20000;
                Top = -20000;
                Opacity = 0;
                ShowActivated = false;      // must not take the keyboard away from what the user is doing
                Show();
                UpdateLayout();
                Hide();
            }
            catch (Exception)
            {
            }
            finally
            {
                ShowActivated = true;
            }
        }

        public void ShowAt(Point topLeft)
        {
            Left = topLeft.X;
            Top = topLeft.Y;

            if (!IsVisible)
            {
                Opacity = 0;
                _slide.Y = 10;
                Show();
                AnimateIn();
            }

            Activate();
            OnShown();

            // Once the window has a real size, put it back inside the work area: a measurement error
            // would otherwise show up as a clipped edge.
            ClampIntoView();
        }

        private void ClampIntoView()
        {
            if (ActualWidth <= 1 || ActualHeight <= 1)
                return;

            Rect workArea = new Rect(
                SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top,
                SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);

            Point corrected = FlyoutPlacement.ClampIntoWorkArea(
                new Point(Left, Top), workArea, new Size(ActualWidth, ActualHeight),
                FlyoutPlacement.DefaultMargin);

            if (Math.Abs(corrected.X - Left) > 0.5) Left = corrected.X;
            if (Math.Abs(corrected.Y - Top) > 0.5) Top = corrected.Y;
        }

        /// <summary>
        /// Full window size including the shadow gutter, so placement is known before showing.
        ///
        /// Measures the card rather than the window: a Window that has never been shown reports a
        /// too-small DesiredSize, which placed the panel too low and clipped its bottom edge the
        /// first time it opened - and looked fine on every open after that, because by then the
        /// window had a real layout.
        /// </summary>
        public Size MeasureDesiredSize()
        {
            _card.Measure(new Size(Width, double.PositiveInfinity));
            double height = _card.DesiredSize.Height;
            if (height <= 1)
                height = ActualHeight > 1 ? ActualHeight : 170;
            return new Size(Width, height);
        }

        protected void ApplyShadowForTheme(bool dark)
        {
            if (_shadow != null)
                _shadow.Opacity = ShadowOpacity(dark);
            if (_useSystemBackdrop)
                WindowEffects.UseDarkFrame(new WindowInteropHelper(this).Handle, dark);
        }

        /// <summary>Called after the panel becomes visible - a good place to set focus.</summary>
        protected virtual void OnShown()
        {
        }

        /// <summary>Scrolling anywhere over the panel, not only over a control.</summary>
        protected virtual void OnWheel(bool up)
        {
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            IntPtr handle = new WindowInteropHelper(this).Handle;
            WindowEffects.MakeToolWindow(handle);

            if (!_useSystemBackdrop)
                return;

            // WPF paints an opaque window surface by default, which would sit on top of whatever
            // DWM composited underneath. Clearing it is what lets the material through.
            HwndSource source = HwndSource.FromHwnd(handle);
            if (source != null && source.CompositionTarget != null)
                source.CompositionTarget.BackgroundColor = Colors.Transparent;

            WindowEffects.UseRoundedCorners(handle);
            WindowEffects.TryUseAcrylicBackdrop(handle);
        }

        private static double ShadowOpacity(bool dark)
        {
            return dark ? 0.45 : 0.22;
        }

        private void OnMouseWheelReceived(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled)
                return;
            OnWheel(e.Delta > 0);
            e.Handled = true;
        }

        private void AnimateIn()
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(140)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

            _slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(10, 0, new Duration(TimeSpan.FromMilliseconds(200)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;
            Hide();
            e.Handled = true;
        }
    }
}
