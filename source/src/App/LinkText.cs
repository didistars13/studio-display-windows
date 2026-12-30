using System;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// A line of text that can be clicked, quiet until the pointer is over it: the way
    /// "Quit and restore sleep" sat at the bottom of Studio Lid's panel.
    /// </summary>
    public sealed class LinkText : TextBlock
    {
        private Brush _idle;
        private Brush _hover;

        public LinkText(string text)
        {
            Text = text;
            FontSize = 13;
            Cursor = Cursors.Hand;
            Padding = new System.Windows.Thickness(0, 4, 0, 4);
            MouseEnter += (s, e) => Foreground = _hover;
            MouseLeave += (s, e) => Foreground = _idle;
            MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                EventHandler handler = Clicked;
                if (handler != null)
                    handler(this, EventArgs.Empty);
            };
        }

        public event EventHandler Clicked;

        public void ApplyTheme(Theme theme)
        {
            _idle = new SolidColorBrush(theme.Muted);
            _hover = new SolidColorBrush(theme.Accent);
            Foreground = IsMouseOver ? _hover : _idle;
        }
    }
}
