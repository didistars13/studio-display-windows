using System;
using System.Collections.Generic;
using System.Reflection;
using Gaffer.Ambient;
using Gaffer.Brightness;
using Gaffer.Camera;

namespace Gaffer.App
{
    public enum FlyoutAnchor
    {
        /// <summary>Above the tray icon, the way Windows' own volume flyout behaves.</summary>
        TrayIcon,
        Cursor,
        BottomLeft,
        BottomRight
    }

    /// <summary>Typed view over the settings file. Defaults here are the shipped behaviour.</summary>
    public sealed class AppSettings
    {
        public AppSettings()
        {
            AdaptiveEnabled = false;
            Curve = BrightnessCurve.Gamma;
            Gamma = BrightnessScale.DefaultGamma;

            AdaptiveCurveSpec = AdaptiveCurve.CreateDefault().Format();
            OffsetEv = 0;

            var defaults = new AdaptiveOptions();
            MinNits = defaults.MinNits;
            MaxNits = defaults.MaxNits;
            RiseSeconds = defaults.RiseSeconds;
            FallSeconds = defaults.FallSeconds;
            RelativeDeadband = defaults.RelativeDeadband;
            MinimumNitsStep = defaults.MinimumNitsStep;
            AdaptiveFadeMilliseconds = defaults.FadeMilliseconds;
            PauseAfterUserSeconds = defaults.PauseAfterUserSeconds;
            OffsetLimitEv = defaults.OffsetLimitEv;

            SampleIntervalMilliseconds = 1000;
            ManualFadeMilliseconds = 0;
            HotkeyFadeMilliseconds = 180;
            StepPercent = 5;

            HotkeyBrighter = "Ctrl+Alt+Up";
            HotkeyDimmer = "Ctrl+Alt+Down";
            HotkeyToggleAdaptive = "Ctrl+Alt+A";
            HotkeyShowPanel = "Ctrl+Alt+B";

            Anchor = FlyoutAnchor.TrayIcon;
            Accent = "auto";

            AdaptiveImageEnabled = false;
            AutoFramingEnabled = false;
            CalmMode = false;

            var framingDefaults = new AutoFramingOptions();
            FaceDeadband = framingDefaults.EnterDeadband;
            FaceTargetHeight = framingDefaults.TargetFaceHeight;
            FaceDwellSeconds = framingDefaults.DwellSeconds;
            FaceSmoothSeconds = framingDefaults.SmoothTimeSeconds;
            FaceZoomSmoothSeconds = framingDefaults.ZoomSmoothTimeSeconds;
            FaceMaxSpeed = framingDefaults.MaxSpeedFraction;
            FaceLostSeconds = framingDefaults.LostFaceSeconds;
            FaceCoastSeconds = framingDefaults.CoastSeconds;
            FaceZoomDeadband = framingDefaults.ZoomDeadband;
            FaceVerticalBias = framingDefaults.VerticalBias;
            ImageCameraName = string.Empty;
            FramingCameraName = string.Empty;
            FramingByCamera = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            CalibrationByCamera = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var imageDefaults = new AdaptiveImageOptions();
            ImageRiseSeconds = imageDefaults.RiseSeconds;
            ImageFallSeconds = imageDefaults.FallSeconds;
            ImageDeadband = imageDefaults.Deadband;
            ImageBrightnessCurve = ImageToneCurve.DefaultBrightness().Format();
            ImageContrastCurve = ImageToneCurve.DefaultContrast().Format();
            ImageBacklightCurve = ImageToneCurve.DefaultBacklightCompensation().Format();

            Mode = BrightnessMode.Manual;
            var schedule = new BrightnessSchedule();
            ScheduleDayStart = BrightnessSchedule.FormatTime(schedule.DayStart);
            ScheduleNightStart = BrightnessSchedule.FormatTime(schedule.NightStart);
            ScheduleDayPercent = schedule.DayLevel * 100;
            ScheduleNightPercent = schedule.NightLevel * 100;
            ScheduleFadeMinutes = schedule.FadeMinutes;

            LidKeepAwake = true;
            UseScreenMicrophone = true;
            CameraFollow = true;
            CameraTightness = 0.32;
            CameraFollowZoom = 1.5;
            CameraEveryone = false;
            CameraMaxZoom = 4.0;
            CameraBlur = false;
            CameraBlurStrength = 0.55;
            DarkSavedLevel = -1;
            DarkSeenAt = string.Empty;
            LidAlsoWith = string.Empty;
            DeckLight = -1;
            DeckDarkWithScreen = true;
            StartWithWindows = true;
        }

