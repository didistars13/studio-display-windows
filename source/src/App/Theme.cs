using System;
using Microsoft.Win32;
using System.Windows.Media;

namespace Gaffer.App
{
    /// <summary>
    /// Colours taken from the user's Windows personalisation so the panel belongs on their desktop
    /// rather than announcing itself. Read on demand - the app re-reads on theme change.
    /// </summary>
    public sealed class Theme
    {
        private Theme() { }

        /// <summary>Minimum accent luminance in dark mode, and maximum in light mode.</summary>
        private const double DarkAccentFloor = 0.50;
        private const double LightAccentCeiling = 0.45;

        public bool IsDark { get; private set; }
        public Color Surface { get; private set; }
        public Color SurfaceOpaque { get; private set; }
        public Color Foreground { get; private set; }
        public Color Muted { get; private set; }
        public Color Border { get; private set; }
        public Color TrackBackground { get; private set; }

        /// <summary>The user's accent, nudged until it is legible against this theme's surfaces.</summary>
        public Color Accent { get; private set; }

        /// <summary>Colour for anything drawn on top of <see cref="Accent"/>, such as a toggle knob.</summary>
        public Color AccentForeground { get; private set; }

        /// <summary>The soft tint of a card whose switch is on, and of one whose switch is off.</summary>
        public Color CardOn { get; private set; }
        public Color CardOff { get; private set; }

        public static Theme Current()
        {
            return Current(null);
        }

        /// <summary><paramref name="accentOverride"/> is a #RRGGBB string, or null/"auto" to follow Windows.</summary>
        public static Theme Current(string accentOverride)
        {
            return ForMode(!ReadAppsUseLightTheme(), accentOverride);
        }

        /// <summary>Builds a palette for an explicit mode - used by the panel preview renderer.</summary>
        public static Theme ForMode(bool dark)
        {
            return ForMode(dark, null);
        }

        /// <summary>
        /// Studio Lid's own colours: a dark grey (or near white) panel, and one light blue for
        /// everything that is switched on. An accent written into the settings still wins.
        /// </summary>
        public static Theme ForMode(bool dark, string accentOverride)
        {
            Color accent = ParseAccent(accentOverride)
                           ?? (dark ? Color.FromRgb(122, 212, 255) : Color.FromRgb(0, 98, 156));

            var theme = new Theme { IsDark = dark, Accent = accent };
            Color surface = dark ? Color.FromRgb(35, 36, 39) : Color.FromRgb(249, 249, 250);
            Color foreground = dark ? Color.FromRgb(245, 246, 248) : Color.FromRgb(28, 30, 34);

            theme.Surface = surface;
            theme.SurfaceOpaque = surface;
            theme.Foreground = foreground;
            theme.Muted = dark ? Color.FromRgb(189, 194, 203) : Color.FromRgb(81, 88, 96);
            theme.Border = Color.FromArgb(38, foreground.R, foreground.G, foreground.B);
            theme.TrackBackground = Color.FromArgb(46, foreground.R, foreground.G, foreground.B);
            theme.AccentForeground = RelativeLuminance(accent) > 0.5 ? Color.FromRgb(28, 30, 34) : Colors.White;
            theme.CardOn = Color.FromArgb(24, accent.R, accent.G, accent.B);
            theme.CardOff = Color.FromArgb(24, foreground.R, foreground.G, foreground.B);
            return theme;
        }

        /// <summary>Reads a "#RRGGBB" override, returning null for absent, "auto" or malformed values.</summary>
        internal static Color? ParseAccent(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;

            string trimmed = text.Trim();
            if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
                return null;

            trimmed = trimmed.TrimStart('#');
            if (trimmed.Length != 6)
                return null;

            int packed;
            if (!int.TryParse(trimmed, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out packed))
                return null;

            return Color.FromRgb((byte)((packed >> 16) & 0xFF), (byte)((packed >> 8) & 0xFF), (byte)(packed & 0xFF));
        }

        private static bool ReadAppsUseLightTheme()
        {
            object value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return !(value is int) || (int)value != 0;
        }

        private static Color ReadAccentColor(bool dark)
        {
            object value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
            if (value is int)
            {
                // Stored as 0xAABBGGRR.
                uint packed = unchecked((uint)(int)value);
                return Color.FromRgb((byte)(packed & 0xFF), (byte)((packed >> 8) & 0xFF), (byte)((packed >> 16) & 0xFF));
            }
            return dark ? Color.FromRgb(0x4C, 0xC2, 0xFF) : Color.FromRgb(0x00, 0x67, 0xC0);
        }

        /// <summary>
        /// Walks the accent toward the light or dark end until it separates from the surfaces it is
        /// drawn against. Windows lets the accent be any colour, including a grey that would leave
        /// a filled slider indistinguishable from its empty track; hue is preserved, only lightness
        /// moves.
        /// </summary>
        private static Color EnsureLegible(Color color, bool dark)
        {
            const double stepSize = 0.06;
            const int maximumSteps = 20;

            Color adjusted = color;
            for (int step = 0; step < maximumSteps; step++)
            {
                double luminance = RelativeLuminance(adjusted);
                if (dark && luminance < DarkAccentFloor)
                    adjusted = Lighten(adjusted, stepSize);
                else if (!dark && luminance > LightAccentCeiling)
                    adjusted = Lighten(adjusted, -stepSize);
                else
                    break;
            }
            return adjusted;
        }

        private static double RelativeLuminance(Color color)
        {
            return (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
        }

        private static Color Lighten(Color color, double amount)
        {
            if (amount >= 0)
            {
                return Color.FromRgb(
                    (byte)(color.R + (255 - color.R) * amount),
                    (byte)(color.G + (255 - color.G) * amount),
                    (byte)(color.B + (255 - color.B) * amount));
            }
            double factor = 1 + amount;
            return Color.FromRgb((byte)(color.R * factor), (byte)(color.G * factor), (byte)(color.B * factor));
        }
    }
}
