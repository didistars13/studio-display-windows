using System;
using System.Collections.Generic;
using System.Globalization;
using Gaffer.Ambient;
using Gaffer.Brightness;
using Gaffer.Settings;

namespace Gaffer.App
{
    /// <summary>
    /// The things the app can do that are not settings: buttons in the settings window need
    /// somewhere to send their effects, and the catalogue must not reach into the running app to
    /// find them.
    /// </summary>
    public sealed class SettingsCommands
    {
        public Action OpenSettingsFile { get; set; }
        public Action ForgetLearnedPreference { get; set; }
        public Action ForgetCameraCalibration { get; set; }
        public Action RestoreDefaults { get; set; }
        public Func<string> DescribeState { get; set; }
    }

    /// <summary>
    /// Everything that can be configured, in the order it is presented.
    ///
    /// The same set the settings file holds: the window is a friendlier way in, not a different set
    /// of capabilities, so nothing is reachable only through the UI.
    /// </summary>
    public static class SettingsCatalogue
    {
        public static IList<SettingPage> Build(AppSettings settings, SettingsCommands commands)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            if (commands == null) throw new ArgumentNullException("commands");

            return new List<SettingPage>
            {
                BuildDisplayPage(settings),
                BuildAdaptivePage(settings, commands),
                BuildCameraPage(settings, commands),
                BuildLidPage(settings),
                BuildHotkeyPage(settings),
                BuildAppearancePage(settings),
                BuildAboutPage(commands)
            };
        }

        private static SettingPage BuildDisplayPage(AppSettings s)
        {
            return new SettingPage("Brightness", "Who sets the brightness, the clock's times, and how the slider behaves.",
                new SettingGroup("Who sets it",
                    new ChoiceSetting("Brightness is set", "By hand, by the clock, or by the screen's own light sensor.",
                        new List<SettingChoice>
                        {
                            new SettingChoice(BrightnessMode.Manual.ToString(), "Manual"),
                            new SettingChoice(BrightnessMode.Schedule.ToString(), "Schedule"),
                            new SettingChoice(BrightnessMode.Auto.ToString(), "Auto")
                        },
                        () => s.Mode.ToString(),
                        value => s.Mode = ParseEnum(value, s.Mode))),
                new SettingGroup("Schedule (by the clock)",
                    new TextSetting("Day begins", "Hours and minutes, like 07:00.",
                        () => s.ScheduleDayStart, v => s.ScheduleDayStart = v)
                    { Placeholder = "07:00", IsValid = IsTimeOfDay },
                    new NumberSetting("Day brightness", "Where the slider stands during the day.",
                        0, 100, 1, () => s.ScheduleDayPercent, v => s.ScheduleDayPercent = v) { Format = "0", Unit = "%" },
                    new TextSetting("Night begins", "Hours and minutes, like 21:00.",
                        () => s.ScheduleNightStart, v => s.ScheduleNightStart = v)
                    { Placeholder = "21:00", IsValid = IsTimeOfDay },
                    new NumberSetting("Night brightness", "Where the slider stands at night.",
                        0, 100, 1, () => s.ScheduleNightPercent, v => s.ScheduleNightPercent = v) { Format = "0", Unit = "%" },
                    new NumberSetting("Glide", "How long the change from one to the other takes.",
                        0, 120, 1, () => s.ScheduleFadeMinutes, v => s.ScheduleFadeMinutes = v) { Format = "0", Unit = "min" }),
                new SettingGroup("Slider",
                    new ChoiceSetting("Feel", "Gamma spends more of the travel where small changes are visible.",
                        new List<SettingChoice>
                        {
                            new SettingChoice(BrightnessCurve.Gamma.ToString(), "Perceptual"),
                            new SettingChoice(BrightnessCurve.Linear.ToString(), "Linear"),
                            new SettingChoice(BrightnessCurve.Logarithmic.ToString(), "Logarithmic")
                        },
                        () => s.Curve.ToString(),
                        value => s.Curve = ParseEnum(value, s.Curve)),
                    new NumberSetting("Gamma", "Higher gives finer control at the dim end.",
                        1.2, 3.2, 0.1, () => s.Gamma, v => s.Gamma = v)
                    { Available = () => s.Curve == BrightnessCurve.Gamma },
                    new NumberSetting("Step size", "How far one hotkey press or scroll notch moves.",
                        1, 20, 1, () => s.StepPercent, v => s.StepPercent = v) { Format = "0", Unit = "%" }),
                new SettingGroup("Fades",
                    new NumberSetting("While dragging", "Hardware ramp applied to slider moves. Zero is instant.",
                        0, 500, 10, () => s.ManualFadeMilliseconds, v => s.ManualFadeMilliseconds = (int)v)
                    { Format = "0", Unit = "ms" },
                    new NumberSetting("Hotkey step", "Ramp applied to a keyboard step.",
                        0, 800, 10, () => s.HotkeyFadeMilliseconds, v => s.HotkeyFadeMilliseconds = (int)v)
                    { Format = "0", Unit = "ms" }));
        }