        // ---- Studio Display: the parts added to Gaffer ------------------------------------

        /// <summary>By hand, by the clock, or by the light sensor.</summary>
        public BrightnessMode Mode { get; set; }

        public string ScheduleDayStart { get; set; }
        public string ScheduleNightStart { get; set; }
        public double ScheduleDayPercent { get; set; }
        public double ScheduleNightPercent { get; set; }
        public double ScheduleFadeMinutes { get; set; }

        /// <summary>Keep the laptop awake with its lid closed while a known screen is attached.</summary>
        public bool LidKeepAwake { get; set; }

        /// <summary>Keep the screen's microphone as Windows' microphone, for calls too.</summary>
        public bool UseScreenMicrophone { get; set; }

        /// <summary>Run the camera part that follows a face and zooms.</summary>
        public bool CameraFollow { get; set; }

        /// <summary>How much of the picture's height the face should fill.</summary>
        public double CameraTightness { get; set; }

        /// <summary>How far in the picture stays while it follows: the room it has to slide sideways.</summary>
        public double CameraFollowZoom { get; set; }

        /// <summary>Keep everybody in the picture rather than one person.</summary>
        public bool CameraEveryone { get; set; }

        public double CameraMaxZoom { get; set; }

        /// <summary>The room behind the person is blurred in the camera's picture.</summary>
        public bool CameraBlur { get; set; }

        /// <summary>0: only a little soft. 1: the room is shapes and light.</summary>
        public double CameraBlurStrength { get; set; }

        /// <summary>
        /// The app's own note, not a choice: the brightness to go back to, written while the
        /// screen is dark, so that a start after a crash does not leave it at its dimmest. -1: none.
        /// </summary>
        public double DarkSavedLevel { get; set; }

        /// <summary>The app's own note: when the screen was last known to be dark (written once a minute while it is).</summary>
        public string DarkSeenAt { get; set; }

        /// <summary>
        /// Other screens that keep the laptop awake with its lid closed, each as the screen's
        /// seven-letter id and a name: "ACR100D:Predator, DEL41A8:Dell". Apple's own are always in.
        /// </summary>
        public string LidAlsoWith { get; set; }

        /// <summary>
        /// The light of a Stream Deck's own screens, 0.02 to 1. -1: never set here, and then the
        /// app leaves the deck's light alone (it cannot ask the deck what it is).
        /// </summary>
        public double DeckLight { get; set; }

        /// <summary>"Screen off" takes the Stream Deck dark too, and brings it back with the screen.</summary>
        public bool DeckDarkWithScreen { get; set; }

        public bool StartWithWindows { get; set; }

        public BrightnessSchedule ToSchedule()
        {
            var schedule = new BrightnessSchedule();
            TimeSpan time;
            if (BrightnessSchedule.TryParseTime(ScheduleDayStart, out time)) schedule.DayStart = time;
            if (BrightnessSchedule.TryParseTime(ScheduleNightStart, out time)) schedule.NightStart = time;
            schedule.DayLevel = Math.Max(0, Math.Min(1, ScheduleDayPercent / 100.0));
            schedule.NightLevel = Math.Max(0, Math.Min(1, ScheduleNightPercent / 100.0));
            schedule.FadeMinutes = Math.Max(0, ScheduleFadeMinutes);
            return schedule;
        }

        public bool AdaptiveEnabled { get; set; }
        public BrightnessCurve Curve { get; set; }
        public double Gamma { get; set; }

        public string AdaptiveCurveSpec { get; set; }
        public double OffsetEv { get; set; }
        public double MinNits { get; set; }
        public double MaxNits { get; set; }
        public double RiseSeconds { get; set; }
        public double FallSeconds { get; set; }
        public double RelativeDeadband { get; set; }
        public double MinimumNitsStep { get; set; }
        public int AdaptiveFadeMilliseconds { get; set; }
        public double PauseAfterUserSeconds { get; set; }
        public double OffsetLimitEv { get; set; }

        public int SampleIntervalMilliseconds { get; set; }
        public int ManualFadeMilliseconds { get; set; }
        public int HotkeyFadeMilliseconds { get; set; }
        public double StepPercent { get; set; }

