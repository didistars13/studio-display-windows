using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// Captures a shortcut by having it pressed rather than typed. Gestures are stored in the same
    /// text form the settings file uses, so the file and this control stay interchangeable.
    /// </summary>
    public sealed class HotkeyBox : Border
    {
        private readonly TextBlock _label;

        private string _gesture;
        private bool _capturing;
        private Theme _theme;

        public HotkeyBox(Theme theme)
        {
            _theme = theme;

            _label = new TextBlock
            {
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Child = _label;
            MinWidth = 132;
            CornerRadius = new CornerRadius(4);
            BorderThickness = new Thickness(1);
            Padding = new Thickness(10, 5, 10, 6);
            Focusable = true;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;

            MouseLeftButtonDown += (s, e) => { Focus(); e.Handled = true; };
            GotKeyboardFocus += (s, e) => SetCapturing(true);
            LostKeyboardFocus += (s, e) => SetCapturing(false);

            ApplyTheme(theme);
        }

        /// <summary>Raised once a complete gesture has been captured or the binding cleared.</summary>
        public event EventHandler Captured;

        public string Gesture
        {
            get { return _gesture; }
            set
            {
                _gesture = value;
                UpdateLabel();
            }
        }

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;
            Background = new SolidColorBrush(theme.TrackBackground);
            BorderBrush = new SolidColorBrush(_capturing ? theme.Accent : theme.Border);
            _label.Foreground = new SolidColorBrush(theme.Foreground);
            UpdateLabel();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!_capturing)
            {
                base.OnPreviewKeyDown(e);
                return;
            }

            e.Handled = true;

            if (e.Key == Key.Tab)
            {
                e.Handled = false;   // let the user leave without binding Tab
                return;
            }

            if (e.Key == Key.Escape || e.Key == Key.Delete || e.Key == Key.Back)
            {
                Gesture = string.Empty;
                Raise();
                return;
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (IsModifier(key))
                return;   // still waiting for the actual key

            string gesture = Compose(Keyboard.Modifiers, key);
            if (gesture == null)
                return;

            Gesture = gesture;
            Raise();
        }

        /// <summary>
        /// A bare letter would swallow that key everywhere in Windows, so at least one modifier is
        /// required. Function keys are allowed on their own, which is the usual exception.
        /// </summary>
        private static string Compose(ModifierKeys modifiers, Key key)
        {
            bool isFunctionKey = key >= Key.F1 && key <= Key.F24;
            if (modifiers == ModifierKeys.None && !isFunctionKey)
                return null;

            var text = new StringBuilder();
            if ((modifiers & ModifierKeys.Control) != 0) text.Append("Ctrl+");
            if ((modifiers & ModifierKeys.Alt) != 0) text.Append("Alt+");
            if ((modifiers & ModifierKeys.Shift) != 0) text.Append("Shift+");
            if ((modifiers & ModifierKeys.Windows) != 0) text.Append("Win+");
            text.Append(key.ToString());
            return text.ToString();
        }

        private static bool IsModifier(Key key)
        {
            return key == Key.LeftCtrl || key == Key.RightCtrl
                   || key == Key.LeftAlt || key == Key.RightAlt
                   || key == Key.LeftShift || key == Key.RightShift
                   || key == Key.LWin || key == Key.RWin
                   || key == Key.System;
        }

        private void SetCapturing(bool capturing)
        {
            _capturing = capturing;
            BorderBrush = new SolidColorBrush(capturing ? _theme.Accent : _theme.Border);
            UpdateLabel();
        }

        private void UpdateLabel()
        {
            if (_capturing)
            {
                _label.Text = "press keys…";
                _label.Foreground = new SolidColorBrush(_theme.Muted);
                return;
            }

            bool empty = string.IsNullOrEmpty(_gesture);
            _label.Text = empty ? "not set" : _gesture;
            _label.Foreground = new SolidColorBrush(empty ? _theme.Muted : _theme.Foreground);
        }

        private void Raise()
        {
            EventHandler handler = Captured;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}
