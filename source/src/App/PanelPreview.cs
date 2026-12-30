using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gaffer.Settings;

namespace Gaffer.App
{
    /// <summary>
    /// Renders the panel and the settings window to a PNG, entirely offscreen.
    ///
    /// A development aid: reviewing the UI by screenshotting the desktop captures whatever else is
    /// on screen, including a live video call. Rendering the visual tree in isolation shows the UI
    /// and nothing else.
    /// </summary>
    public static class PanelPreview
    {
        private const double Scale = 2.0;
        private const double WellPadding = 24;

        public static void RenderToFile(string path)
        {
            Render(BuildSheet(), path);
        }

        /// <summary>One panel per theme, side by side.</summary>
        public static void RenderHeroToFile(string path)
        {
            var columns = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (bool dark in new[] { true, false })
            {
                Theme theme = Theme.ForMode(dark);
                columns.Children.Add(new Border
                {
                    Background = new SolidColorBrush(dark
                        ? Color.FromRgb(0x1B, 0x1B, 0x1B)
                        : Color.FromRgb(0xE8, 0xE8, 0xE8)),
                    Padding = new Thickness(WellPadding),
                    Child = Variant(theme, panel =>
                    {
                        panel.SetDevice("Studio Display", true);
                        panel.SetBrightness(0.48, 142, false);
                        panel.SetMode(BrightnessMode.Auto, true, true, 120, 148, false, "60% from 07:00, 35% from 21:00", false);
                        panel.SetLid(true, "Studio Display connected", "Stays awake", true, false);
                        panel.SetCamera(true, true, "Following you, zoom 1.8x", 1.5);
                        panel.SetBlur(true, true, "On: you stay sharp, the room is soft", 0.55);
                        panel.SetMicrophone(true, true, "Calls use the screen's microphone");
                    })
                });
            }
            Render(columns, path);
        }

        /// <summary>
        /// Renders the settings window's content the same way, for reviewing its layout.
        /// "file.png#Camera" draws the page with that title instead of the first one.
        /// </summary>
        public static void RenderSettingsToFile(string path)
        {
            string page = null;
            int mark = path.LastIndexOf('#');
            if (mark > 0)
            {
                page = path.Substring(mark + 1);
                path = path.Substring(0, mark);
            }

            var columns = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (bool dark in new[] { true, false })
            {
                Theme theme = Theme.ForMode(dark);
                var settings = new AppSettings();
                var window = new SettingsWindow(theme, SettingsCatalogue.Build(settings, new SettingsCommands
                {
                    OpenSettingsFile = () => { },
                    ForgetLearnedPreference = () => { },
                    ForgetCameraCalibration = () => { },
                    RestoreDefaults = () => { }
                }));

                if (page != null)
                    window.ShowPage(page);
                var content = (FrameworkElement)window.Content;
                window.Content = null;   // a visual can only have one parent

                columns.Children.Add(new Border
                {
                    Width = 720,
                    Height = page != null ? 900 : 560,
                    Background = new SolidColorBrush(theme.SurfaceOpaque),
                    Child = content
                });
            }
            Render(columns, path);
        }