        public string HotkeyBrighter { get; set; }
        public string HotkeyDimmer { get; set; }
        public string HotkeyToggleAdaptive { get; set; }
        public string HotkeyShowPanel { get; set; }

        public FlyoutAnchor Anchor { get; set; }

        /// <summary>"auto" to follow the Windows accent, or a #RRGGBB colour.</summary>
        public string Accent { get; set; }

        public bool AdaptiveImageEnabled { get; set; }

        /// <summary>Follow a face by moving the camera's digital pan, tilt and zoom.</summary>
        public bool AutoFramingEnabled { get; set; }

        /// <summary>
        /// Hold the shot still and move only occasionally, for calls where a constantly-adjusting
        /// picture is a distraction. Overlays the tuning without overwriting it.
        /// </summary>
        public bool CalmMode { get; set; }

        public double FaceDeadband { get; set; }
        public double FaceTargetHeight { get; set; }
        public double FaceDwellSeconds { get; set; }
        public double FaceSmoothSeconds { get; set; }
        public double FaceZoomSmoothSeconds { get; set; }
        public double FaceMaxSpeed { get; set; }
        public double FaceLostSeconds { get; set; }
        public double FaceCoastSeconds { get; set; }
        public double FaceZoomDeadband { get; set; }
        public double FaceVerticalBias { get; set; }

        /// <summary>Name fragment of the camera to tune, or empty to pick the first capable one.</summary>
        public string ImageCameraName { get; set; }

        /// <summary>Name fragment of the camera to frame, or empty to pick the first capable one.</summary>
        public string FramingCameraName { get; set; }

        /// <summary>Remembered framing per camera, keyed by a sanitised camera name.</summary>
        public Dictionary<string, string> FramingByCamera { get; set; }

        /// <summary>Measured axis constants, keyed "camera.axis" - so calibration happens once.</summary>
        public Dictionary<string, string> CalibrationByCamera { get; set; }

        public double ImageRiseSeconds { get; set; }
        public double ImageFallSeconds { get; set; }
        public double ImageDeadband { get; set; }
        public string ImageBrightnessCurve { get; set; }
        public string ImageContrastCurve { get; set; }
        public string ImageBacklightCurve { get; set; }

        /// <summary>
        /// Overwrites every simple setting from <paramref name="other"/>, in place, so anything
        /// holding this instance sees the change.
        ///
        /// Reflected over the properties rather than assigned one by one, because this backs
        /// "restore defaults", which has to cover *every* setting, and a hand-written list would
        /// silently stop covering each new one. Only value types and strings are copied - the
        /// per-camera dictionaries are learned facts about the hardware, not preferences, so they
        /// survive.
        /// </summary>
        public void CopyFrom(AppSettings other)
        {
            if (other == null)
                return;

            foreach (PropertyInfo property in typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || !property.CanWrite)
                    continue;
                if (!property.PropertyType.IsValueType && property.PropertyType != typeof(string))
                    continue;
                property.SetValue(this, property.GetValue(other, null), null);
            }
        }

        public static AppSettings Load()
        {
            return FromFile(SettingsFile.Read(AppPaths.SettingsFilePath));
        }

