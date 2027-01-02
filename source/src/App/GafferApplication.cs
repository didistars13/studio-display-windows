using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Gaffer.Ambient;
using Gaffer.Brightness;
using Gaffer.Settings;

namespace Gaffer.App
{
    /// <summary>
    /// Composition root of Studio Display. Everything is constructed here and handed its
    /// collaborators, which is why none of the pieces below need to know how the others are built
    /// or found.
    ///
    /// Four jobs under one tray icon: the screen's brightness (by hand, by the clock, or by its
    /// light sensor), the laptop's lid, the camera that follows, and the microphone.
    /// (The class keeps Gaffer's name: the brightness half is Gaffer's work.)
    /// </summary>
    public sealed class GafferApplication
    {
        private const string InstanceMutexName = @"Local\StudioDisplay.SingleInstance";
        private const string ShowPanelEventName = @"Local\StudioDisplay.ShowPanel";
        private const string QuitEventName = @"Local\StudioDisplay.Quit";
        private const string PreviewEventName = @"Local\StudioDisplay.Preview";
        private const string DarkEventName = @"Local\StudioDisplay.Dark";
        private const string WakeEventName = @"Local\StudioDisplay.Wake";
        private const string KeepDarkEventName = @"Local\StudioDisplay.KeepDark";

        /// <summary>The lid is looked at this often, as the old Studio Lid app did.</summary>
        private const int HousekeepingIntervalMs = 850;

        private readonly AppSettings _settings;
        private readonly VesaHidBrightnessController _controller;
        private readonly BrightnessService _brightness;
        private readonly IAmbientLightSensor _sensor;
        private readonly AdaptiveBrightnessEngine _engine;
        private readonly LidKeeper _lid;
        private readonly MicrophoneKeeper _microphone;
        private readonly CameraFollowHost _camera;
        private readonly DarkScreen _dark = new DarkScreen();
        private readonly StreamDeckLight _deck = new StreamDeckLight();
        private DispatcherTimer _deckSoon;
        private double _darkSavedLevel = -1;
        private DateTime _darkSince;
        private bool _keepDarkOnQuit;
        private ButtonLink _buttons;
        private DispatcherTimer _buttonTimer;
        private DispatcherTimer _persistSoon;

        private BrightnessSchedule _schedule;
        private DateTime _scheduleHeldUntil = DateTime.MinValue;
        private double _scheduleApplied = double.NaN;

        private Application _application;
        private BrightnessFlyout _flyout;
        private TrayPresence _tray;
        private GlobalHotkeys _hotkeys;
        private SettingsWindow _settingsWindow;
        private CameraPreviewWindow _previewWindow;
        private DispatcherTimer _timer;
        private DispatcherTimer _housekeeping;
        private DispatcherTimer _cameraTimer;
        private int _housekeepingCount;
        private Theme _theme;
        private DateTime _lastTick;
        private int _timerInterval;

        private GafferApplication()
        {
            _settings = AppSettings.Load();
            _controller = new VesaHidBrightnessController();
            _brightness = new BrightnessService(_controller)
            {
                Curve = _settings.Curve,
                Gamma = _settings.Gamma
            };
            _sensor = new WinRtAmbientLightSensor();
            _engine = new AdaptiveBrightnessEngine(
                _brightness,
                _sensor,
                AdaptiveCurve.Parse(_settings.AdaptiveCurveSpec),
                _settings.ToAdaptiveOptions())
            {
                OffsetEv = _settings.OffsetEv
            };

            _schedule = _settings.ToSchedule();
            _lid = new LidKeeper { Automatic = _settings.LidKeepAwake, AlsoWith = _settings.LidAlsoWith };
            _microphone = new MicrophoneKeeper { Enabled = _settings.UseScreenMicrophone };
            _camera = new CameraFollowHost();
            ApplyCameraSettings();
        }

        /// <summary>Entry point used by StudioDisplay.ps1.</summary>
        public static int Run(string[] args)
        {
            int exitCode;
            if (CommandLine.TryExecute(args ?? new string[0], out exitCode))
                return exitCode;

            WindowEffects.TryUsePerMonitorDpi();
            AppIconSource.ClaimTaskbarIdentity();

            bool isFirstInstance;
            using (var instanceLock = new Mutex(true, InstanceMutexName, out isFirstInstance))
            {
                if (!isFirstInstance)
                {
                    SignalRunningInstance();
                    return 0;
                }

                try
                {
                    return new GafferApplication().Start();
                }
                finally
                {
                    instanceLock.ReleaseMutex();
                }
            }
        }