        private static SettingPage BuildAdaptivePage(AppSettings s, SettingsCommands commands)
        {
            return new SettingPage("Light sensor", "How Auto turns the room's light into brightness.",
                new SettingGroup("Limits",
                    new NumberSetting("Dimmest", "Never go below this in adaptive mode.",
                        4, 300, 1, () => s.MinNits, v => s.MinNits = v) { Format = "0", Unit = "nits" },
                    new NumberSetting("Brightest", "Never go above this in adaptive mode.",
                        50, 600, 5, () => s.MaxNits, v => s.MaxNits = v) { Format = "0", Unit = "nits" }),
                new SettingGroup("Response",
                    new NumberSetting("Brightening", "Time constant when the room gets lighter.",
                        0.2, 20, 0.2, () => s.RiseSeconds, v => s.RiseSeconds = v) { Unit = "s" },
                    new NumberSetting("Darkening", "Slower than brightening, so a passing hand is ignored.",
                        0.2, 40, 0.2, () => s.FallSeconds, v => s.FallSeconds = v) { Unit = "s" },
                    new NumberSetting("Quiet after you adjust", "Pause corrections after a manual change.",
                        0, 120, 1, () => s.PauseAfterUserSeconds, v => s.PauseAfterUserSeconds = v)
                    { Format = "0", Unit = "s" },
                    new NumberSetting("Sensor interval", "How often the light sensor is read.",
                        200, 5000, 100, () => s.SampleIntervalMilliseconds, v => s.SampleIntervalMilliseconds = (int)v)
                    { Format = "0", Unit = "ms" }),
                new SettingGroup("Thresholds",
                    new NumberSetting("Ignore changes under", "Fraction of current luminance a change must exceed.",
                        0, 0.4, 0.01, () => s.RelativeDeadband, v => s.RelativeDeadband = v) { Format = "0.00" },
                    new NumberSetting("Ignore steps under", "Absolute floor on a correction.",
                        0, 20, 0.5, () => s.MinimumNitsStep, v => s.MinimumNitsStep = v) { Unit = "nits" },
                    new NumberSetting("Correction fade", "Hardware ramp for an adaptive correction.",
                        0, 4000, 100, () => s.AdaptiveFadeMilliseconds, v => s.AdaptiveFadeMilliseconds = (int)v)
                    { Format = "0", Unit = "ms" }),
                new SettingGroup("The curve",
                    new TextSetting("Anchor points",
                        "lux:nits pairs, interpolated in log space. The whole mapping lives here.",
                        () => s.AdaptiveCurveSpec, v => s.AdaptiveCurveSpec = v)
                    {
                        Placeholder = "0:20,10:45,150:150,10000:600",
                        IsValid = IsWellFormedCurve
                    },
                    new NumberSetting("Preference limit", "How far your own adjustments may pull the curve.",
                        0, 4, 0.25, () => s.OffsetLimitEv, v => s.OffsetLimitEv = v) { Unit = "stops" },
                    new ActionSetting("Learned preference",
                        "The app remembers how much brighter or dimmer than the curve you like it.",
                        "Forget", commands.ForgetLearnedPreference)));
        }

        private static SettingPage BuildCameraPage(AppSettings s, SettingsCommands commands)
        {
            return new SettingPage("Camera", "The camera that follows you. In a call, choose the camera named \"" + CameraFollowHost.CameraName + "\".",
                new SettingGroup("Following",
                    new ToggleSetting("Camera follows me", "Moves and zooms the picture to keep you in it. The real camera is on only during a call.",
                        () => s.CameraFollow, v => s.CameraFollow = v),
                    new NumberSetting("Picture at the desk", "How far in the picture stays while it follows. The further in, the more room it has to slide after you.",
                        CameraFollowHost.WidestFollowZoom, CameraFollowHost.ClosestFollowZoom, 0.05,
                        () => s.CameraFollowZoom, v => s.CameraFollowZoom = v) { Format = "0.00", Unit = "x" },
                    new NumberSetting("How close when you are far", "How much of the picture's height your face fills once you step back.",
                        CameraFollowHost.WidestTightness, CameraFollowHost.ClosestTightness, 0.01,
                        () => s.CameraTightness, v => s.CameraTightness = v) { Format = "0.00" },
                    new ToggleSetting("Keep everybody in the picture", "Off: it follows one person, the nearest. On: it widens to hold everyone.",
                        () => s.CameraEveryone, v => s.CameraEveryone = v),
                    new NumberSetting("Closest zoom", "It never zooms in further than this, so the picture stays sharp.",
                        1, 8, 0.5, () => s.CameraMaxZoom, v => s.CameraMaxZoom = v) { Format = "0.0", Unit = "x" }),
                new SettingGroup("The room behind you",
                    new ToggleSetting("Blur the room behind me", "You stay sharp and the room goes soft, the way a camera's lens does it. The graphics card does the work, only during a call.",
                        () => s.CameraBlur, v => s.CameraBlur = v),
                    new NumberSetting("How strong", "From a little soft (0) to only shapes and light (1).",
                        0, 1, 0.05, () => s.CameraBlurStrength, v => s.CameraBlurStrength = v) { Format = "0.00" }));
        }