        public static AppSettings FromFile(SettingsFile file)
        {
            var settings = new AppSettings();
            var d = new AppSettings();

            settings.AdaptiveEnabled = file.GetBool("adaptive", d.AdaptiveEnabled);
            settings.Curve = file.GetEnum("curve", d.Curve);
            settings.Gamma = file.GetDouble("gamma", d.Gamma);

            settings.AdaptiveCurveSpec = file.GetString("adaptiveCurve", d.AdaptiveCurveSpec);
            settings.OffsetEv = file.GetDouble("offsetEv", d.OffsetEv);
            settings.MinNits = file.GetDouble("minNits", d.MinNits);
            settings.MaxNits = file.GetDouble("maxNits", d.MaxNits);
            settings.RiseSeconds = file.GetDouble("riseSeconds", d.RiseSeconds);
            settings.FallSeconds = file.GetDouble("fallSeconds", d.FallSeconds);
            settings.RelativeDeadband = file.GetDouble("deadband", d.RelativeDeadband);
            settings.MinimumNitsStep = file.GetDouble("minNitsStep", d.MinimumNitsStep);
            settings.AdaptiveFadeMilliseconds = file.GetInt("adaptiveFadeMs", d.AdaptiveFadeMilliseconds);
            settings.PauseAfterUserSeconds = file.GetDouble("pauseAfterUserSeconds", d.PauseAfterUserSeconds);
            settings.OffsetLimitEv = file.GetDouble("offsetLimitEv", d.OffsetLimitEv);

            settings.SampleIntervalMilliseconds = file.GetInt("sampleIntervalMs", d.SampleIntervalMilliseconds);
            settings.ManualFadeMilliseconds = file.GetInt("manualFadeMs", d.ManualFadeMilliseconds);
            settings.HotkeyFadeMilliseconds = file.GetInt("hotkeyFadeMs", d.HotkeyFadeMilliseconds);
            settings.StepPercent = file.GetDouble("stepPercent", d.StepPercent);

            settings.HotkeyBrighter = file.GetString("hotkeyBrighter", d.HotkeyBrighter);
            settings.HotkeyDimmer = file.GetString("hotkeyDimmer", d.HotkeyDimmer);
            settings.HotkeyToggleAdaptive = file.GetString("hotkeyToggleAdaptive", d.HotkeyToggleAdaptive);
            settings.HotkeyShowPanel = file.GetString("hotkeyShowPanel", d.HotkeyShowPanel);

            settings.Anchor = file.GetEnum("flyoutAnchor", d.Anchor);
            settings.Accent = file.GetString("accent", d.Accent);

            settings.AdaptiveImageEnabled = file.GetBool("adaptiveImage", d.AdaptiveImageEnabled);
            settings.AutoFramingEnabled = file.GetBool("autoFraming", d.AutoFramingEnabled);
            settings.CalmMode = file.GetBool("calmMode", d.CalmMode);
            settings.FaceDeadband = file.GetDouble("faceDeadband", d.FaceDeadband);
            settings.FaceTargetHeight = file.GetDouble("faceTargetHeight", d.FaceTargetHeight);
            settings.FaceDwellSeconds = file.GetDouble("faceDwellSeconds", d.FaceDwellSeconds);
            settings.FaceSmoothSeconds = file.GetDouble("faceSmoothSeconds", d.FaceSmoothSeconds);
            settings.FaceZoomSmoothSeconds = file.GetDouble("faceZoomSmoothSeconds", d.FaceZoomSmoothSeconds);
            settings.FaceMaxSpeed = file.GetDouble("faceMaxSpeed", d.FaceMaxSpeed);
            settings.FaceLostSeconds = file.GetDouble("faceLostSeconds", d.FaceLostSeconds);
            settings.FaceCoastSeconds = file.GetDouble("faceCoastSeconds", d.FaceCoastSeconds);
            settings.FaceZoomDeadband = file.GetDouble("faceZoomDeadband", d.FaceZoomDeadband);
            settings.FaceVerticalBias = file.GetDouble("faceVerticalBias", d.FaceVerticalBias);
            settings.ImageCameraName = file.GetString("imageCamera", d.ImageCameraName);
            settings.FramingCameraName = file.GetString("framingCamera", d.FramingCameraName);
            settings.ImageRiseSeconds = file.GetDouble("imageRiseSeconds", d.ImageRiseSeconds);
            settings.ImageFallSeconds = file.GetDouble("imageFallSeconds", d.ImageFallSeconds);
            settings.ImageDeadband = file.GetDouble("imageDeadband", d.ImageDeadband);
            settings.ImageBrightnessCurve = file.GetString("imageBrightnessCurve", d.ImageBrightnessCurve);
            settings.ImageContrastCurve = file.GetString("imageContrastCurve", d.ImageContrastCurve);
            settings.ImageBacklightCurve = file.GetString("imageBacklightCurve", d.ImageBacklightCurve);

            // A settings file from Gaffer has no "brightnessMode": its adaptive switch decides.
            settings.Mode = file.GetEnum("brightnessMode",
                settings.AdaptiveEnabled ? BrightnessMode.Auto : BrightnessMode.Manual);
            settings.AdaptiveEnabled = settings.Mode == BrightnessMode.Auto;
            settings.ScheduleDayStart = file.GetString("scheduleDayStart", d.ScheduleDayStart);
            settings.ScheduleNightStart = file.GetString("scheduleNightStart", d.ScheduleNightStart);
            settings.ScheduleDayPercent = file.GetDouble("scheduleDayPercent", d.ScheduleDayPercent);
            settings.ScheduleNightPercent = file.GetDouble("scheduleNightPercent", d.ScheduleNightPercent);
            settings.ScheduleFadeMinutes = file.GetDouble("scheduleFadeMinutes", d.ScheduleFadeMinutes);
            settings.LidKeepAwake = file.GetBool("lidKeepAwake", d.LidKeepAwake);
            settings.UseScreenMicrophone = file.GetBool("useScreenMicrophone", d.UseScreenMicrophone);
            settings.CameraFollow = file.GetBool("cameraFollow", d.CameraFollow);
            settings.CameraTightness = file.GetDouble("cameraTightness", d.CameraTightness);
            settings.CameraFollowZoom = file.GetDouble("cameraFollowZoom", d.CameraFollowZoom);
            settings.CameraEveryone = file.GetBool("cameraEveryone", d.CameraEveryone);
            settings.CameraMaxZoom = file.GetDouble("cameraMaxZoom", d.CameraMaxZoom);
            settings.CameraBlur = file.GetBool("cameraBlur", d.CameraBlur);
            settings.CameraBlurStrength = Math.Max(0, Math.Min(1, file.GetDouble("cameraBlurStrength", d.CameraBlurStrength)));
            settings.DarkSavedLevel = file.GetDouble("darkSavedLevel", d.DarkSavedLevel);
            settings.DarkSeenAt = file.GetString("darkSeenAt", d.DarkSeenAt);
            settings.LidAlsoWith = file.GetString("lidAlsoAwakeWith", d.LidAlsoWith);
            settings.DeckLight = file.GetDouble("streamDeckLight", d.DeckLight);
            settings.DeckDarkWithScreen = file.GetBool("streamDeckDarkWithScreen", d.DeckDarkWithScreen);
            settings.StartWithWindows = file.GetBool("startWithWindows", d.StartWithWindows);

            foreach (KeyValuePair<string, string> entry in file.GetPrefixed("framing."))
                settings.FramingByCamera[entry.Key] = entry.Value;

            foreach (KeyValuePair<string, string> entry in file.GetPrefixed("calibration."))
                settings.CalibrationByCamera[entry.Key] = entry.Value;

            return settings;
        }