        private int Start()
        {
            _theme = Theme.Current(_settings.Accent);

            _application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            _flyout = new BrightnessFlyout(_theme, _settings.StepPercent);
            _flyout.LevelChanged += OnFlyoutLevelChanged;
            _flyout.ModeChanged += (s, e) => SetMode(e.Mode);
            _flyout.ScheduleChanged += OnScheduleEdited;
            _flyout.LidToggled += OnLidToggled;
            _flyout.CameraToggled += OnCameraToggled;
            _flyout.MicrophoneToggled += OnMicrophoneToggled;
            _flyout.TightnessChanged += OnTightnessChanged;
            _flyout.BlurToggled += OnBlurToggled;
            _flyout.BlurStrengthChanged += OnBlurStrengthChanged;
            _flyout.DarkRequested += (s, e) => GoDark("the panel's button");
            _dark.WakeRequested += WakeScreen;
            _dark.Noted += NoteDark;
            _flyout.SettingsRequested += (s, e) => { _flyout.Hide(); ShowSettingsWindow(); };
            _flyout.QuitRequested += (s, e) => Quit();
            _flyout.PreviewRequested += (s, e) => { _flyout.Hide(); ShowCameraPreview(); };

            _tray = new TrayPresence(_theme);
            _tray.PanelRequested += (s, e) => TogglePanel();
            _tray.AdaptiveToggleRequested += (s, e) => ToggleAuto();
            _tray.ResetOffsetRequested += (s, e) => { _engine.ResetOffset(); Persist(); RefreshUi(true); };
            _tray.StartupToggleRequested += (s, e) => ToggleStartWithWindows();
            _tray.SettingsRequested += (s, e) => ShowSettingsWindow();
            _tray.ExitRequested += (s, e) => Quit();

            RegisterHotkeys();
            ListenForShowRequests();
            ListenForQuitRequests();
            ListenForPreviewRequests();
            ListenFor(DarkEventName, () => GoDark("asked from outside"));
            ListenFor(KeepDarkEventName, () => _keepDarkOnQuit = true);
            ListenFor(WakeEventName, () =>
            {
                // Noted when the wish arrives and when it is done: the two must not lie seconds apart.
                DateTime asked = DateTime.Now;
                _application.Dispatcher.BeginInvoke(new Action(() => WakeScreen(
                    "asked from outside " + (DateTime.Now - asked).TotalMilliseconds.ToString("0") + " ms before")));
            }, onListenerThread: true);

            _engine.Updated += (s, e) => RefreshUi(true);
            _brightness.Changed += OnBrightnessChanged;

            _brightness.Refresh();
            // The app stopped while the screen was dark. Minutes ago (it was restarted for a new
            // version, or Windows restarted at night): he is asleep, so it goes dark again at once.
            // Longer ago: a screen left at its dimmest is hard to read by day, so the brightness
            // goes back where it was.
            // (Whether it was dark is told by the time written down, not by the brightness: with
            // the Apple screen away there is no brightness to remember, and dark is dark all the same.)
            if (_settings.DarkSavedLevel >= 0 || !string.IsNullOrEmpty(_settings.DarkSeenAt))
            {
                double level = _settings.DarkSavedLevel;
                DateTime seen;
                bool lately = DateTime.TryParse(_settings.DarkSeenAt, CultureInfo.InvariantCulture,
                                  DateTimeStyles.RoundtripKind, out seen)
                              && Math.Abs((DateTime.Now - seen).TotalMinutes) < 5;
                if (lately)
                {
                    _application.Dispatcher.BeginInvoke(new Action(() => GoDark("the app starts again", level)));
                }
                else
                {
                    if (level >= 0)
                        _brightness.SetLevel(level, 0, BrightnessOrigin.Adaptive);
                    NoteDark("the app starts and finds the screen left dark long ago: brightness put back");
                    _settings.DarkSavedLevel = -1;
                    _settings.DarkSeenAt = string.Empty;
                    Persist();
                }
            }
            if (_settings.Mode == BrightnessMode.Auto && _sensor.IsAvailable)
                _engine.Enable();

            // First of all the lid: it is the part that must never be late.
            _lid.Poll();
            _housekeeping = new DispatcherTimer(DispatcherPriority.Background);
            _housekeeping.Interval = TimeSpan.FromMilliseconds(HousekeepingIntervalMs);
            _housekeeping.Tick += OnHousekeepingTick;
            _housekeeping.Start();

            // The camera is looked at four times a second: that is what notices a call starting,
            // and a call should not wait for its picture.
            _cameraTimer = new DispatcherTimer(DispatcherPriority.Background);
            _cameraTimer.Interval = TimeSpan.FromMilliseconds(250);
            _cameraTimer.Tick += (s, e) => _camera.Tick();
            _cameraTimer.Start();

            _lastTick = DateTime.UtcNow;
            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Tick += OnTimerTick;
            ApplyTimerInterval();
            _timer.Start();

            // The door for buttons (a Stream Deck): what the app is doing, five times a second
            // at most and only when something changed, and what a button wishes.
            _buttons = new ButtonLink(_application.Dispatcher, ButtonState, OnButtonWish);
            _buttons.Noted += line => NoteTo("buttons.log", line);
            // The Stream Deck program sets its own light when it starts, and our part of it comes
            // to the door right after: the moment to say our level again.
            _buttons.Came += () => DeckLightSoon(1500);
            _buttons.Start();
            _buttonTimer = new DispatcherTimer(DispatcherPriority.Background);
            _buttonTimer.Interval = TimeSpan.FromMilliseconds(200);
            _buttonTimer.Tick += (s, e) => _buttons.Publish();
            _buttonTimer.Start();

            // Housekeeping that asks Windows things goes on its own thread: the icon and the panel
            // must never wait for it.
            bool wantsAutoStart = _settings.StartWithWindows;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    StartMenu.Ensure();
                    if (wantsAutoStart && !AutoStart.IsEnabled)
                        AutoStart.Set(true);
                }
                catch (Exception)
                {
                }
            });

            // Lay the panel out once now, unseen, so the first click finds it ready.
            PushState(false);
            _flyout.MeasureDesiredSize();
            _flyout.Prewarm();

            RefreshUi(false);

            int exitCode = _application.Run();

            Persist();
            Cleanup();
            return exitCode;
        }

        // ---- brightness: input ---------------------------------------------------------------

        /// <summary>
        /// Brightness is set by hand in Manual only. In Auto the sensor decides and in Schedule the
        /// clock does; there the slider is greyed out and the brighter/dimmer keys do nothing.
        /// </summary>
        private bool ByHand
        {
            get { return _settings.Mode == BrightnessMode.Manual; }
        }

        private void OnFlyoutLevelChanged(object sender, SliderValueEventArgs e)
        {
            if (!ByHand)
                return;
            _brightness.SetLevel(e.Value, _settings.ManualFadeMilliseconds, BrightnessOrigin.User);
            if (!e.IsDragging)
                Persist();
        }

        private void StepBrightness(double delta)
        {
            if (_dark.IsShown)
            {
                WakeScreen("a brightness key was pressed");
                return;
            }
            if (!ByHand)
                return;
            if (!_brightness.Step(delta, _settings.HotkeyFadeMilliseconds))
                return;
            Persist();
            RefreshUi(false);
        }

        /// <summary>
        /// The user set a level by hand. In Auto that teaches the sensor curve; by the clock it
        /// holds until the clock's next change, so the schedule does not fight the hand.
        /// </summary>
        private void NoteUserBrightness()
        {
            if (_settings.Mode == BrightnessMode.Auto)
                _engine.NoteUserPreference(_brightness.Nits);
            HoldSchedule();
            Persist();
        }

        private void HoldSchedule()
        {
            if (_settings.Mode == BrightnessMode.Schedule)
                _scheduleHeldUntil = _schedule.NextSwitch(DateTime.Now);
        }

        // ---- brightness: the three ways ------------------------------------------------------

        private void SetMode(BrightnessMode mode)
        {
            if (mode == BrightnessMode.Auto && !_sensor.IsAvailable)
                mode = BrightnessMode.Manual;

            _settings.Mode = mode;
            if (mode == BrightnessMode.Auto) _engine.Enable();
            else _engine.Disable();

            _scheduleHeldUntil = DateTime.MinValue;
            _scheduleApplied = double.NaN;
            if (mode == BrightnessMode.Schedule)
                TickSchedule();

            Persist();
            ApplyTimerInterval();
            RefreshUi(true);
        }

        /// <summary>The hotkey and the middle click: Auto on, or back to by hand.</summary>
        private void ToggleAuto()
        {
            if (_dark.IsShown)
                WakeScreen("the Auto key was pressed");
            SetMode(_settings.Mode == BrightnessMode.Auto ? BrightnessMode.Manual : BrightnessMode.Auto);
        }

        /// <summary>
        /// The clock's times or levels were changed in the panel. While a level slider is being
        /// dragged the screen shows that level, so it can be judged; a moment after it is let go
        /// the clock's own level for this time of day comes back.
        /// </summary>
        private void OnScheduleEdited(object sender, ScheduleEditEventArgs e)
        {
            _settings.ScheduleDayStart = BrightnessSchedule.FormatTime(e.DayStart);
            _settings.ScheduleNightStart = BrightnessSchedule.FormatTime(e.NightStart);
            _settings.ScheduleDayPercent = Math.Round(e.DayLevel * 100);
            _settings.ScheduleNightPercent = Math.Round(e.NightLevel * 100);
            _schedule = _settings.ToSchedule();
            _scheduleApplied = double.NaN;

            if (e.PreviewLevel.HasValue && _settings.Mode == BrightnessMode.Schedule)
            {
                _scheduleHeldUntil = DateTime.Now.AddSeconds(e.IsDragging ? 3 : 1.2);
                _brightness.SetLevel(e.PreviewLevel.Value, 0, BrightnessOrigin.User);
            }
            if (!e.IsDragging)
                Persist();
            RefreshUi(false);
        }

        private bool ScheduleIsHeld
        {
            get { return DateTime.Now < _scheduleHeldUntil; }
        }

        private void TickSchedule()
        {
            if (_settings.Mode != BrightnessMode.Schedule || !_brightness.IsConnected || ScheduleIsHeld || _dark.IsShown)
                return;

            double wanted = _schedule.LevelAt(DateTime.Now);
            bool newTarget = double.IsNaN(_scheduleApplied) || Math.Abs(wanted - _scheduleApplied) >= 0.004;
            bool drifted = Math.Abs(_brightness.Level - wanted) >= 0.012;
            if (!newTarget && !drifted)
                return;

            // The first step after a switch-on may be large, so it gets the panel's own slow ramp;
            // the steps of a glide are tiny and follow each other closely.
            int fade = Math.Abs(_brightness.Level - wanted) > 0.05 ? 2500 : 900;
            if (_brightness.SetLevel(wanted, fade, BrightnessOrigin.Adaptive))
                _scheduleApplied = wanted;
        }

        // ---- the dark screen -----------------------------------------------------------------

        /// <summary>
        /// "Screen off": black on every screen and the backlight at its lowest, while the laptop
        /// goes on working. See <see cref="DarkScreen"/> for why it is done this way.
        /// </summary>
        /// <param name="backTo">The brightness to return to, when it is known from before (the app
        /// starting again while dark); otherwise what the screen shows now.</param>
        private void GoDark(string asker, double backTo = -1)
        {
            if (_dark.IsShown)
                return;
            _flyout.Hide();

            _brightness.Refresh();
            _darkSavedLevel = backTo >= 0 ? backTo : (_brightness.IsConnected ? _brightness.Level : -1);
            _settings.DarkSavedLevel = _darkSavedLevel;
            _settings.DarkSeenAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            Persist();

            // Neither the light sensor nor the clock may raise the brightness meanwhile.
            if (_engine.IsEnabled)
                _engine.Disable();
            if (_darkSavedLevel >= 0)
                _brightness.SetLevel(0, 600, BrightnessOrigin.Adaptive);
            _brightness.Held = true;

            _dark.Show();
            _darkSince = DateTime.Now;
            // The Stream Deck glows into a dark room as well: it goes dark with the screen.
            if (_settings.DeckDarkWithScreen && _settings.DeckLight >= 0)
                _deck.Again(0);
            NoteDark(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "dark ({0}): {1} screen(s), keyboard {2}, brightness was {3:0}%",
                asker, _dark.Screens, _dark.HasKeyboard ? "taken" : "NOT taken", Math.Max(0, _darkSavedLevel) * 100));
        }

        private void WakeScreen(string reason)
        {
            if (!_dark.IsShown)
                return;
            _dark.Close();

            _brightness.Held = false;
            if (_settings.DeckLight >= 0)
                _deck.Again(_settings.DeckLight);
            if (_darkSavedLevel >= 0)
                _brightness.SetLevel(_darkSavedLevel, 300, BrightnessOrigin.Adaptive);
            _darkSavedLevel = -1;
            _settings.DarkSavedLevel = -1;
            _settings.DarkSeenAt = string.Empty;
            if (_settings.Mode == BrightnessMode.Auto && _sensor.IsAvailable)
                _engine.Enable();
            _scheduleApplied = double.NaN;
            Persist();
            RefreshUi(false);
            NoteDark(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "light again after {0:0} s: {1}", (DateTime.Now - _darkSince).TotalSeconds, reason));
        }

        /// <summary>dark.log answers "why did the screen come on at night?".</summary>
        private static void NoteDark(string line)
        {
            NoteTo("dark.log", line);
        }

        private static void NoteTo(string log, string line)
        {
            try
            {
                string path = AppPaths.LogPath(log);
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 65536)
                    System.IO.File.WriteAllText(path, string.Empty);
                System.IO.File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + " " + line + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }

        // ---- buttons (Stream Deck) -----------------------------------------------------------

        /// <summary>Everything a button may want to show, as one line. See <see cref="ButtonLink"/>.</summary>
        private string ButtonState()
        {
            return new ButtonLink.Line()
                .Add("connected", _brightness.IsConnected)
                .Add("level", _dark.IsShown && _darkSavedLevel >= 0 ? _darkSavedLevel : _brightness.Level)
                .Add("nits", _brightness.Nits)
                .Add("mode", _settings.Mode == BrightnessMode.Auto ? "auto"
                    : _settings.Mode == BrightnessMode.Schedule ? "schedule" : "manual")
                .Add("dark", _dark.IsShown)
                .Add("lux", _engine.IsEnabled ? _engine.Lux : -1)
                .Add("lid", _lid.Automatic)
                .Add("awake", _lid.KeepsAwake)
                .Add("follow", _camera.Enabled)
                .Add("zoom", _settings.CameraFollowZoom)
                .Add("zoomMin", CameraFollowHost.WidestFollowZoom)
                .Add("zoomMax", CameraFollowHost.ClosestFollowZoom)
                .Add("blur", _settings.CameraBlur)
                .Add("blurStrength", _settings.CameraBlurStrength)
                .Add("camera", _camera.State)
                .Add("cameraOpen", _previewWindow != null)
                .Add("mic", _microphone.Enabled)
                .Add("isDay", _schedule.IsDay(DateTime.Now))
                .Add("dayLevel", _schedule.DayLevel)
                .Add("nightLevel", _schedule.NightLevel)
                .Add("deck", _settings.DeckLight)
                .Add("deckFound", _deck.Found)
                .ToString();
        }

        private void OnButtonWish(string what, string to, string by)
        {
            double amount, target;
            bool hasBy = double.TryParse(by, NumberStyles.Float, CultureInfo.InvariantCulture, out amount);
            bool hasTo = double.TryParse(to, NumberStyles.Float, CultureInfo.InvariantCulture, out target);

            if (what == "dark")
            {
                if (_dark.IsShown) WakeScreen("a button");
                else GoDark("a button");
                _buttons.Publish();
                return;
            }
            // Any other button means somebody is at the desk: light first.
            if (_dark.IsShown)
                WakeScreen("a button");

            switch (what)
            {
                case "mode":
                    SetMode(to == "auto" ? BrightnessMode.Auto
                        : to == "schedule" ? BrightnessMode.Schedule : BrightnessMode.Manual);
                    break;

                case "level":
                    if (!ByHand)
                        SetMode(BrightnessMode.Manual);          // a turned knob is a hand
                    if (hasTo)
                        _brightness.SetLevel(target, _settings.ManualFadeMilliseconds, BrightnessOrigin.User);
                    else if (hasBy)
                        _brightness.Step(amount, _settings.HotkeyFadeMilliseconds);
                    PersistSoon();
                    break;

                case "clock":
                    if (hasBy)
                    {
                        if (_schedule.IsDay(DateTime.Now))
                            _settings.ScheduleDayPercent = Math.Max(0, Math.Min(100, _settings.ScheduleDayPercent + amount * 100));
                        else
                            _settings.ScheduleNightPercent = Math.Max(0, Math.Min(100, _settings.ScheduleNightPercent + amount * 100));
                        _schedule = _settings.ToSchedule();
                        _scheduleApplied = double.NaN;
                        _scheduleHeldUntil = DateTime.MinValue;
                        TickSchedule();
                        PersistSoon();
                    }
                    break;

                case "deckLight":
                    if (hasBy || hasTo)
                    {
                        // Never set here yet: start from the middle rather than from nothing.
                        double from = _settings.DeckLight >= 0 ? _settings.DeckLight : 0.5;
                        _settings.DeckLight = Math.Max(0.02, Math.Min(1, hasTo ? target : from + amount));
                        _deck.Set(_settings.DeckLight);
                        PersistSoon();
                    }
                    break;

                case "follow":
                    _settings.CameraFollow = !_settings.CameraFollow;
                    ApplyCameraSettings();
                    _camera.Tick();
                    Persist();
                    break;

                case "zoom":
                    if (hasBy || hasTo)
                    {
                        _settings.CameraFollowZoom = Math.Max(CameraFollowHost.WidestFollowZoom, Math.Min(CameraFollowHost.ClosestFollowZoom,
                            hasTo ? target : _settings.CameraFollowZoom + amount));
                        ApplyCameraSettings();
                        _camera.Tick();
                        PersistSoon();
                    }
                    break;

                case "blur":
                    _settings.CameraBlur = !_settings.CameraBlur;
                    ApplyCameraSettings();
                    _camera.Tick();
                    Persist();
                    break;

                case "blurStrength":
                    if (hasBy || hasTo)
                    {
                        _settings.CameraBlurStrength = Math.Max(0, Math.Min(1, hasTo ? target : _settings.CameraBlurStrength + amount));
                        ApplyCameraSettings();
                        _camera.Tick();
                        PersistSoon();
                    }
                    break;

                case "camera":
                    if (_previewWindow != null) _previewWindow.Close();
                    else ShowCameraPreview();
                    break;

                case "lid":
                    _settings.LidKeepAwake = !_settings.LidKeepAwake;
                    _lid.Automatic = _settings.LidKeepAwake;
                    _lid.Poll();
                    Persist();
                    break;

                case "mic":
                    _settings.UseScreenMicrophone = !_settings.UseScreenMicrophone;
                    _microphone.Enabled = _settings.UseScreenMicrophone;
                    _microphone.Tick();
                    Persist();
                    break;
            }

            RefreshUi(false);
            RefreshExtras();
            _buttons.Publish();
        }

        /// <summary>
        /// Puts the Stream Deck's light where the app's settings have it (or dark, while the screen
        /// is dark), a moment from now. Nothing happens while no level was ever set here.
        /// </summary>
        private void DeckLightSoon(int milliseconds)
        {
            if (_deckSoon == null)
            {
                _deckSoon = new DispatcherTimer();
                _deckSoon.Tick += (s, e) =>
                {
                    _deckSoon.Stop();
                    if (_settings.DeckLight < 0)
                        return;
                    _deck.Again(_dark.IsShown && _settings.DeckDarkWithScreen ? 0 : _settings.DeckLight);
                };
            }
            _deckSoon.Stop();
            _deckSoon.Interval = TimeSpan.FromMilliseconds(Math.Max(1, milliseconds));
            _deckSoon.Start();
        }

        /// <summary>A knob sends many small steps: the settings file is written once it rests.</summary>
        private void PersistSoon()
        {
            if (_persistSoon == null)
            {
                _persistSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                _persistSoon.Tick += (s, e) =>
                {
                    _persistSoon.Stop();
                    Persist();
                };
            }
            _persistSoon.Stop();
            _persistSoon.Start();
        }

        // ---- lid, camera, microphone ---------------------------------------------------------

        private void OnLidToggled(object sender, AdaptiveToggleEventArgs e)
        {
            _settings.LidKeepAwake = e.Enabled;
            _lid.Automatic = e.Enabled;
            _lid.Poll();
            Persist();
            RefreshExtras();
        }

        private void OnCameraToggled(object sender, AdaptiveToggleEventArgs e)
        {
            _settings.CameraFollow = e.Enabled;
            ApplyCameraSettings();
            _camera.Tick();
            Persist();
            RefreshExtras();
        }

        private void OnTightnessChanged(object sender, TightnessChangedEventArgs e)
        {
            _settings.CameraFollowZoom = e.TargetFaceHeight;      // the slider now sets how far in the picture stays
            ApplyCameraSettings();
            _camera.Tick();

            // Only write the file when the drag finishes, not on every pixel of movement.
            if (!e.IsDragging)
                Persist();
        }

        private void OnBlurToggled(object sender, AdaptiveToggleEventArgs e)
        {
            _settings.CameraBlur = e.Enabled;
            ApplyCameraSettings();
            _camera.Tick();
            Persist();
            RefreshExtras();
        }

        private void OnBlurStrengthChanged(object sender, SliderValueEventArgs e)
        {
            _settings.CameraBlurStrength = e.Value;
            ApplyCameraSettings();
            _camera.Tick();
            if (!e.IsDragging)
                Persist();
        }

        private void OnMicrophoneToggled(object sender, AdaptiveToggleEventArgs e)
        {
            _settings.UseScreenMicrophone = e.Enabled;
            _microphone.Enabled = e.Enabled;
            _microphone.Tick();
            Persist();
            RefreshExtras();
        }

        /// <summary>Opens the window that shows what the camera gives, or brings it to the front.</summary>
        private void ShowCameraPreview()
        {
            if (_previewWindow == null)
            {
                _previewWindow = new CameraPreviewWindow(_camera, _theme);
                _previewWindow.Closed += (s, e) => _previewWindow = null;
                _previewWindow.Show();
            }
            _previewWindow.Activate();
        }

        private void ApplyCameraSettings()
        {
            _camera.Enabled = _settings.CameraFollow;
            _camera.Tightness = _settings.CameraTightness;
            _camera.FollowZoom = _settings.CameraFollowZoom;
            _camera.Everyone = _settings.CameraEveryone;
            _camera.MaxZoom = _settings.CameraMaxZoom;
            _camera.Blur = _settings.CameraBlur;
            _camera.BlurStrength = _settings.CameraBlurStrength;
        }

        private void OnHousekeepingTick(object sender, EventArgs e)
        {
            _lid.Poll();

            _housekeepingCount++;
            if (_housekeepingCount % 4 == 1)
                _microphone.Tick();
            TickSchedule();
            // While dark, a note once a minute: should the app stop, the next start knows how long ago.
            if (_dark.IsShown && _housekeepingCount % 70 == 0)
            {
                _settings.DarkSeenAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                Persist();
            }

            RefreshUi(false);       // the tray's sign shows the lid's state, so it follows the lid at once
            RefreshExtras();
        }

        private void RefreshExtras()
        {
            if (_flyout == null || !_flyout.IsVisible)
                return;
            _flyout.SetLid(_lid.Automatic, _lid.Subtitle, _lid.ShortStatus, _lid.KeepsAwake, _lid.Error || _lid.Unknown, _lid.Hint);
            _flyout.SetCamera(_camera.Enabled, _camera.IsInstalled, _camera.Status, _settings.CameraFollowZoom);
            _flyout.SetBlur(_camera.Enabled && _camera.IsInstalled, _settings.CameraBlur, _camera.BlurStatus, _settings.CameraBlurStrength);
            _flyout.SetMicrophone(_microphone.Enabled, _microphone.Present, _microphone.Status);
        }

        // ---- settings ------------------------------------------------------------------------

        /// <summary>
        /// Opens the settings window, building it the first time it is asked for. It is kept rather
        /// than recreated so it reopens on the page it was left on.
        /// </summary>
        private void ShowSettingsWindow()
        {
            if (_settingsWindow == null)
            {
                _settingsWindow = new SettingsWindow(_theme, SettingsCatalogue.Build(_settings, BuildCommands()));
                _settingsWindow.Changed += (s, e) => OnSettingsChanged();
            }

            _settingsWindow.ApplyTheme(Theme.Current(_settings.Accent));
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        private SettingsCommands BuildCommands()
        {
            return new SettingsCommands
            {
                OpenSettingsFile = OpenSettingsFile,
                ForgetLearnedPreference = () => { _engine.ResetOffset(); RefreshUi(true); },
                ForgetCameraCalibration = () => { },
                RestoreDefaults = RestoreDefaultSettings
            };
        }

        /// <summary>
        /// Re-applies everything a setting could have affected. Blunt, because the alternative
        /// is a map from each setting to the subsystems it touches, which is far more to get wrong
        /// than a handful of idempotent calls costs to make.
        /// </summary>
        private void OnSettingsChanged()
        {
            _brightness.Curve = _settings.Curve;
            _brightness.Gamma = _settings.Gamma;

            _engine.ApplyOptions(_settings.ToAdaptiveOptions());
            _engine.Curve = AdaptiveCurve.Parse(_settings.AdaptiveCurveSpec);

            _schedule = _settings.ToSchedule();
            _lid.Automatic = _settings.LidKeepAwake;
            _lid.AlsoWith = _settings.LidAlsoWith;
            _microphone.Enabled = _settings.UseScreenMicrophone;
            ApplyCameraSettings();
            SetMode(_settings.Mode);
            DeckLightSoon(1);

            ReregisterHotkeys();

            _theme = Theme.Current(_settings.Accent);
            _flyout.ApplyTheme(_theme);
            if (_settingsWindow != null)
                _settingsWindow.ApplyTheme(_theme);

            Persist();
            ApplyTimerInterval();
            RefreshUi(false);
        }

        private void RestoreDefaultSettings()
        {
            _settings.CopyFrom(new AppSettings());
            OnSettingsChanged();
            if (_settingsWindow != null)
                _settingsWindow.Refresh();
        }

        private void ToggleStartWithWindows()
        {
            bool enable = !AutoStart.IsEnabled;
            AutoStart.Set(enable);
            _settings.StartWithWindows = enable;
            Persist();
            _tray.Invalidate();
            RefreshUi(false);
        }

        private void ReregisterHotkeys()
        {
            if (_hotkeys != null)
                _hotkeys.Dispose();
            RegisterHotkeys();
        }

        private void RegisterHotkeys()
        {
            _hotkeys = new GlobalHotkeys();
            double step = _settings.StepPercent / 100.0;

            _hotkeys.TryRegister(_settings.HotkeyBrighter, () => StepBrightness(step));
            _hotkeys.TryRegister(_settings.HotkeyDimmer, () => StepBrightness(-step));
            _hotkeys.TryRegister(_settings.HotkeyToggleAdaptive, ToggleAuto);
            _hotkeys.TryRegister(_settings.HotkeyShowPanel, () => ShowPanel(fromTray: false));
        }

        // ---- panel ---------------------------------------------------------------------------

        private void TogglePanel()
        {
            if (_flyout.IsVisible)
                _flyout.Hide();
            else
                ShowPanel(fromTray: true);
        }

        private void ShowPanel(bool fromTray)
        {
            if (_dark.IsShown)
                WakeScreen("the panel was asked for");

            // Each step is timed and written down: when the panel feels slow, panel-timing.log
            // says which step took the time.
            var watch = Stopwatch.StartNew();
            var steps = new System.Text.StringBuilder();
            Action<string> mark = name =>
            {
                steps.Append(" | ").Append(name).Append(' ').Append(watch.ElapsedMilliseconds);
                watch.Restart();
            };

            _theme = Theme.Current(_settings.Accent);
            _flyout.ApplyTheme(_theme);
            mark("colours");

            _brightness.Refresh();
            mark("brightness");
            _microphone.Tick();
            mark("microphone");

            // The rows are filled before measuring: the panel's height depends on them.
            PushState(false);
            mark("fill");

            Size size = _flyout.MeasureDesiredSize();
            mark("measure");
            Rect workArea = new Rect(
                SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top,
                SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);

            Point cursor = CursorPosition.GetInDeviceIndependentPixels();
            FlyoutAnchor anchor = fromTray ? FlyoutAnchor.Cursor : ResolveKeyboardAnchor();

            Point position = FlyoutPlacement.Resolve(anchor, Rect.Empty, workArea, size, cursor, FlyoutPlacement.DefaultMargin);
            _flyout.ShowAt(position);
            mark("show");
            ApplyTimerInterval();
            RefreshUi(false);
            mark("refresh");

            try
            {
                string path = AppPaths.LogPath("panel-timing.log");
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 65536)
                    System.IO.File.WriteAllText(path, string.Empty);
                System.IO.File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss")
                    + (fromTray ? " click waited " + TrayPresence.LastClickWait + " ms" : " asked from outside")
                    + steps + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Opened by hotkey the cursor is meaningless, so fall back to the corner nearest the
        /// notification area unless the user pinned it somewhere specific.
        /// </summary>
        private FlyoutAnchor ResolveKeyboardAnchor()
        {
            return _settings.Anchor == FlyoutAnchor.TrayIcon || _settings.Anchor == FlyoutAnchor.Cursor
                ? FlyoutAnchor.BottomRight
                : _settings.Anchor;
        }

        // ---- loop ----------------------------------------------------------------------------

        private void OnTimerTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = (now - _lastTick).TotalSeconds;
            _lastTick = now;

            if (_engine.IsEnabled)
                _engine.Tick(elapsed);
            else
                _brightness.Refresh();

            RefreshUi(true);
            ApplyTimerInterval();
        }

        /// <summary>
        /// Poll fast while the panel is on screen, at the sensor cadence while adapting, and slowly
        /// otherwise - just often enough to notice the display coming back.
        /// </summary>
        private void ApplyTimerInterval()
        {
            bool panelOpen = _flyout != null && _flyout.IsVisible;
            int desired = panelOpen
                ? 250
                : (_engine.IsEnabled ? Math.Max(200, _settings.SampleIntervalMilliseconds) : 4000);

            if (desired == _timerInterval)
                return;
            _timerInterval = desired;
            _timer.Interval = TimeSpan.FromMilliseconds(desired);
        }

        private void OnBrightnessChanged(object sender, BrightnessChangedEventArgs e)
        {
            RefreshUi(e.Origin != BrightnessOrigin.User);
        }

        private void RefreshUi(bool animate)
        {
            bool connected = _brightness.IsConnected;
            _tray.Update(_brightness.DeviceName, _brightness.Level, _brightness.Nits,
                _settings.Mode, connected, _lid.KeepsAwake, _lid.Error || _lid.Unknown);

            if (_flyout.IsVisible)
                PushState(animate);
        }

        private void PushState(bool animate)
        {
            _flyout.SetDevice(_brightness.DeviceName, _brightness.IsConnected);
            _flyout.SetBrightness(_brightness.Level, _brightness.Nits, animate);
            _flyout.SetMode(_settings.Mode, _sensor.IsAvailable, _engine.SensorReporting,
                _engine.Lux, _engine.TargetNits, _engine.IsPaused,
                _schedule.IsDay(DateTime.Now) ? "the day level now" : "the night level now", false);
            _flyout.SetSchedule(_schedule.DayStart, _schedule.DayLevel, _schedule.NightStart, _schedule.NightLevel);
            _flyout.SetLid(_lid.Automatic, _lid.Subtitle, _lid.ShortStatus, _lid.KeepsAwake, _lid.Error || _lid.Unknown, _lid.Hint);
            _flyout.SetCamera(_camera.Enabled, _camera.IsInstalled, _camera.Status, _settings.CameraFollowZoom);
            _flyout.SetBlur(_camera.Enabled && _camera.IsInstalled, _settings.CameraBlur, _camera.BlurStatus, _settings.CameraBlurStrength);
            _flyout.SetMicrophone(_microphone.Enabled, _microphone.Present, _microphone.Status);
        }

        // ---- lifecycle -----------------------------------------------------------------------

        private void Persist()
        {
            _settings.AdaptiveEnabled = _settings.Mode == BrightnessMode.Auto;
            _settings.OffsetEv = _engine.OffsetEv;
            try
            {
                _settings.Save();
            }
            catch (Exception)
            {
                // A read-only folder should not take the app down.
            }
        }

        private void OpenSettingsFile()
        {
            try
            {
                Persist();
                Process.Start(new ProcessStartInfo(AppPaths.SettingsFilePath) { UseShellExecute = true });
            }
            catch (Exception)
            {
            }
        }

        private void Quit()
        {
            Persist();
            _application.Shutdown(0);
        }

        private void Cleanup()
        {
            if (_dark.IsShown && _keepDarkOnQuit)
            {
                // Closed for a new version while he sleeps ("quit dark"): the black windows go with
                // the app, the backlight stays at its lowest, and the next start goes dark again.
                _dark.Close();
                _settings.DarkSeenAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                Persist();
                NoteDark("the app is closing while dark and was asked to keep it so: the next start goes dark again");
            }
            else if (_dark.IsShown)
            {
                WakeScreen("the app is closing");
            }
            if (_buttonTimer != null) _buttonTimer.Stop();
            if (_buttons != null) _buttons.Dispose();
            if (_housekeeping != null) _housekeeping.Stop();
            if (_cameraTimer != null) _cameraTimer.Stop();
            if (_timer != null) _timer.Stop();
            if (_hotkeys != null) _hotkeys.Dispose();
            if (_tray != null) _tray.Dispose();
            if (_camera != null) _camera.Dispose();
            // Quitting gives the lid back to Windows: closed means sleep again.
            if (_lid != null) _lid.Restore();
            var disposableSensor = _sensor as IDisposable;
            if (disposableSensor != null) disposableSensor.Dispose();
            if (_controller != null) _controller.Dispose();
        }

        /// <summary>
        /// Asks the running app to quit the proper way (settings saved, camera part stopped, the
        /// lid given back to Windows). Returns false when no app is running.
        /// </summary>
        public static bool RequestQuit(bool keepDark = false)
        {
            if (keepDark)
            {
                Signal(KeepDarkEventName);
                Thread.Sleep(300);          // the first wish must be heard before the second
            }
            return Signal(QuitEventName);
        }

        /// <summary>Asks the running app to make the screen dark. Returns false when no app is running.</summary>
        public static bool RequestDark()
        {
            return Signal(DarkEventName);
        }

        /// <summary>Asks the running app to light the screen again. Returns false when no app is running.</summary>
        public static bool RequestWake()
        {
            return Signal(WakeEventName);
        }

        private static bool Signal(string eventName)
        {
            try
            {
                using (EventWaitHandle handle = EventWaitHandle.OpenExisting(eventName))
                    handle.Set();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Does <paramref name="action"/> on the app's own thread each time the named signal is given.</summary>
        private void ListenFor(string eventName, Action action, bool onListenerThread = false)
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
            var thread = new Thread(() =>
            {
                while (true)
                {
                    handle.WaitOne();
                    Dispatcher dispatcher = _application.Dispatcher;
                    if (dispatcher == null)
                        return;
                    if (onListenerThread)
                        action();
                    else
                        dispatcher.BeginInvoke(action);
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>Asks the running app to open its camera window. Returns false when no app is running.</summary>
        public static bool RequestPreview()
        {
            try
            {
                using (EventWaitHandle handle = EventWaitHandle.OpenExisting(PreviewEventName))
                    handle.Set();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void ListenForPreviewRequests()
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, PreviewEventName);
            var thread = new Thread(() =>
            {
                while (true)
                {
                    handle.WaitOne();
                    Dispatcher dispatcher = _application.Dispatcher;
                    if (dispatcher == null)
                        return;
                    dispatcher.BeginInvoke(new Action(ShowCameraPreview));
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private void ListenForQuitRequests()
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
            var thread = new Thread(() =>
            {
                handle.WaitOne();
                Dispatcher dispatcher = _application.Dispatcher;
                if (dispatcher != null)
                    dispatcher.BeginInvoke(new Action(Quit));
            });
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>A second launch just asks the running instance to show its panel.</summary>
        private static void SignalRunningInstance()
        {
            try
            {
                using (EventWaitHandle handle = EventWaitHandle.OpenExisting(ShowPanelEventName))
                    handle.Set();
            }
            catch (Exception)
            {
            }
        }

        private void ListenForShowRequests()
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, ShowPanelEventName);
            var thread = new Thread(() =>
            {
                while (true)
                {
                    handle.WaitOne();
                    Dispatcher dispatcher = _application.Dispatcher;
                    if (dispatcher == null)
                        return;
                    dispatcher.BeginInvoke(new Action(() => ShowPanel(fromTray: false)));
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }
    }
}
