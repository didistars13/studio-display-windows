using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Gaffer.App
{
    /// <summary>
    /// A window that shows what our camera gives, exactly as a call program would get it: so the
    /// following and zooming can be seen and tried without starting a call.
    ///
    /// While it is open it counts as one more program watching the camera, which is what switches
    /// the real camera on; closing it lets the camera go off again.
    /// </summary>
    public sealed class CameraPreviewWindow : Window
    {
        private const int ShownWidth = CameraFollowHost.PictureWidth / 2;
        private const int ShownHeight = CameraFollowHost.PictureHeight / 2;

        private readonly CameraFollowHost _camera;
        private readonly WriteableBitmap _bitmap;
        private readonly TextBlock _caption;
        private readonly TextBlock _waiting;
        private readonly DispatcherTimer _timer;
        private readonly byte[] _picture = new byte[CameraFollowHost.PictureBytes];
        private readonly int[] _pixels = new int[ShownWidth * ShownHeight];
        private int _lastCount = -1;

        public CameraPreviewWindow(CameraFollowHost camera, Theme theme)
        {
            _camera = camera;

            Title = "Studio Display camera";
            Icon = AppIconSource.Get();
            Width = 720;
            Height = 470;
            MinWidth = 360;
            MinHeight = 260;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x14));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            _bitmap = new WriteableBitmap(ShownWidth, ShownHeight, 96, 96, PixelFormats.Bgr32, null);
            var image = new Image { Source = _bitmap, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Linear);     // the quick kind: drawn by the graphics card

            _waiting = new TextBlock
            {
                Text = "Starting the camera...",
                Foreground = new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)),
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _caption = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)),
                FontSize = 12.5,
                Margin = new Thickness(14, 8, 14, 10),
                TextWrapping = TextWrapping.Wrap
            };

            var picture = new Grid();
            picture.Children.Add(image);
            picture.Children.Add(_waiting);

            var layout = new DockPanel();
            DockPanel.SetDock(_caption, Dock.Bottom);
            layout.Children.Add(_caption);
            layout.Children.Add(picture);
            Content = layout;

            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
            _timer.Tick += (s, e) => Refresh();

            Loaded += (s, e) =>
            {
                WindowEffects.UseDarkFrame(new System.Windows.Interop.WindowInteropHelper(this).Handle, true);
                _camera.PreviewOpen = true;
                _timer.Start();
            };
            Closed += (s, e) =>
            {
                _timer.Stop();
                _camera.PreviewOpen = false;
            };
        }

        private void Refresh()
        {
            string blur = !_camera.Blur ? string.Empty
                : _camera.BlurState == "on" ? ", room blurred"
                : _camera.BlurState == "unavailable" ? ", blur cannot find you"
                : ", blur starting";
            _caption.Text = _camera.Status + blur + "   Step back from the screen: the picture should move in on you. "
                            + "This is what call programs get from the camera \"" + CameraFollowHost.CameraName + "\".";

            int count;
            if (!_camera.CopyLatestPicture(_picture, out count))
            {
                _waiting.Visibility = Visibility.Visible;
                return;
            }
            _waiting.Visibility = Visibility.Collapsed;
            if (count == _lastCount)
                return;
            _lastCount = count;

            Convert();
            _bitmap.WritePixels(new Int32Rect(0, 0, ShownWidth, ShownHeight), _pixels, ShownWidth * 4, 0);
        }

        /// <summary>
        /// The camera's picture (brightness plane, then colour pairs) to ordinary screen colours,
        /// at half size, and turned left to right so it reads like a mirror.
        /// </summary>
        private void Convert()
        {
            int width = CameraFollowHost.PictureWidth, height = CameraFollowHost.PictureHeight;
            int colour = width * height;
            for (int y = 0; y < ShownHeight; y++)
            {
                int lumaRow = y * 2 * width;
                int colourRow = colour + y * width;
                int target = y * ShownWidth + ShownWidth - 1;
                for (int x = 0; x < ShownWidth; x++)
                {
                    int c = 298 * (_picture[lumaRow + x * 2] - 16) + 128;
                    int d = _picture[colourRow + x * 2] - 128;
                    int e = _picture[colourRow + x * 2 + 1] - 128;
                    int r = (c + 409 * e) >> 8;
                    int g = (c - 100 * d - 208 * e) >> 8;
                    int b = (c + 516 * d) >> 8;
                    if (r < 0) r = 0; else if (r > 255) r = 255;
                    if (g < 0) g = 0; else if (g > 255) g = 255;
                    if (b < 0) b = 0; else if (b > 255) b = 255;
                    _pixels[target - x] = (r << 16) | (g << 8) | b;
                }
            }
        }
    }
}