        public void Save()
        {
            SettingsFile.Write(AppPaths.SettingsFilePath, ToEntries());
        }

        public AdaptiveImageOptions ToAdaptiveImageOptions()
        {
            return new AdaptiveImageOptions
            {
                RiseSeconds = ImageRiseSeconds,
                FallSeconds = ImageFallSeconds,
                Deadband = ImageDeadband
            };
        }

        public AutoFramingOptions ToAutoFramingOptions()
        {
            return new AutoFramingOptions
            {
                EnterDeadband = FaceDeadband,
                TargetFaceHeight = FaceTargetHeight,
                DwellSeconds = FaceDwellSeconds,
                SmoothTimeSeconds = FaceSmoothSeconds,
                ZoomSmoothTimeSeconds = FaceZoomSmoothSeconds,
                MaxSpeedFraction = FaceMaxSpeed,
                LostFaceSeconds = FaceLostSeconds,
                CoastSeconds = FaceCoastSeconds,
                ZoomDeadband = FaceZoomDeadband,
                VerticalBias = FaceVerticalBias
            };
        }

        public ImageToneCurve ToImageToneCurve()
        {
            return new ImageToneCurve(new Dictionary<CameraProperty, NormalisedLuxCurve>
            {
                { CameraProperty.Brightness, NormalisedLuxCurve.Parse(ImageBrightnessCurve, ImageToneCurve.DefaultBrightness()) },
                { CameraProperty.Contrast, NormalisedLuxCurve.Parse(ImageContrastCurve, ImageToneCurve.DefaultContrast()) },
                { CameraProperty.BacklightCompensation, NormalisedLuxCurve.Parse(ImageBacklightCurve, ImageToneCurve.DefaultBacklightCompensation()) }
            });
        }

        /// <summary>Framing remembered for a camera, or an empty selection.</summary>
        public FramingSelection FramingFor(string cameraName)
        {
            string value;
            return FramingByCamera.TryGetValue(CameraSelector.ToSettingsKey(cameraName), out value)
                ? FramingSelection.Parse(value)
                : new FramingSelection();
        }