        private static void Render(FrameworkElement sheet, string path)
        {

            sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            sheet.Arrange(new Rect(new Point(0, 0), sheet.DesiredSize));
            sheet.UpdateLayout();
            SettleAnimations(sheet);
            sheet.UpdateLayout();

            var target = new RenderTargetBitmap(
                (int)Math.Ceiling(sheet.ActualWidth * Scale),
                (int)Math.Ceiling(sheet.ActualHeight * Scale),
                96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            target.Render(sheet);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using (FileStream stream = File.Create(path))
                encoder.Save(stream);
        }

        /// <summary>Both themes, and the states worth eyeballing, side by side.</summary>
        private static FrameworkElement BuildSheet()
        {
            var columns = new StackPanel { Orientation = Orientation.Horizontal };

            columns.Children.Add(BuildWell(Theme.ForMode(true), Color.FromRgb(0x14, 0x14, 0x14)));
            columns.Children.Add(BuildWell(Theme.ForMode(false), Color.FromRgb(0xEC, 0xEC, 0xEC)));

            return columns;
        }

        private static FrameworkElement BuildWell(Theme theme, Color background)
        {
            var stack = new StackPanel();
            const string clock = "the day level now";

            // An ordinary evening: brightness by itself, a call running.
            stack.Children.Add(Variant(theme, panel =>
            {
                panel.SetDevice("Studio Display", true);
                panel.SetBrightness(0.40, 82, false);
                panel.SetMode(BrightnessMode.Auto, true, true, 40, 82, false, clock, false);
                panel.SetLid(true, "Studio Display connected", "Stays awake", true, false);
                panel.SetCamera(true, true, "Following you, zoom 1.8x", 1.5);
                panel.SetBlur(true, true, "On: you stay sharp, the room is soft", 0.55);
                panel.SetMicrophone(true, true, "Calls use the screen's microphone");
            }));

            // By the clock, no call.
            stack.Children.Add(Variant(theme, panel =>
            {
                panel.SetDevice("Studio Display", true);
                panel.SetBrightness(0.60, 198, false);
                panel.SetMode(BrightnessMode.Schedule, true, true, 310, 0, false, clock, false);
                panel.SetSchedule(new TimeSpan(7, 0, 0), 0.60, new TimeSpan(21, 0, 0), 0.35);
                panel.SetLid(true, "Studio Display connected", "Stays awake", true, false);
                panel.SetCamera(true, true, "Ready: pick \"Studio Display (follows you)\"", 1.5);
                panel.SetBlur(true, false, "Off", 0.55);
                panel.SetMicrophone(true, true, "Calls use the screen's microphone");
            }));

            // By hand, everything else switched off.
            stack.Children.Add(Variant(theme, panel =>
            {
                panel.SetDevice("Studio Display", true);
                panel.SetBrightness(0.85, 421, false);
                panel.SetMode(BrightnessMode.Manual, true, true, 48.5, 0, false, clock, false);
                panel.SetLid(false, "Studio Display connected", "Goes to sleep", false, false);
                panel.SetCamera(false, true, "Off", 1.5);
                panel.SetBlur(false, false, "Off", 0.55);
                panel.SetMicrophone(false, true, "Off: Windows uses another microphone");
            }));

            // The screen is not plugged in.
            stack.Children.Add(Variant(theme, panel =>
            {
                panel.SetDevice(null, false);
                panel.SetBrightness(0, 0, false);
                panel.SetMode(BrightnessMode.Manual, false, true, 0, 0, false, clock, false);
                panel.SetLid(true, "No supported display connected", "Goes to sleep", false, false);
                panel.SetCamera(true, true, "Ready: pick \"Studio Display (follows you)\"", 1.5);
                panel.SetBlur(true, false, "Off", 0.55);
                panel.SetMicrophone(true, false, "The screen's microphone is not connected");
            }));

            return new Border
            {
                Background = new SolidColorBrush(background),
                Padding = new Thickness(WellPadding),
                Child = stack
            };
        }

        /// <summary>
        /// Jumps every switch to its final position. Offscreen there is no render loop to advance an
        /// animation, so a switch turned on would otherwise be photographed mid-travel and read as off.
        /// </summary>
        private static void SettleAnimations(DependencyObject root)
        {
            var toggle = root as ToggleSwitch;
            if (toggle != null)
                toggle.InitialiseState(toggle.IsOn);

            int children = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < children; i++)
                SettleAnimations(VisualTreeHelper.GetChild(root, i));
        }

        private static FrameworkElement Variant(Theme theme, Action<MainPanel> configure)
        {
            var panel = new MainPanel(theme, 5) { Margin = new Thickness(0, 0, 0, WellPadding) };
            configure(panel);
            return panel;
        }
    }
}
