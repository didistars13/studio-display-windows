using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Gaffer.App
{
    /// <summary>
    /// "Screen off": the Apple screen has no button, and a laptop left working overnight keeps
    /// it lit. This makes every screen black; the app sets the backlight to its lowest beside it.
    /// A key press brings everything back; the mouse does not, so a nudged mouse cannot light
    /// the room.
    ///
    /// Why black windows and not Windows' own "turn the monitor off": this laptop only has the
    /// modern kind of standby (powercfg /a: "S0 Low Power Idle"), where a screen that is off is
    /// the first step into standby, and standby stops the work he wants to go on. Here nothing
    /// about the laptop's power changes: Windows still thinks the screen is on, and while it is
    /// dark the app asks Windows to stay awake and to leave the screen alone.
    ///
    /// The keyboard reaches us because the black window is the window in front. Should another
    /// program take the front (the helpers that work at night start programs all the time), the
    /// screen stays dark all the same, and a key is then noticed another way: Windows tells
    /// anybody when the last key or mouse move was, and a newer time with the pointer where it
    /// was and no mouse button down is a key. That key also reaches the program in front; it is
    /// one key, and the room stays dark until he wants light.
    ///
    /// Not done, on purpose: joining the input of the program in front to push past it
    /// (AttachThreadInput). The app's own thread would then wait on that program, and with a
    /// busy one the screen would come back late or not at all. Nor a keyboard hook: that is
    /// what a spy program does, and the virus guard here is quick to take things away.
    ///
    /// Tried 30 Dec 2026 on the real screen (5120 x 2880): the black window covers it to the
    /// pixel, the backlight reads 4 nits, a moved mouse leaves it dark, a key lights it and the
    /// brightness is back where it was. dark.log keeps a line for every dark and every light.
    /// </summary>
    public sealed class DarkScreen
    {
        private const uint EsContinuous = 0x80000000;
        private const uint EsSystemRequired = 0x00000001;
        private const uint EsDisplayRequired = 0x00000002;
        private const uint SwpNoActivate = 0x0010;
        private static readonly IntPtr Topmost = new IntPtr(-1);

        private readonly List<Window> _windows = new List<Window>();
        private readonly List<IntPtr> _handles = new List<IntPtr>();
        private readonly List<System.Drawing.Rectangle> _places = new List<System.Drawing.Rectangle>();
        private DateTime _shownAt;
        private DispatcherTimer _watch;
        private IntPtr _lastFront;
        private uint _lastInput;
        private Point _lastPointer;

        /// <summary>A key was pressed. The argument says how it was noticed.</summary>
        public event Action<string> WakeRequested;

        /// <summary>Something worth a line in the log, such as another program coming to the front.</summary>
        public event Action<string> Noted;

        public bool IsShown { get { return _windows.Count > 0; } }

        /// <summary>True when the black window got the keyboard when it was shown.</summary>
        public bool HasKeyboard { get { return _handles.Contains(GetForegroundWindow()); } }

        public int Screens { get { return _windows.Count; } }

        public void Show()
        {
            if (IsShown)
                return;
            _shownAt = DateTime.UtcNow;

            // The main screen first: its window is the one that takes the keyboard.
            var screens = new List<System.Windows.Forms.Screen>(System.Windows.Forms.Screen.AllScreens);
            screens.Sort((a, b) => b.Primary.CompareTo(a.Primary));
            foreach (System.Windows.Forms.Screen screen in screens)
            {
                bool first = _windows.Count == 0;
                var window = new Window
                {
                    Title = "Studio Display dark screen",
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    ShowInTaskbar = false,
                    Topmost = true,
                    ShowActivated = first,
                    Background = Brushes.Black,
                    Cursor = Cursors.None,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = 0,
                    Top = 0,
                    Width = 64,
                    Height = 64
                };
                if (first)
                    window.Content = Hint(window);
                window.PreviewKeyDown += OnKey;
                window.Show();

                IntPtr handle = new WindowInteropHelper(window).Handle;
                _windows.Add(window);
                _handles.Add(handle);
                _places.Add(screen.Bounds);
                Place(handle, screen.Bounds);
            }

            TakeKeyboard();
            // Stay awake, and keep Windows from switching the screen off by itself: on this laptop
            // that is where standby begins.
            SetThreadExecutionState(EsContinuous | EsSystemRequired | EsDisplayRequired);

            _lastFront = GetForegroundWindow();
            _lastInput = LastInputTime();
            _lastPointer = Pointer();
            _watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _watch.Tick += (s, e) => Watch();
            _watch.Start();
        }

        public void Close()
        {
            if (!IsShown)
                return;
            SetThreadExecutionState(EsContinuous);
            if (_watch != null)
            {
                _watch.Stop();
                _watch = null;
            }
            var windows = new List<Window>(_windows);
            _windows.Clear();
            _handles.Clear();
            _places.Clear();
            foreach (Window window in windows)
            {
                try { window.Close(); }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// Five times a second while dark: keeps the black windows where they belong, and notices
        /// a key when another program has the keyboard.
        /// </summary>
        private void Watch()
        {
            if (!IsShown)
                return;

            for (int i = 0; i < _handles.Count; i++)
            {
                Rect now;
                System.Drawing.Rectangle want = _places[i];
                if (GetWindowRect(_handles[i], out now)
                    && (now.Left != want.Left || now.Top != want.Top || now.Right != want.Right || now.Bottom != want.Bottom))
                    Place(_handles[i], want);
            }

            IntPtr front = GetForegroundWindow();
            bool ours = _handles.Contains(front);
            if (front != _lastFront)
            {
                _lastFront = front;
                Note(ours ? "the keyboard is ours again" : "the keyboard went to " + Describe(front) + "; the screen stays dark");
            }

            uint input = LastInputTime();
            Point pointer = Pointer();
            bool mouse = pointer != _lastPointer || MouseButtonDown();
            bool fresh = input != _lastInput;
            _lastInput = input;
            _lastPointer = pointer;
            if (ours)
                return;                 // our own window hears the keys

            // Ask for the front again, politely: Windows says yes or no, nobody waits.
            if (_handles.Count > 0)
                SetForegroundWindow(_handles[0]);
            if (fresh && !mouse && (DateTime.UtcNow - _shownAt).TotalMilliseconds > 800)
                RaiseWake("a key was pressed (while " + Describe(front) + " had the keyboard)");
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            // The key or the click that switched the screen off is still on its way up.
            if ((DateTime.UtcNow - _shownAt).TotalMilliseconds < 500)
                return;
            RaiseWake("a key was pressed");
        }

        private void RaiseWake(string reason)
        {
            Action<string> handler = WakeRequested;
            if (handler != null)
                handler(reason);
        }

        private void Note(string line)
        {
            Action<string> handler = Noted;
            if (handler != null)
                handler(line);
        }

        private void TakeKeyboard()
        {
            if (_windows.Count == 0)
                return;
            Window main = _windows[0];
            main.Activate();
            main.Focus();
            Keyboard.Focus(main);
            if (GetForegroundWindow() != _handles[0])
                SetForegroundWindow(_handles[0]);
        }

        /// <summary>The program a window belongs to, for the log: "chrome (Chrome_WidgetWin_1)".</summary>
        private static string Describe(IntPtr window)
        {
            if (window == IntPtr.Zero)
                return "nobody";
            string name = "a program";
            try
            {
                uint id;
                GetWindowThreadProcessId(window, out id);
                using (System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById((int)id))
                    name = process.ProcessName;
            }
            catch (Exception)
            {
            }
            var kind = new System.Text.StringBuilder(128);
            GetClassName(window, kind, kind.Capacity);
            return name + " (" + kind + ")";
        }

        private static uint LastInputTime()
        {
            var info = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            return GetLastInputInfo(ref info) ? info.Time : 0;
        }

        private static Point Pointer()
        {
            NativePoint point;
            return GetCursorPos(out point) ? new Point(point.X, point.Y) : new Point(-1, -1);
        }

        /// <summary>The mouse's own buttons only (left, right, middle, the two at the side): never the keyboard's keys.</summary>
        private static bool MouseButtonDown()
        {
            foreach (int button in new[] { 0x01, 0x02, 0x04, 0x05, 0x06 })
            {
                if ((GetAsyncKeyState(button) & 0x8000) != 0)
                    return true;
            }
            return false;
        }

        private static void Place(IntPtr handle, System.Drawing.Rectangle bounds)
        {
            SetWindowPos(handle, Topmost, bounds.Left, bounds.Top, bounds.Width, bounds.Height, SwpNoActivate);
        }

        /// <summary>Two seconds of quiet words on the main screen, then nothing but black.</summary>
        private static UIElement Hint(Window window)
        {
            var text = new TextBlock
            {
                Text = "Press any key to bring the screen back",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 18,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6A, 0x6A, 0x6A)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                text.Visibility = Visibility.Collapsed;
            };
            timer.Start();
            return text;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput
        {
            public uint Size;
            public uint Time;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X, Y;
        }

        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, System.Text.StringBuilder name, int capacity);
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
