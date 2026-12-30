using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Gaffer.App
{
    /// <summary>
    /// The app's side of the camera that follows.
    ///
    /// Three pieces work together, all our own:
    ///  - the camera door (StudioDisplay.Camera.dll): what call programs see in their list of
    ///    cameras as "Studio Display (follows you)". Windows loads it into the call program.
    ///  - the frame store: a piece of shared memory made here, into which finished pictures go
    ///    and out of which the door takes them.
    ///  - the camera part (camera\follow.py): reads the screen's real camera, finds the face,
    ///    cuts and zooms, and writes the pictures into the store.
    ///
    /// Nothing of the camera runs while no call program shows our camera. The door holds a small
    /// "watching" marker open for as long as it hands out pictures; this class counts who holds
    /// it, starts the camera part when somebody does and ends it when nobody does any more.
    /// </summary>
    public sealed class CameraFollowHost : IDisposable
    {
        public const string CameraName = "Studio Display (follows you)";
        /// <summary>The panel's slider: how far in the picture stays while it follows (its room to slide).</summary>
        public const double WidestFollowZoom = 1.0;
        public const double ClosestFollowZoom = 2.2;

        public const double WidestTightness = 0.14;
        public const double ClosestTightness = 0.70;

        public const int PictureWidth = 1280;
        public const int PictureHeight = 720;
        public const int PictureBytes = PictureWidth * PictureHeight * 3 / 2;
        private const string FramesName = "StudioDisplayCamera.Frames";
        private const string WatchName = "StudioDisplayCamera.Watch";
        private const string RunName = "StudioDisplayCamera.Run";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileMappingW(IntPtr file, IntPtr security, int protection, int sizeHigh, int sizeLow, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr mapping, int access, int offsetHigh, int offsetLow, IntPtr bytes);
        [DllImport("kernel32.dll")] private static extern bool UnmapViewOfFile(IntPtr view);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateEventW(IntPtr security, bool manualReset, bool initialState, string name);
        [DllImport("kernel32.dll")] private static extern bool SetEvent(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern bool ResetEvent(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("ntdll.dll")] private static extern int NtQueryObject(IntPtr handle, int infoClass, byte[] info, int length, IntPtr returned);

        private IntPtr _mapping, _view, _watch, _run;
        private readonly byte[] _objectInfo = new byte[64];

        private Process _process;
        private DateTime _startedAt = DateTime.MinValue;
        private DateTime _nextStart = DateTime.MinValue;
        private DateTime _goneSince = DateTime.MinValue;
        private int _seen;
        private int _quickDeaths;
        private string _lastControl;
        private bool _doorChecked;

        public CameraFollowHost()
        {
            Tightness = 0.32;
            FollowZoom = 1.5;
            MaxZoom = 4.0;
            BlurStrength = 0.55;
            Status = "Off";
            State = "off";
            BlurState = "off";
        }

        /// <summary>The switch.</summary>
        public bool Enabled { get; set; }

        /// <summary>How much of the picture's height the face should fill.</summary>
        public double Tightness { get; set; }

        /// <summary>How far in the picture stays while it follows somebody at the desk.</summary>
        public double FollowZoom { get; set; }

        /// <summary>Keep everybody in the picture rather than one person.</summary>
        public bool Everyone { get; set; }

        public double MaxZoom { get; set; }

        /// <summary>The room behind the person is blurred; the person stays sharp.</summary>
        public bool Blur { get; set; }

        /// <summary>0: only a little soft. 1: the room is shapes and light.</summary>
        public double BlurStrength { get; set; }

        /// <summary>What the camera part says of its blur: off, starting, on, unavailable.</summary>
        public string BlurState { get; private set; }

        /// <summary>One plain sentence about the blur, for the panel.</summary>
        public string BlurStatus
        {
            get
            {
                if (!Blur)
                    return "Off";
                if (State != "following" && State != "searching")
                    return "On for your calls";
                switch (BlurState)
                {
                    case "on": return "On: you stay sharp, the room is soft";
                    case "unavailable": return "Cannot find you: all of the picture stays soft";
                    default: return "Starting: all is soft for a moment";
                }
            }
        }

        /// <summary>One plain sentence for the panel.</summary>
        public string Status { get; private set; }

        /// <summary>off, waiting, starting, following, searching, error, missing.</summary>
        public string State { get; private set; }

        /// <summary>How many programs are showing our camera right now (the preview window counts as one).</summary>
        public int Watchers { get; private set; }

        /// <summary>The app's own preview window is open: it wants pictures like any call program.</summary>
        public bool PreviewOpen { get; set; }

        /// <summary>
        /// Copies the newest picture out of the frame store, for the preview window. False while
        /// the camera part is not sending. <paramref name="count"/> tells one picture from the next.
        /// </summary>
        public bool CopyLatestPicture(byte[] target, out int count)
        {
            count = 0;
            if (_view == IntPtr.Zero || target == null || target.Length < PictureBytes)
                return false;

            count = Marshal.ReadInt32(_view, 32);
            int slot = Marshal.ReadInt32(_view, 36);
            int beat = Marshal.ReadInt32(_view, 40);
            if (count == 0 || slot < 0 || slot > 2 || unchecked((uint)(Environment.TickCount - beat)) > 1500)
                return false;

            int slotSize = Marshal.ReadInt32(_view, 24);
            Marshal.Copy(IntPtr.Add(_view, 4096 + slot * slotSize), target, 0, PictureBytes);
            return true;
        }

        public bool IsInstalled
        {
            get { return File.Exists(ScriptPath) && File.Exists(CameraDoor.LibraryPath) && PythonPath != null; }
        }

        private static string ScriptPath { get { return Path.Combine(AppPaths.CameraDirectory, "follow.py"); } }
        private static string ControlPath { get { return Path.Combine(AppPaths.CameraDirectory, "control.json"); } }
        private static string StatusPath { get { return Path.Combine(AppPaths.CameraDirectory, "status.json"); } }
        private static string PackagesPath { get { return Path.Combine(AppPaths.CameraDirectory, @"venv\Lib\site-packages"); } }

        private static string _pythonPath;

        /// <summary>
        /// The Python that the camera part's own folder was set up from, started directly so that
        /// one program runs during a call, not a starter plus the program.
        /// </summary>
        private static string PythonPath
        {
            get
            {
                if (_pythonPath != null)
                    return _pythonPath.Length == 0 ? null : _pythonPath;

                _pythonPath = string.Empty;
                try
                {
                    string config = Path.Combine(AppPaths.CameraDirectory, @"venv\pyvenv.cfg");
                    foreach (string line in File.ReadAllLines(config))
                    {
                        string[] parts = line.Split(new[] { '=' }, 2);
                        if (parts.Length == 2 && parts[0].Trim() == "home")
                        {
                            string candidate = Path.Combine(parts[1].Trim(), "pythonw.exe");
                            if (File.Exists(candidate))
                                _pythonPath = candidate;
                        }
                    }
                }
                catch (Exception)
                {
                }
                return _pythonPath.Length == 0 ? null : _pythonPath;
            }
        }

        /// <summary>Call a few times a second: it is what notices a call starting and ending.</summary>
        public void Tick()
        {
            if (!Enabled)
            {
                Stop();
                if (_doorChecked)
                {
                    CameraDoor.Unregister();        // switched off: the camera leaves the lists
                    _doorChecked = false;
                }
                State = "off";
                Status = "Off";
                Watchers = 0;
                return;
            }

            if (!IsInstalled)
            {
                State = "missing";
                Status = "The camera part is not installed";
                return;
            }

            if (!_doorChecked)
            {
                CameraDoor.Register();
                _doorChecked = true;
            }

            if (!EnsureStore())
            {
                State = "error";
                Status = "Could not set up the camera's picture store";
                return;
            }

            WriteControl();

            DateTime now = DateTime.UtcNow;
            Watchers = CountWatchers() + (PreviewOpen ? 1 : 0);
            if (Watchers > 0)
            {
                _seen++;
                _goneSince = DateTime.MinValue;
            }
            else
            {
                _seen = 0;
                if (_goneSince == DateTime.MinValue)
                    _goneSince = now;
            }

            bool running = _process != null && !_process.HasExited;
            // Two looks in a row before starting: a program only reading the list of cameras is
            // not a call. And two seconds of grace before stopping, for a program that reconnects.
            bool wanted = Watchers > 0 ? _seen >= 2 : running && (now - _goneSince).TotalSeconds < 2.0;

            if (!wanted)
            {
                ResetEvent(_run);
                if (running && (now - _goneSince).TotalSeconds > 6.0)
                    Kill();                          // it should have ended by itself long ago
                else if (!running)
                    Forget();
                _quickDeaths = 0;
                State = "waiting";
                Status = "Ready: pick \"" + CameraName + "\"";
                return;
            }

            SetEvent(_run);
            if (!running)
            {
                if (_process != null)
                {
                    // It ended while pictures were wanted. Dying straight after the start, again
                    // and again, means something is really wrong: slow down rather than spin.
                    bool quick = (now - _startedAt).TotalSeconds < 6;
                    _quickDeaths = quick ? _quickDeaths + 1 : 0;
                    _nextStart = now.AddSeconds(Math.Min(30, 1 + 3 * _quickDeaths));
                    Forget();
                }

                if (now < _nextStart)
                {
                    State = "error";
                    Status = _quickDeaths > 1 ? "The camera part keeps stopping" : "Starting the camera again...";
                    return;
                }

                Start();
                State = "starting";
                Status = "Starting the camera...";
                return;
            }

            ReadStatus();
        }

        public void Stop()
        {
            if (_run != IntPtr.Zero)
                ResetEvent(_run);
            if (_process != null)
            {
                try
                {
                    if (!_process.HasExited && !_process.WaitForExit(1500))
                        _process.Kill();
                }
                catch (Exception)
                {
                }
                Forget();
            }
            _lastControl = null;
            try { File.Delete(ControlPath); }
            catch (Exception) { }
            CloseStore();
        }

        public void Dispose()
        {
            Stop();
        }

        // ---- the frame store ---------------------------------------------------------------------

        private bool EnsureStore()
        {
            if (_view != IntPtr.Zero)
                return true;

            int slot = (PictureWidth * PictureHeight * 3 / 2 + 4095) & ~4095;
            int size = 4096 + 3 * slot;
            _mapping = CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, 0x04, 0, size, FramesName);
            if (_mapping == IntPtr.Zero)
                return false;
            _view = MapViewOfFile(_mapping, 0xF001F, 0, 0, IntPtr.Zero);
            if (_view == IntPtr.Zero)
            {
                CloseStore();
                return false;
            }

            // "SDCF", version, width, height, frame time, slots, slot size, first slot, then
            // pictures written, newest slot and its time, which the camera part fills in.
            int[] header = { 0x46434453, 1, PictureWidth, PictureHeight, 333333, 3, slot, 4096, 0, 0, 0 };
            for (int i = 0; i < header.Length; i++)
                Marshal.WriteInt32(_view, i * 4, header[i]);

            _watch = CreateEventW(IntPtr.Zero, true, false, WatchName);
            _run = CreateEventW(IntPtr.Zero, true, false, RunName);
            return _watch != IntPtr.Zero && _run != IntPtr.Zero;
        }

        private void CloseStore()
        {
            if (_view != IntPtr.Zero) { UnmapViewOfFile(_view); _view = IntPtr.Zero; }
            if (_mapping != IntPtr.Zero) { CloseHandle(_mapping); _mapping = IntPtr.Zero; }
            if (_watch != IntPtr.Zero) { CloseHandle(_watch); _watch = IntPtr.Zero; }
            if (_run != IntPtr.Zero) { CloseHandle(_run); _run = IntPtr.Zero; }
        }

        /// <summary>Everybody holding the "watching" marker open, less ourselves.</summary>
        private int CountWatchers()
        {
            if (_watch == IntPtr.Zero || NtQueryObject(_watch, 0, _objectInfo, 56, IntPtr.Zero) != 0)
                return 0;
            return Math.Max(0, BitConverter.ToInt32(_objectInfo, 8) - 1);
        }

        // ---- the camera part ---------------------------------------------------------------------

        private void Start()
        {
            try
            {
                _lastControl = null;        // always written afresh for a new start
                WriteControl();
                var info = new ProcessStartInfo
                {
                    FileName = PythonPath,
                    Arguments = "\"" + ScriptPath + "\" --parent " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture),
                    WorkingDirectory = AppPaths.CameraDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                info.EnvironmentVariables["PYTHONPATH"] = PackagesPath;
                _process = Process.Start(info);
                _startedAt = DateTime.UtcNow;
            }
            catch (Exception)
            {
                _process = null;
                _nextStart = DateTime.UtcNow.AddSeconds(10);
            }
        }

        private void Kill()
        {
            try
            {
                if (_process != null && !_process.HasExited)
                    _process.Kill();
            }
            catch (Exception)
            {
            }
            Forget();
        }

        private void Forget()
        {
            if (_process == null)
                return;
            try { _process.Dispose(); }
            catch (Exception) { }
            _process = null;
        }

        private void WriteControl()
        {
            string text = string.Format(CultureInfo.InvariantCulture,
                "{{\"tightness\": {0:0.###}, \"max_zoom\": {1:0.##}, \"everyone\": {2}, \"follow_zoom\": {3:0.###}, "
                + "\"blur\": {4}, \"blur_strength\": {5:0.###}}}",
                Math.Max(WidestTightness, Math.Min(ClosestTightness, Tightness)),
                MaxZoom,
                Everyone ? "true" : "false",
                Math.Max(WidestFollowZoom, Math.Min(ClosestFollowZoom, FollowZoom)),
                Blur ? "true" : "false",
                Math.Max(0, Math.Min(1, BlurStrength)));
            if (text == _lastControl)
                return;
            try
            {
                File.WriteAllText(ControlPath, text);
                _lastControl = text;
            }
            catch (Exception)
            {
            }
        }

        private void ReadStatus()
        {
            string text;
            try { text = File.ReadAllText(StatusPath); }
            catch (Exception) { text = null; }

            string state = Field(text, "state");
            string detail = Field(text, "detail");
            double time;
            double.TryParse(Field(text, "time"), NumberStyles.Float, CultureInfo.InvariantCulture, out time);
            double age = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - time;

            if (state == null || state == "stopped" || age > 6 || age < -6)
            {
                bool young = (DateTime.UtcNow - _startedAt).TotalSeconds < 12;
                State = young ? "starting" : "error";
                Status = young ? "Starting the camera..." : "The camera part does not answer";
                return;
            }

            State = state;
            BlurState = Field(text, "blur") ?? "off";
            double zoom;
            double.TryParse(Field(text, "zoom"), NumberStyles.Float, CultureInfo.InvariantCulture, out zoom);
            switch (state)
            {
                case "following":
                    Status = string.Format(CultureInfo.CurrentCulture, "Following you, zoom {0:0.0}x", Math.Max(1, zoom));
                    break;
                case "searching":
                    Status = "Camera is on, looking for you";
                    break;
                case "error":
                    Status = string.IsNullOrEmpty(detail) ? "The camera part has a problem" : Capitalise(detail);
                    break;
                default:
                    Status = "Starting the camera...";
                    break;
            }
        }

        private static string Capitalise(string text)
        {
            return text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text.Substring(1);
        }

        /// <summary>Reads one value out of the camera part's small flat status text.</summary>
        private static string Field(string json, string name)
        {
            if (string.IsNullOrEmpty(json))
                return null;
            Match match = Regex.Match(json, "\"" + Regex.Escape(name) + "\"\\s*:\\s*(\"(?<s>[^\"]*)\"|(?<n>[-0-9.eE+]+))");
            if (!match.Success)
                return null;
            return match.Groups["s"].Success ? match.Groups["s"].Value : match.Groups["n"].Value;
        }
    }
}