        private static SettingPage BuildLidPage(AppSettings s)
        {
            return new SettingPage("Lid and microphone", null,
                new SettingGroup("Lid",
                    new ToggleSetting("Stay awake with the lid closed",
                        "While the Apple screen is attached, closing the lid does nothing. Without it the laptop sleeps as usual. Other screens can be named in settings.ini (lidAlsoAwakeWith).",
                        () => s.LidKeepAwake, v => s.LidKeepAwake = v)),
                new SettingGroup("Microphone",
                    new ToggleSetting("Screen's microphone for calls",
                        "Windows hands calls to your headphones' small microphone each time they connect. This puts the screen's microphone back.",
                        () => s.UseScreenMicrophone, v => s.UseScreenMicrophone = v)),
                new SettingGroup("Stream Deck",
                    new NumberSetting("The Stream Deck's own light", "How bright its keys and strip are. The app keeps this, so every page and Screen off can use it. (0 here means: never set, left alone.)",
                        0, 100, 2, () => Math.Max(0, s.DeckLight) * 100, v => s.DeckLight = v < 2 ? -1 : v / 100.0) { Format = "0", Unit = "%" },
                    new ToggleSetting("Dark together with Screen off", "Screen off takes the Stream Deck dark too, and brings it back with the screen.",
                        () => s.DeckDarkWithScreen, v => s.DeckDarkWithScreen = v)));
        }

        private static SettingPage BuildHotkeyPage(AppSettings s)
        {
            return new SettingPage("Hotkeys", "System-wide, and left alone if another app already owns one.",
                new SettingGroup("Shortcuts",
                    new HotkeySetting("Brighter", null, () => s.HotkeyBrighter, v => s.HotkeyBrighter = v),
                    new HotkeySetting("Dimmer", null, () => s.HotkeyDimmer, v => s.HotkeyDimmer = v),
                    new HotkeySetting("Auto brightness on / off", null,
                        () => s.HotkeyToggleAdaptive, v => s.HotkeyToggleAdaptive = v),
                    new HotkeySetting("Show the panel", null, () => s.HotkeyShowPanel, v => s.HotkeyShowPanel = v)));
        }

        private static SettingPage BuildAppearancePage(AppSettings s)
        {
            return new SettingPage("Appearance", "Where the panel opens and what colour it uses.",
                new SettingGroup("Panel",
                    new ChoiceSetting("Opens", "Where the panel appears when you click the tray icon.",
                        new List<SettingChoice>
                        {
                            new SettingChoice(FlyoutAnchor.TrayIcon.ToString(), "By the icon"),
                            new SettingChoice(FlyoutAnchor.Cursor.ToString(), "At the pointer"),
                            new SettingChoice(FlyoutAnchor.BottomRight.ToString(), "Bottom right"),
                            new SettingChoice(FlyoutAnchor.BottomLeft.ToString(), "Bottom left")
                        },
                        () => s.Anchor.ToString(),
                        value => s.Anchor = ParseEnum(value, s.Anchor)),
                    new TextSetting("Accent", "'auto' follows the Windows accent colour, or give a #RRGGBB.",
                        () => s.Accent, v => s.Accent = v)
                    {
                        Placeholder = "auto",
                        IsValid = text => string.IsNullOrEmpty(text)
                                          || string.Equals(text.Trim(), "auto", StringComparison.OrdinalIgnoreCase)
                                          || Theme.ParseAccent(text) != null
                    }),
                new SettingGroup("Startup",
                    new ToggleSetting("Start with Windows", "Starts when you sign in, and again by itself if it ever stops with an error.",
                        () => s.StartWithWindows, v => { s.StartWithWindows = v; AutoStart.Set(v); })));
        }

        private static SettingPage BuildAboutPage(SettingsCommands commands)
        {
            return new SettingPage("About", null,
                new SettingGroup("This copy",
                    new ActionSetting("Settings file",
                        "Every setting here is a line in a commented text file. Nothing is hidden from it.",
                        "Open", commands.OpenSettingsFile),
                    new ActionSetting("Defaults", "Put every setting back to how it shipped.",
                        "Restore", commands.RestoreDefaults)));
        }

        private static bool IsTimeOfDay(string text)
        {
            TimeSpan time;
            return BrightnessSchedule.TryParseTime(text, out time);
        }

        /// <summary>Blank means "use the shipped curve"; anything else has to actually parse.</summary>
        private static bool IsWellFormedCurve(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
                return true;

            AdaptiveCurve parsed;
            return AdaptiveCurve.TryParse(text, out parsed);
        }

        private static T ParseEnum<T>(string value, T fallback) where T : struct
        {
            try
            {
                return (T)Enum.Parse(typeof(T), value, true);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        /// <summary>Formats a number the way the window shows it, for tests and tooltips.</summary>
        public static string Describe(NumberSetting setting)
        {
            string text = setting.Read().ToString(setting.Format, CultureInfo.CurrentCulture);
            return string.IsNullOrEmpty(setting.Unit) ? text : text + " " + setting.Unit;
        }
    }
}