        /// <summary>Previously measured axis constant for a camera, or null if never measured.</summary>
        public AxisCalibration CalibrationFor(string cameraName, CameraProperty property)
        {
            string value;
            return CalibrationByCamera.TryGetValue(CalibrationKey(cameraName, property), out value)
                ? AxisCalibration.Parse(value)
                : null;
        }

        public void RememberCalibration(string cameraName, CameraProperty property, AxisCalibration calibration)
        {
            if (calibration == null)
                return;
            CalibrationByCamera[CalibrationKey(cameraName, property)] = calibration.Format();
        }

        private static string CalibrationKey(string cameraName, CameraProperty property)
        {
            return CameraSelector.ToSettingsKey(cameraName) + "." + property.ToString().ToLowerInvariant();
        }

        public void RememberFraming(string cameraName, FramingSelection selection)
        {
            if (selection == null || selection.IsEmpty)
                return;
            FramingByCamera[CameraSelector.ToSettingsKey(cameraName)] = selection.Format();
        }

        public AdaptiveOptions ToAdaptiveOptions()
        {
            return new AdaptiveOptions
            {
                MinNits = MinNits,
                MaxNits = MaxNits,
                RiseSeconds = RiseSeconds,
                FallSeconds = FallSeconds,
                RelativeDeadband = RelativeDeadband,
                MinimumNitsStep = MinimumNitsStep,
                FadeMilliseconds = AdaptiveFadeMilliseconds,
                PauseAfterUserSeconds = PauseAfterUserSeconds,
                OffsetLimitEv = OffsetLimitEv
            };
        }

