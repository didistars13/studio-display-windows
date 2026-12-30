using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Gaffer.App
{
    /// <summary>
    /// System-wide hotkeys through a message-only window. RegisterHotKey needs no elevation, and a
    /// failed registration (another app already owns the combination) is reported rather than
    /// thrown so one taken shortcut cannot stop the app from starting.
    /// </summary>
    public sealed class GlobalHotkeys : IDisposable
    {
        private const int WmHotkey = 0x0312;

        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModShift = 0x0004;
        private const uint ModWin = 0x0008;
        private const uint ModNoRepeat = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        private readonly Dictionary<int, Action> _actions = new Dictionary<int, Action>();
        private readonly HwndSource _source;
        private int _nextId = 1;

        public GlobalHotkeys()
        {
            _source = new HwndSource(new HwndSourceParameters("GafferHotkeySink")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ExtendedWindowStyle = 0
            });
            _source.AddHook(OnMessage);
        }

        /// <summary>Registers a gesture such as "Ctrl+Alt+Up". Empty gestures are skipped.</summary>
        public bool TryRegister(string gesture, Action action)
        {
            uint modifiers, virtualKey;
            if (!TryParse(gesture, out modifiers, out virtualKey))
                return false;

            int id = _nextId++;
            if (!RegisterHotKey(_source.Handle, id, modifiers | ModNoRepeat, virtualKey))
                return false;

            _actions[id] = action;
            return true;
        }

        internal static bool TryParse(string gesture, out uint modifiers, out uint virtualKey)
        {
            modifiers = 0;
            virtualKey = 0;
            if (string.IsNullOrEmpty(gesture))
                return false;

            string[] parts = gesture.Split('+');
            string keyName = null;

            foreach (string raw in parts)
            {
                string part = raw.Trim();
                if (part.Length == 0)
                    continue;

                switch (part.ToLowerInvariant())
                {
                    case "ctrl":
                    case "control":
                        modifiers |= ModControl;
                        break;
                    case "alt":
                        modifiers |= ModAlt;
                        break;
                    case "shift":
                        modifiers |= ModShift;
                        break;
                    case "win":
                    case "windows":
                        modifiers |= ModWin;
                        break;
                    default:
                        keyName = part;
                        break;
                }
            }

            if (keyName == null)
                return false;

            Key key;
            if (!Enum.TryParse(keyName, true, out key) || key == Key.None)
                return false;

            virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
            return virtualKey != 0;
        }

        private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != WmHotkey)
                return IntPtr.Zero;

            Action action;
            if (_actions.TryGetValue(wParam.ToInt32(), out action))
            {
                handled = true;
                action();
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            foreach (int id in _actions.Keys)
                UnregisterHotKey(_source.Handle, id);
            _actions.Clear();
            _source.RemoveHook(OnMessage);
            _source.Dispose();
        }
    }
}
