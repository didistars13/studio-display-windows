using System;
using System.Drawing;
using System.Windows.Forms;

namespace Gaffer.App
{
    /// <summary>
    /// The app's presence on the taskbar: Studio Lid's little screen in the notification area,
    /// with a dot in it while the laptop is kept awake. A left or right click opens the panel, a middle click switches Auto brightness.
    /// </summary>
    public sealed class TrayPresence : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _adaptiveItem;
        private readonly ToolStripMenuItem _startupItem;

        private Icon _currentIcon;
        private string _lastSignature;

        public TrayPresence(Theme theme)
        {
            _adaptiveItem = new ToolStripMenuItem("Brightness by itself (Auto)") { CheckOnClick = false };
            _adaptiveItem.Click += (s, e) => Raise(AdaptiveToggleRequested);

            var resetItem = new ToolStripMenuItem("Forget my brightness taste");
            resetItem.Click += (s, e) => Raise(ResetOffsetRequested);

            _startupItem = new ToolStripMenuItem("Start with Windows") { CheckOnClick = false };
            _startupItem.Click += (s, e) => Raise(StartupToggleRequested);

            var settingsItem = new ToolStripMenuItem("Settings...");
            settingsItem.Click += (s, e) => Raise(SettingsRequested);

            var exitItem = new ToolStripMenuItem("Quit Studio Display");
            exitItem.Click += (s, e) => Raise(ExitRequested);

            _menu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new MenuColors(theme.IsDark)),
                ShowImageMargin = false,
                BackColor = theme.IsDark ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(0xF9, 0xF9, 0xF9),
                ForeColor = theme.IsDark ? Color.White : Color.FromArgb(0x1A, 0x1A, 0x1A)
            };
            _menu.Items.AddRange(new ToolStripItem[]
            {
                _adaptiveItem,
                resetItem,
                new ToolStripSeparator(),
                _startupItem,
                settingsItem,
                new ToolStripSeparator(),
                exitItem
            });

            // No right-click menu: left or right, a click opens the one panel, where everything is.
            // (The menu is still built, so the items stay wired for whoever wants it back.)
            _notifyIcon = new NotifyIcon
            {
                Text = AppPaths.ProductName,
                Visible = true
            };
            _notifyIcon.MouseUp += OnMouseUp;
        }

        public event EventHandler PanelRequested;
        public event EventHandler AdaptiveToggleRequested;
        public event EventHandler ResetOffsetRequested;
        public event EventHandler StartupToggleRequested;
        public event EventHandler SettingsRequested;
        public event EventHandler ExitRequested;

        /// <summary>Forces the next <see cref="Update"/> to redraw, after something outside its inputs changed.</summary>
        public void Invalidate()
        {
            _lastSignature = null;
        }

        /// <summary>Redraws the glyph and tooltip. Cheap to call often - repaints only on real change.</summary>
        public void Update(string deviceName, double level, double nits, BrightnessMode mode, bool connected, bool lidAwake, bool lidAttention)
        {
            string signature = string.Format("{0}|{1:0.###}|{2:0}|{3}|{4}|{5}|{6}|{7}", deviceName, level, nits, mode, connected, lidAwake, lidAttention, IsTaskbarLight());
            if (signature == _lastSignature)
                return;
            _lastSignature = signature;

            bool auto = mode == BrightnessMode.Auto;
            // (Not asked here any more: whether the app starts with Windows. That question starts
            // a small Windows program and made the panel wait for it now and then.)
            _adaptiveItem.Checked = auto;
            _notifyIcon.Text = BuildTooltip(level, nits, mode, connected, lidAwake);

            int size = SystemInformation.SmallIconSize.Width;
            Icon icon = TrayIconRenderer.Render(lidAwake, lidAttention, IsTaskbarLight(), size);

            Icon previous = _currentIcon;
            _currentIcon = icon;
            _notifyIcon.Icon = icon;
            if (previous != null)
                previous.Dispose();
        }

        /// <summary>NotifyIcon.Text is capped at 63 characters, so this stays terse.</summary>
        private static string BuildTooltip(double level, double nits, BrightnessMode mode, bool connected, bool lidAwake)
        {
            string way = mode == BrightnessMode.Auto ? "auto" : (mode == BrightnessMode.Schedule ? "clock" : "manual");
            string text = AppPaths.ProductName + "\n" + (connected
                ? string.Format("{0:0}%  {1:0} nits  ({2})", level * 100, nits, way)
                : "Screen not found");
            text += "\n" + (lidAwake ? "Lid closed: stays awake" : "Lid closed: sleeps");
            return text.Length > 62 ? text.Substring(0, 62) : text;
        }

        private static bool IsTaskbarLight()
        {
            object value = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 0);
            return value is int && (int)value != 0;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetMessageTime();

        /// <summary>How long the last click on the icon had to wait before the app got to it, in milliseconds.</summary>
        public static int LastClickWait { get; private set; }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            LastClickWait = unchecked(Environment.TickCount - GetMessageTime());
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)
                Raise(PanelRequested);
            else if (e.Button == MouseButtons.Middle)
                Raise(AdaptiveToggleRequested);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            if (_currentIcon != null)
            {
                _currentIcon.Dispose();
                _currentIcon = null;
            }
        }

        /// <summary>Enough of the colour table to keep the menu from looking like Windows 7.</summary>
        private sealed class MenuColors : ProfessionalColorTable
        {
            private readonly bool _dark;

            public MenuColors(bool dark)
            {
                _dark = dark;
                UseSystemColors = false;
            }

            private Color Surface { get { return _dark ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(0xF9, 0xF9, 0xF9); } }
            private Color Hover { get { return _dark ? Color.FromArgb(0x3A, 0x3A, 0x3A) : Color.FromArgb(0xE8, 0xE8, 0xE8); } }
            private Color Edge { get { return _dark ? Color.FromArgb(0x3F, 0x3F, 0x3F) : Color.FromArgb(0xE0, 0xE0, 0xE0); } }

            public override Color ToolStripDropDownBackground { get { return Surface; } }
            public override Color ImageMarginGradientBegin { get { return Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Surface; } }
            public override Color ImageMarginGradientEnd { get { return Surface; } }
            public override Color MenuBorder { get { return Edge; } }
            public override Color MenuItemBorder { get { return Hover; } }
            public override Color MenuItemSelected { get { return Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
            public override Color MenuItemPressedGradientBegin { get { return Hover; } }
            public override Color MenuItemPressedGradientEnd { get { return Hover; } }
            public override Color SeparatorDark { get { return Edge; } }
            public override Color SeparatorLight { get { return Edge; } }
            public override Color CheckBackground { get { return Hover; } }
            public override Color CheckSelectedBackground { get { return Hover; } }
        }
    }
}
