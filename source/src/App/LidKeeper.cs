using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Gaffer.App
{
    /// <summary>
    /// The lid part, taken over unchanged in behaviour from the small "Studio Lid" app.
    ///
    /// While one of the known screens is showing a picture, closing the laptop's lid does nothing
    /// (the laptop stays awake). With no such screen, or with the switch off, closing the lid sends
    /// the laptop to sleep as Windows normally does. On quitting, sleep is put back.
    /// </summary>
    public sealed class LidKeeper
    {
        [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] byte[] paths, ref uint modeCount, [Out] byte[] modes, IntPtr topology);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] request);

        private static Guid _buttons = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347");
        private static Guid _lidAction = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936");

        private const uint StayAwake = 0;
        private const uint Sleep = 1;

        /// <summary>A resolution change or the lid closing can make the screen vanish for a moment.</summary>
        private const long LostGraceMilliseconds = 2200;

        private readonly Stopwatch _uptime = Stopwatch.StartNew();
        private long _lostSince = -1;
        private bool _pending;
        private bool _busy;
        private string _lastState = string.Empty;

        public LidKeeper()
        {
            Automatic = true;
            Unknown = true;
            DisplayName = "Studio Display";
        }

        /// <summary>The switch: keep the laptop awake while a known screen is attached.</summary>
        public bool Automatic { get; set; }

        /// <summary>
        /// Screens besides Apple's own that count, as "ACR100D:Predator, DEL41A8:Dell": the
        /// seven-letter id Windows knows the screen by, and a name for the panel.
        /// </summary>
        public string AlsoWith { get; set; }

        /// <summary>The panel's line under the switch: "Stay awake with Predator or Studio".</summary>
        public string Hint
        {
            get
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var pair in Others())
                    names.Add(pair.Value);
                return names.Count == 0
                    ? "Stay awake with the Studio Display"
                    : "Stay awake with " + string.Join(", ", names) + " or Studio";
            }
        }

        private System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>> Others()
        {
            var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>();
            foreach (string part in (AlsoWith ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pair = part.Split(new[] { ':' }, 2);
                string id = pair[0].Trim();
                if (id.Length < 3)
                    continue;
                list.Add(new System.Collections.Generic.KeyValuePair<string, string>(id, pair.Length > 1 && pair[1].Trim().Length > 0 ? pair[1].Trim() : id));
            }
            return list;
        }

        public bool Connected { get; private set; }

        /// <summary>True until the screens could be asked for the first time, or while asking fails.</summary>
        public bool Unknown { get; private set; }

        public bool Error { get; private set; }

        public string DisplayName { get; private set; }

        public bool KeepsAwake
        {
            get { return Automatic && Connected && !Unknown; }
        }

        /// <summary>Studio Lid's three answers to "what happens when the lid closes".</summary>
        public string ShortStatus
        {
            get { return Error ? "Check power settings" : KeepsAwake ? "Stays awake" : "Goes to sleep"; }
        }

        /// <summary>The line under the app's name, as Studio Lid had it.</summary>
        public string Subtitle
        {
            get
            {
                return Unknown ? "Checking displays..." : Connected ? DisplayName + " connected" : "No supported display connected";
            }
        }

        public string Status
        {
            get
            {
                if (Error) return "Check Windows power settings";
                if (Unknown) return "Checking screens...";
                if (!Automatic) return "Off: laptop sleeps when the lid closes";
                return Connected
                    ? DisplayName + " connected: laptop stays awake"
                    : "No screen connected: laptop sleeps as usual";
            }
        }

        /// <summary>Looks for the screens and sets the lid's behaviour to match. Call about once a second.</summary>
        public void Poll()
        {
            if (_busy)
                return;
            _busy = true;
            try
            {
                bool seen = false, failed = false;
                try { seen = Detect(); }
                catch (Exception) { failed = true; }

                if (seen)
                {
                    Connected = true;
                    Unknown = false;
                    _lostSince = -1;
                }
                else
                {
                    if (_lostSince < 0)
                        _lostSince = _uptime.ElapsedMilliseconds;
                    if (!Connected || _uptime.ElapsedMilliseconds - _lostSince >= LostGraceMilliseconds)
                    {
                        Connected = false;
                        Unknown = failed;
                    }
                }
                Enforce();
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>Only looks: the name of the known screen that is showing a picture, or "none". Changes nothing.</summary>
        public string Probe()
        {
            try { return Detect() ? DisplayName : "none"; }
            catch (Exception error) { return "could not ask (" + error.Message + ")"; }
        }

        /// <summary>Puts "sleep when the lid closes" back. Returns false if Windows refused.</summary>
        public bool Restore()
        {
            try
            {
                Apply(Sleep);
                Note("quit: sleep on lid close is back");
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Enforce()
        {
            try
            {
                Apply(KeepsAwake ? StayAwake : Sleep);
                Error = false;
            }
            catch (Exception error)
            {
                Error = true;
                try { File.WriteAllText(AppPaths.LogPath("lid-error.txt"), error.ToString()); }
                catch (Exception) { }
            }

            string state = (Automatic ? "On" : "Off") + " | "
                + (Unknown ? "Display unknown" : Connected ? DisplayName : "Disconnected") + " | "
                + (Error ? "Check power settings" : KeepsAwake ? "Stays awake" : "Goes to sleep");
            if (state != _lastState)
            {
                _lastState = state;
                Note(state);
            }
        }

        private static void Note(string text)
        {
            try
            {
                string path = AppPaths.LogPath("lid.log");
                if (File.Exists(path) && new FileInfo(path).Length > 131072)
                    File.WriteAllText(path, string.Empty);
                File.AppendAllText(path, DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }

        // ---- Windows: the lid's action in the active power plan --------------------------------

        private static void Check(uint code)
        {
            if (code != 0)
                throw new System.ComponentModel.Win32Exception((int)code);
        }

        private static Guid ActivePlan()
        {
            IntPtr pointer;
            Check(PowerGetActiveScheme(IntPtr.Zero, out pointer));
            try { return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid)); }
            finally { LocalFree(pointer); }
        }

        private static bool Matches(Guid plan, uint value)
        {
            uint ac, dc;
            Check(PowerReadACValueIndex(IntPtr.Zero, ref plan, ref _buttons, ref _lidAction, out ac));
            Check(PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref _buttons, ref _lidAction, out dc));
            return ac == value && dc == value;
        }

        private void Apply(uint value)
        {
            Guid plan = ActivePlan();
            if (!_pending && Matches(plan, value))
                return;

            _pending = true;
            Check(PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref _buttons, ref _lidAction, value));
            Check(PowerWriteDCValueIndex(IntPtr.Zero, ref plan, ref _buttons, ref _lidAction, value));
            Check(PowerSetActiveScheme(IntPtr.Zero, ref plan));
            if (!Matches(plan, value))
                throw new InvalidOperationException("Lid policy verification failed");
            _pending = false;
        }

        // ---- Windows: which screens are showing a picture right now ----------------------------

        private string KnownDisplay(string devicePath)
        {
            // Every screen made by Apple says so in its id (APP...): the Studio Display of 2022, the
            // newer one (APPAE46), and whatever comes next.
            if (devicePath.IndexOf(@"DISPLAY#APP", StringComparison.OrdinalIgnoreCase) >= 0) return "Studio Display";
            foreach (var other in Others())
            {
                if (devicePath.IndexOf(@"DISPLAY#" + other.Key + "#", StringComparison.OrdinalIgnoreCase) >= 0)
                    return other.Value;
            }
            return null;
        }

        private bool Detect()
        {
            uint pathCount = 32, modeCount = 96;
            var paths = new byte[pathCount * 72];
            var modes = new byte[modeCount * 64];
            Check((uint)QueryDisplayConfig(2, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero));

            bool failed = false;
            for (int i = 0; i < pathCount; i++)
            {
                var request = new byte[420];
                request[0] = 2;                                                     // "tell me the target's name"
                Buffer.BlockCopy(BitConverter.GetBytes(request.Length), 0, request, 4, 4);
                Buffer.BlockCopy(paths, i * 72 + 20, request, 8, 12);               // adapter and target id
                if (DisplayConfigGetDeviceInfo(request) != 0)
                {
                    failed = true;
                    continue;
                }

                string label = KnownDisplay(Encoding.Unicode.GetString(request, 164, 256));
                if (label != null)
                {
                    DisplayName = label;
                    return true;
                }
            }

            if (failed)
                throw new InvalidOperationException("Transient display query failure");
            return false;
        }
    }
}
