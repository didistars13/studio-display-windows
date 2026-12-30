using System;
using System.Globalization;
using Gaffer.Ambient;
using Gaffer.Brightness;
using Gaffer.Camera;
using Gaffer.Hid;

namespace Gaffer.App
{
    /// <summary>
    /// One-shot command handling, so the same install scriptable from a terminal or a shortcut.
    /// Returns false when there is nothing to do, which is the signal to start the tray app.
    /// </summary>
    public static class CommandLine
    {
        public static bool TryExecute(string[] args, out int exitCode)
        {
            exitCode = 0;
            if (args == null || args.Length == 0)
                return false;

            string command = args[0].TrimStart('-', '/').ToLowerInvariant();
            string argument = args.Length > 1 ? args[1] : null;

            switch (command)
            {
                case "help":
                case "h":
                case "?":
                    PrintUsage();
                    return true;

                case "get":
                    exitCode = WithService(service => PrintCurrent(service));
                    return true;

                case "set":
                    exitCode = WithService(service => SetPercent(service, argument));
                    return true;

                case "up":
                    exitCode = WithService(service => StepBy(service, argument, 1));
                    return true;

                case "down":
                    exitCode = WithService(service => StepBy(service, argument, -1));
                    return true;

                case "nits":
                    exitCode = WithService(service => SetNits(service, argument));
                    return true;

                case "lux":
                    exitCode = PrintLux();
                    return true;

                case "info":
                    exitCode = WithService(service => PrintInfo(service));
                    return true;

                case "list":
                    exitCode = ListDevices();
                    return true;

                case "render":
                    exitCode = RenderPreview(argument);
                    return true;

                case "render-hero":
                    exitCode = RenderHero(argument);
                    return true;

                case "render-settings":
                    exitCode = RenderSettingsPreview(argument);
                    return true;

                case "icon":
                    exitCode = WriteIcon(argument);
                    return true;

                case "autostart":
                    exitCode = ConfigureAutoStart(argument);
                    return true;

                case "quit":
                    // "quit dark": for putting a new version in while the screen is dark at night.
                    // The screen stays dark through it; a plain quit lights it and puts the brightness back.
                    Console.WriteLine(GafferApplication.RequestQuit(argument == "dark") ? "asked the running app to quit" : "no running app found");
                    exitCode = 0;
                    return true;

                case "dark":
                    // The dark screen of the running app: dark, dark off.
                    if (argument == "off")
                        Console.WriteLine(GafferApplication.RequestWake() ? "asked the running app to light the screen again" : "no running app found");
                    else
                        Console.WriteLine(GafferApplication.RequestDark() ? "asked the running app to make the screen dark" : "no running app found");
                    exitCode = 0;
                    return true;

                case "preview":
                    Console.WriteLine(GafferApplication.RequestPreview() ? "asked the running app to show the camera" : "no running app found");
                    exitCode = 0;
                    return true;

                case "door":
                    // Our own camera in Windows' list of cameras: door, door on, door off.
                    if (argument == "on") CameraDoor.Register();
                    else if (argument == "off") CameraDoor.Unregister();
                    Console.WriteLine("our camera is " + (CameraDoor.IsRegistered ? "in Windows' list" : "not in Windows' list")
                        + " (" + CameraDoor.LibraryPath + ")");
                    exitCode = 0;
                    return true;

                case "lid":
                    Console.WriteLine("screen seen for the lid rule: " + new LidKeeper().Probe());
                    exitCode = 0;
                    return true;

                case "mic":
                    var microphone = new MicrophoneKeeper { Enabled = false };
                    microphone.Tick();
                    Console.WriteLine(microphone.Status);
                    exitCode = 0;
                    return true;

                case "clock":
                    var schedule = AppSettings.Load().ToSchedule();
                    Console.WriteLine(schedule.Describe());
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "now asks for {0:0}%, next switch {1:HH:mm}",
                        schedule.LevelAt(DateTime.Now) * 100, schedule.NextSwitch(DateTime.Now)));
                    exitCode = 0;
                    return true;

                case "cameras":
                    exitCode = ListCameras();
                    return true;

                case "framing":
                    exitCode = Framing(args);
                    return true;

                case "face":
                    exitCode = argument != null && argument.Trim().ToLowerInvariant() == "debug"
                        ? DiagnoseFaceCapture()
                        : CheckFaceDetection();
                    return true;

