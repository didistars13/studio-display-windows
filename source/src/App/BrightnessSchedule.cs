using System;
using System.Globalization;

namespace Gaffer.App
{
    /// <summary>How the screen's brightness is decided.</summary>
    public enum BrightnessMode
    {
        /// <summary>Only the slider and the hotkeys change it.</summary>
        Manual,

        /// <summary>One level for the day, one for the night, by the clock.</summary>
        Schedule,

        /// <summary>The screen's own light sensor decides.</summary>
        Auto
    }

    /// <summary>
    /// Brightness by the clock: a day level from one time, a night level from another, with a slow
    /// glide from one to the other so the change is never seen as a jump.
    ///
    /// Pure arithmetic on a time of day, so it can be checked without a screen or a clock.
    /// </summary>
    public sealed class BrightnessSchedule
    {
        public BrightnessSchedule()
        {
            DayStart = new TimeSpan(7, 0, 0);
            NightStart = new TimeSpan(21, 0, 0);
            DayLevel = 0.60;
            NightLevel = 0.35;
            FadeMinutes = 20;
        }

        public TimeSpan DayStart { get; set; }
        public TimeSpan NightStart { get; set; }

        /// <summary>Slider position for the day, 0..1.</summary>
        public double DayLevel { get; set; }

        /// <summary>Slider position for the night, 0..1.</summary>
        public double NightLevel { get; set; }

        /// <summary>How long the glide from one level to the other takes.</summary>
        public double FadeMinutes { get; set; }

        /// <summary>The slider position the clock asks for at this moment.</summary>
        public double LevelAt(DateTime now)
        {
            TimeSpan time = now.TimeOfDay;
            bool day = IsBetween(time, DayStart, NightStart);
            TimeSpan since = Since(time, day ? DayStart : NightStart);
            double from = day ? NightLevel : DayLevel;
            double to = day ? DayLevel : NightLevel;

            if (DayStart == NightStart)
                return Clamp(DayLevel);
            if (FadeMinutes <= 0 || since.TotalMinutes >= FadeMinutes)
                return Clamp(to);
            return Clamp(from + (to - from) * (since.TotalMinutes / FadeMinutes));
        }

        public bool IsDay(DateTime now)
        {
            return DayStart == NightStart || IsBetween(now.TimeOfDay, DayStart, NightStart);
        }

        /// <summary>The next moment the clock switches from day to night or back.</summary>
        public DateTime NextSwitch(DateTime now)
        {
            DateTime day = Next(now, DayStart);
            DateTime night = Next(now, NightStart);
            return day < night ? day : night;
        }

        public string Describe()
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0}% from {1}, {2:0}% from {3}",
                DayLevel * 100, FormatTime(DayStart), NightLevel * 100, FormatTime(NightStart));
        }

        public static string FormatTime(TimeSpan time)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", time.Hours, time.Minutes);
        }

        /// <summary>Reads "7", "07:30" or "7.30" as a time of day.</summary>
        public static bool TryParseTime(string text, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            if (string.IsNullOrEmpty(text))
                return false;

            string[] parts = text.Trim().Split(':', '.', 'h', 'H');
            int hours, minutes = 0;
            if (parts.Length == 0 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out hours))
                return false;
            if (parts.Length > 1 && parts[1].Length > 0
                && !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes))
                return false;
            if (hours < 0 || hours > 23 || minutes < 0 || minutes > 59)
                return false;

            time = new TimeSpan(hours, minutes, 0);
            return true;
        }

        private static DateTime Next(DateTime now, TimeSpan timeOfDay)
        {
            DateTime candidate = now.Date + timeOfDay;
            return candidate > now ? candidate : candidate.AddDays(1);
        }

        private static bool IsBetween(TimeSpan time, TimeSpan start, TimeSpan end)
        {
            return start <= end
                ? time >= start && time < end
                : time >= start || time < end;      // the span crosses midnight
        }

        private static TimeSpan Since(TimeSpan time, TimeSpan start)
        {
            TimeSpan span = time - start;
            return span < TimeSpan.Zero ? span + TimeSpan.FromDays(1) : span;
        }

        private static double Clamp(double level)
        {
            return level < 0 ? 0 : (level > 1 ? 1 : level);
        }
    }
}