        private IEnumerable<SettingsEntry> ToEntries()
        {
            yield return SettingsEntry.Of("brightnessMode", Mode.ToString(), "Manual (by hand), Schedule (by the clock) or Auto (the screen's light sensor).");
            yield return SettingsEntry.Of("adaptive", Mode == BrightnessMode.Auto, "Kept for Gaffer's command line: true while brightnessMode is Auto.");

            yield return SettingsEntry.Section("brightness by the clock");
            yield return SettingsEntry.Of("scheduleDayStart", ScheduleDayStart, "When the day level begins, as HH:MM.");
            yield return SettingsEntry.Of("scheduleDayPercent", ScheduleDayPercent, "Slider position for the day, in percent.");
            yield return SettingsEntry.Of("scheduleNightStart", ScheduleNightStart, "When the night level begins, as HH:MM.");
            yield return SettingsEntry.Of("scheduleNightPercent", ScheduleNightPercent, "Slider position for the night, in percent.");
            yield return SettingsEntry.Of("scheduleFadeMinutes", ScheduleFadeMinutes, "How long the glide from one level to the other takes.");

            yield return SettingsEntry.Section("lid, microphone, camera");
            yield return SettingsEntry.Of("lidKeepAwake", LidKeepAwake, "Keep the laptop awake with its lid closed while the screen is attached.");
            yield return SettingsEntry.Of("useScreenMicrophone", UseScreenMicrophone, "Keep the screen's microphone as Windows' microphone, for calls too.");
            yield return SettingsEntry.Of("cameraFollow", CameraFollow, "Follow a face and zoom, shown to call programs as the camera 'Studio Display (follows you)'.");
            yield return SettingsEntry.Of("cameraTightness", CameraTightness, "When you are far: how much of the picture's height your face fills (0.14 .. 0.70).");
            yield return SettingsEntry.Of("cameraFollowZoom", CameraFollowZoom, "How far in the picture stays while it follows (1 = whole picture, no room to slide; 1.5 = like NVIDIA).");
            yield return SettingsEntry.Of("cameraEveryone", CameraEveryone, "true: keep everybody in the picture. false: follow one person.");
            yield return SettingsEntry.Of("cameraMaxZoom", CameraMaxZoom, "Never zoom in further than this.");
            yield return SettingsEntry.Of("cameraBlur", CameraBlur, "Blur the room behind you in the camera's picture; you stay sharp.");
            yield return SettingsEntry.Of("cameraBlurStrength", CameraBlurStrength, "How strong that blur is (0 = a little soft .. 1 = only shapes and light).");
            yield return SettingsEntry.Of("darkSavedLevel", DarkSavedLevel, "The app's own note while the screen is dark: the brightness to go back to. -1 = none. Leave it alone.");
            yield return SettingsEntry.Of("darkSeenAt", DarkSeenAt, "The app's own note: when the screen was last known to be dark. Leave it alone.");
            yield return SettingsEntry.Of("streamDeckLight", DeckLight, "The light of a Stream Deck's own screens (0.02 .. 1). -1 = never set here: the app then leaves it alone.");
            yield return SettingsEntry.Of("streamDeckDarkWithScreen", DeckDarkWithScreen, "Screen off takes the Stream Deck dark too, and brings it back with the screen.");
            yield return SettingsEntry.Of("lidAlsoAwakeWith", LidAlsoWith, "Other screens that keep the laptop awake with the lid closed: id and name, e.g. ACR100D:Predator, DEL41A8:Dell (the id is the seven letters after DISPLAY\\ in Device Manager, Details, Hardware Ids).");
            yield return SettingsEntry.Of("startWithWindows", StartWithWindows, "Start when you sign in to Windows.");

            yield return SettingsEntry.Section("light sensor (Auto)");
            yield return SettingsEntry.Of("curve", Curve.ToString(), "Slider feel: Gamma (perceptual), Linear, or Logarithmic.");
            yield return SettingsEntry.Of("gamma", Gamma, "Exponent for the Gamma curve. Higher = finer control when dim.");

            yield return SettingsEntry.Of("adaptiveCurve", AdaptiveCurveSpec, "lux:nits anchor points, interpolated in log space.");
            yield return SettingsEntry.Of("offsetEv", OffsetEv, "Learned preference in stops. +1 = twice the curve's suggestion.");
            yield return SettingsEntry.Of("offsetLimitEv", OffsetLimitEv, "How far your preference may pull the curve.");
            yield return SettingsEntry.Of("minNits", MinNits, "Never go dimmer than this in adaptive mode.");
            yield return SettingsEntry.Of("maxNits", MaxNits, "Never go brighter than this in adaptive mode.");
            yield return SettingsEntry.Of("riseSeconds", RiseSeconds, "Response time when the room brightens.");
            yield return SettingsEntry.Of("fallSeconds", FallSeconds, "Response time when the room darkens. Slower than brightening.");
            yield return SettingsEntry.Of("deadband", RelativeDeadband, "Ignore target changes smaller than this fraction.");
            yield return SettingsEntry.Of("minNitsStep", MinimumNitsStep, "Ignore target changes smaller than this many nits.");
            yield return SettingsEntry.Of("adaptiveFadeMs", AdaptiveFadeMilliseconds, "Hardware ramp time for adaptive corrections.");
            yield return SettingsEntry.Of("pauseAfterUserSeconds", PauseAfterUserSeconds, "Quiet period after you adjust brightness yourself.");
            yield return SettingsEntry.Of("sampleIntervalMs", SampleIntervalMilliseconds, "How often the sensor is read.");

            yield return SettingsEntry.Section("manual control");
            yield return SettingsEntry.Of("stepPercent", StepPercent, "Step size for hotkeys and the scroll wheel.");
            yield return SettingsEntry.Of("manualFadeMs", ManualFadeMilliseconds, "Ramp time while dragging the slider (0 = instant).");
            yield return SettingsEntry.Of("hotkeyFadeMs", HotkeyFadeMilliseconds, "Ramp time for a hotkey step.");

            yield return SettingsEntry.Section("hotkeys");
            yield return SettingsEntry.Of("hotkeyBrighter", HotkeyBrighter, "Blank to disable.");
            yield return SettingsEntry.Of("hotkeyDimmer", HotkeyDimmer, "Blank to disable.");
            yield return SettingsEntry.Of("hotkeyToggleAdaptive", HotkeyToggleAdaptive, "Blank to disable.");
            yield return SettingsEntry.Of("hotkeyShowPanel", HotkeyShowPanel, "Blank to disable.");

            yield return SettingsEntry.Section("appearance");
            yield return SettingsEntry.Of("flyoutAnchor", Anchor.ToString(), "TrayIcon, Cursor, BottomLeft, or BottomRight.");
            yield return SettingsEntry.Of("accent", Accent, "'auto' follows the Windows accent colour, or set #RRGGBB.");

            yield break;
        }
    }
}