                default:
                    Console.Error.WriteLine("Unknown command: " + args[0]);
                    PrintUsage();
                    exitCode = 2;
                    return true;
            }
        }

        private static int WithService(Func<BrightnessService, int> action)
        {
            using (var controller = new VesaHidBrightnessController())
            {
                var settings = AppSettings.Load();
                var service = new BrightnessService(controller)
                {
                    Curve = settings.Curve,
                    Gamma = settings.Gamma
                };

                if (!service.Refresh())
                {
                    Console.Error.WriteLine("No display with HID brightness control was found.");
                    return 1;
                }
                return action(service);
            }
        }

        private static int PrintCurrent(BrightnessService service)
        {
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:0}% ({1:0} nits)",
                service.Level * 100, service.Nits));
            return 0;
        }

        private static int SetPercent(BrightnessService service, string argument)
        {
            double percent;
            if (!TryParsePercent(argument, out percent))
            {
                Console.Error.WriteLine("Expected a percentage, e.g. 'set 60'.");
                return 2;
            }

            if (!service.SetLevel(percent / 100.0, 200, BrightnessOrigin.User))
            {
                Console.Error.WriteLine("The display refused the brightness change.");
                return 1;
            }
            return PrintCurrent(service);
        }

        private static int StepBy(BrightnessService service, string argument, int direction)
        {
            double percent;
            if (!TryParsePercent(argument, out percent))
                percent = AppSettings.Load().StepPercent;

            if (!service.Step(direction * percent / 100.0, 200))
            {
                Console.Error.WriteLine("The display refused the brightness change.");
                return 1;
            }
            return PrintCurrent(service);
        }

        private static int SetNits(BrightnessService service, string argument)
        {
            double nits;
            if (!double.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out nits))
            {
                Console.Error.WriteLine("Expected a luminance in nits, e.g. 'nits 180'.");
                return 2;
            }

            if (!service.SetNits(nits, 200, BrightnessOrigin.User))
            {
                Console.Error.WriteLine("The display refused the brightness change.");
                return 1;
            }
            return PrintCurrent(service);
        }

        private static int PrintLux()
        {
            var sensor = new WinRtAmbientLightSensor();
            double lux = sensor.ReadLux();
            if (double.IsNaN(lux))
            {
                Console.Error.WriteLine("No ambient light sensor is available.");
                return 1;
            }
            Console.WriteLine(lux.ToString("0.0", CultureInfo.InvariantCulture) + " lux");
            return 0;
        }

        private static int PrintInfo(BrightnessService service)
        {
            var settings = AppSettings.Load();
            var curve = AdaptiveCurve.Parse(settings.AdaptiveCurveSpec);
            var sensor = new WinRtAmbientLightSensor();
            double lux = sensor.ReadLux();

            Console.WriteLine("display        : " + service.DeviceName);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "brightness     : {0:0}% ({1:0} nits)",
                service.Level * 100, service.Nits));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "range          : {0:0}-{1:0} nits",
                service.MinNits, service.MaxNits));
            Console.WriteLine("slider curve   : " + settings.Curve + " (gamma " +
                settings.Gamma.ToString("0.##", CultureInfo.InvariantCulture) + ")");
            Console.WriteLine("adaptive       : " + (settings.AdaptiveEnabled ? "on" : "off"));
            Console.WriteLine("learned offset : " + settings.OffsetEv.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " EV");

            if (double.IsNaN(lux))
            {
                Console.WriteLine("ambient        : no sensor");
            }
            else
            {
                double target = AdaptiveOffset.Apply(curve.NitsForLux(lux), settings.OffsetEv);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "ambient        : {0:0.0} lux -> {1:0} nits target", lux, target));
            }

            Console.WriteLine("settings file  : " + AppPaths.SettingsFilePath);
            return 0;
        }

        private static int ListDevices()
        {
            int found = 0;
            foreach (BrightnessDeviceMatch match in BrightnessDeviceLocator.FindAll())
            {
                found++;
                string name = DisplayNameResolver.Resolve(match.VendorId, match.ProductId, match.ProductName);
                Console.WriteLine(string.Format("{0}  vid=0x{1:x4} pid=0x{2:x4}", name, match.VendorId, match.ProductId));

                using (HidFeatureDevice device = HidFeatureDevice.OpenForQuery(match.Path))
                {
                    if (device == null)
                        continue;
                    HidValueField field = device.FindFeatureField(VesaControls.VirtualControlsPage, VesaControls.BrightnessUsage);
                    if (field != null)
                    {
                        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  luminance {0:0}-{1:0} nits",
                            field.LogicalMin * field.UnitScale, field.LogicalMax * field.UnitScale));
                    }
                }
            }

            if (found == 0)
            {
                Console.Error.WriteLine("No display with HID brightness control was found.");
                return 1;
            }
            return 0;
        }

        /// <summary>Reports every camera and the controls it actually implements.</summary>
        private static int ListCameras()
        {
            using (var registry = new CameraRegistry())
            {
                int found = 0;
                foreach (ICameraDevice camera in registry.Cameras)
                {
                    found++;
                    Console.WriteLine(camera.Name);

                    bool any = false;
                    foreach (CameraControlRange range in camera.SupportedControls)
                    {
                        any = true;
                        int value;
                        bool isAuto;
                        camera.TryGet(range.Property, out value, out isAuto);
                        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "  {0,-22} {1}..{2} step {3} default {4} now {5}{6}",
                            CameraProperties.DisplayName(range.Property),
                            range.Minimum, range.Maximum, range.Step, range.Default, value,
                            range.SupportsAuto ? " (auto capable)" : string.Empty));
                    }
                    if (!any)
                        Console.WriteLine("  no adjustable controls");
                }

                if (found == 0)
                {
                    Console.Error.WriteLine("No cameras found.");
                    return 1;
                }
                return 0;
            }
        }

        /// <summary>Shows or changes the framing of the chosen camera, remembering the result.</summary>
        private static int Framing(string[] args)
        {
            var settings = AppSettings.Load();

            using (var registry = new CameraRegistry())
            {
                ICameraDevice camera = registry.ChooseForFraming(settings.FramingCameraName);
                if (camera == null)
                {
                    Console.Error.WriteLine("No camera with framing controls was found.");
                    return 1;
                }

                var keeper = new CameraFramingKeeper(() => camera);
                keeper.Desired = settings.FramingFor(camera.Name);

                if (args.Length < 2)
                    return PrintFraming(camera, keeper);

                string verb = args[1].Trim().ToLowerInvariant();
                FramingPreset preset;
                if (TryParsePreset(verb, out preset))
                {
                    keeper.ApplyPreset(preset);
                }
                else
                {
                    CameraProperty property;
                    int value;
                    if (!CameraProperties.TryParse(verb, out property) || !CameraFramingPresets.IsFraming(property))
                    {
                        Console.Error.WriteLine("Expected wide, centre, reset, or one of zoom/tilt/pan/roll.");
                        return 2;
                    }
                    if (args.Length < 3 || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    {
                        Console.Error.WriteLine("Expected a value, e.g. 'framing zoom 100'.");
                        return 2;
                    }
                    if (!keeper.SetSingle(property, value))
                    {
                        Console.Error.WriteLine("This camera does not support " + property + ".");
                        return 1;
                    }
                }

                settings.RememberFraming(camera.Name, keeper.ReadCurrentSelection());
                settings.Save();
                return PrintFraming(camera, keeper);
            }
        }

        /// <summary>
        /// Opens the camera read-only for a few seconds and reports whether frames and faces are
        /// coming through. Diagnostic only: it never moves the camera, and reports positions rather
        /// than anything about the picture.
        /// </summary>
        private static int CheckFaceDetection()
        {
            var settings = AppSettings.Load();

            using (var registry = new CameraRegistry())
            {
                ICameraDevice camera = registry.ChooseForFraming(settings.FramingCameraName);
                if (camera == null)
                {
                    Console.Error.WriteLine("No camera with framing controls was found.");
                    return 1;
                }

                Console.WriteLine("camera   : " + camera.Name);
                Console.WriteLine("opening the camera read-only for 6 seconds...");

                var source = new WinRtFaceSource();
                source.Start(camera.Id);

                for (int elapsed = 0; elapsed < 6000; elapsed += 500)
                {
                    System.Threading.Thread.Sleep(500);
                    FaceObservation observation = source.Latest;
                    if (observation.Found)
                    {
                        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "  face at {0:0.00},{1:0.00} of frame  size {2:0.00}x{3:0.00}  (offset {4:+0.00;-0.00}, {5:+0.00;-0.00})",
                            observation.CentreX, observation.CentreY, observation.Width, observation.Height,
                            observation.OffsetX, observation.OffsetY));
                    }
                }

                Console.WriteLine("status   : " + source.Status);
                Console.WriteLine("frames   : " + source.FramesProcessed);
                source.Stop();

                if (source.FramesProcessed == 0)
                {
                    Console.Error.WriteLine("No frames were received - auto-framing cannot work in this state.");
                    return 1;
                }
                return 0;
            }
        }

        /// <summary>Reports the anatomy of what the frame server actually delivers.</summary>
        private static int DiagnoseFaceCapture()
        {
            var settings = AppSettings.Load();
            using (var registry = new CameraRegistry())
            {
                ICameraDevice camera = registry.ChooseForFraming(settings.FramingCameraName);
                if (camera == null)
                {
                    Console.Error.WriteLine("No camera with framing controls was found.");
                    return 1;
                }
                Console.WriteLine("camera           : " + camera.Name);
                Console.WriteLine(FaceDiagnostics.Describe(camera.Id));
                return 0;
            }
        }

        private static bool TryParsePreset(string verb, out FramingPreset preset)
        {
            switch (verb)
            {
                case "wide":
                case "full":
                    preset = FramingPreset.FullWide;
                    return true;
                case "centre":
                case "center":
                    preset = FramingPreset.Centre;
                    return true;
                case "reset":
                case "default":
                    preset = FramingPreset.FactoryDefault;
                    return true;
                default:
                    preset = FramingPreset.Centre;
                    return false;
            }
        }

        private static int PrintFraming(ICameraDevice camera, CameraFramingKeeper keeper)
        {
            Console.WriteLine(camera.Name);
            foreach (CameraControlRange range in keeper.ReadRanges())
            {
                int value;
                bool isAuto;
                camera.TryGet(range.Property, out value, out isAuto);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-6} {1,6}   ({2}..{3}, default {4})",
                    range.Property, value, range.Minimum, range.Maximum, range.Default));
            }
            return 0;
        }

        /// <summary>Reports or sets start-at-login. Uses the per-user Run key, so no elevation.</summary>
        private static int ConfigureAutoStart(string argument)
        {
            if (string.IsNullOrEmpty(argument))
            {
                Console.WriteLine(AutoStart.IsEnabled ? "on" : "off");
                return 0;
            }

            string desired = argument.Trim().ToLowerInvariant();
            if (desired != "on" && desired != "off")
            {
                Console.Error.WriteLine("Expected 'autostart on' or 'autostart off'.");
                return 2;
            }

            AutoStart.Set(desired == "on");
            Console.WriteLine(AutoStart.IsEnabled ? "on" : "off");
            return 0;
        }

        /// <summary>Writes the .ico used by the Start menu shortcut.</summary>
        private static int WriteIcon(string path)
        {
            string target = string.IsNullOrEmpty(path)
                ? System.IO.Path.Combine(AppPaths.InstallDirectory, "StudioDisplay.ico")
                : path;
            try
            {
                IconFile.WriteAppIcon(target);
                Console.WriteLine(target);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Icon generation failed: " + error.Message);
                return 1;
            }
        }

        private static int RenderHero(string path)
        {
            return WritePreview(path, "gaffer-panel.png", PanelPreview.RenderHeroToFile);
        }

        private static int RenderSettingsPreview(string path)
        {
            return WritePreview(path, "gaffer-settings.png", PanelPreview.RenderSettingsToFile);
        }

        /// <summary>Development aid: writes a PNG of the panel in both themes and several states.</summary>
        private static int RenderPreview(string path)
        {
            return WritePreview(path, "gaffer-preview.png", PanelPreview.RenderToFile);
        }

        private static int WritePreview(string path, string defaultName, Action<string> render)
        {
            string target = string.IsNullOrEmpty(path)
                ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), defaultName)
                : path;
            try
            {
                render(target);
                Console.WriteLine(target);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Preview failed: " + error.Message);
                return 1;
            }
        }

        private static bool TryParsePercent(string text, out double percent)
        {
            percent = 0;
            if (string.IsNullOrEmpty(text))
                return false;
            return double.TryParse(text.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out percent);
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Studio Display - lid, brightness, camera and microphone for the Apple screen");
            Console.WriteLine();
            Console.WriteLine("  StudioDisplay.ps1                 start the tray app");
            Console.WriteLine("  StudioDisplay.ps1 get             print current brightness");
            Console.WriteLine("  StudioDisplay.ps1 set 60          set brightness to 60%");
            Console.WriteLine("  StudioDisplay.ps1 up [step]       raise brightness (default step from settings)");
            Console.WriteLine("  StudioDisplay.ps1 down [step]     lower brightness");
            Console.WriteLine("  StudioDisplay.ps1 nits 180        set an absolute luminance");
            Console.WriteLine("  StudioDisplay.ps1 lux             print the ambient light reading");
            Console.WriteLine("  StudioDisplay.ps1 info            show display, sensor and adaptive state");
            Console.WriteLine("  StudioDisplay.ps1 list            list displays that support HID brightness");
            Console.WriteLine("  StudioDisplay.ps1 autostart on    start with Windows (per-user, no admin)");
            Console.WriteLine("  StudioDisplay.ps1 cameras         list cameras and the controls they implement");
            Console.WriteLine("  StudioDisplay.ps1 framing         show the camera's pan/tilt/zoom");
            Console.WriteLine("  StudioDisplay.ps1 framing wide    widest field of view (also: centre, reset)");
            Console.WriteLine("  StudioDisplay.ps1 framing zoom 100");
        }
    }
}
