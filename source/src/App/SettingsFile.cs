using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Gaffer.App
{
    /// <summary>
    /// Minimal key=value file reader and writer with '#' comments.
    ///
    /// A commented flat file rather than JSON: these settings are meant to be hand-editable (curve
    /// anchors, hotkeys, time constants), and it needs no dependency.
    /// </summary>
    public sealed class SettingsFile
    {
        private readonly Dictionary<string, string> _values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static SettingsFile Read(string path)
        {
            var file = new SettingsFile();
            if (!File.Exists(path))
                return file;

            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    continue;

                int separator = line.IndexOf('=');
                if (separator <= 0)
                    continue;

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (key.Length > 0)
                    file._values[key] = value;
            }
            return file;
        }

        public static void Write(string path, IEnumerable<SettingsEntry> entries)
        {
            var text = new StringBuilder();
            text.AppendLine("# Studio Display settings. Edit freely - the app re-reads this file when it starts.");
            text.AppendLine();

            foreach (SettingsEntry entry in entries)
            {
                if (entry.IsSectionBreak)
                {
                    text.AppendLine();
                    text.AppendLine("# -- " + entry.Comment + " --");
                    continue;
                }
                if (!string.IsNullOrEmpty(entry.Comment))
                    text.AppendLine("# " + entry.Comment);
                text.AppendLine(entry.Key + " = " + entry.Value);
            }

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(path, text.ToString());
        }

        public string GetString(string key, string fallback)
        {
            string value;
            return _values.TryGetValue(key, out value) && value.Length > 0 ? value : fallback;
        }

        public bool GetBool(string key, bool fallback)
        {
            string value;
            if (!_values.TryGetValue(key, out value))
                return fallback;
            value = value.Trim().ToLowerInvariant();
            if (value == "true" || value == "yes" || value == "on" || value == "1") return true;
            if (value == "false" || value == "no" || value == "off" || value == "0") return false;
            return fallback;
        }

        public double GetDouble(string key, double fallback)
        {
            string value;
            double parsed;
            if (_values.TryGetValue(key, out value) &&
                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        public int GetInt(string key, int fallback)
        {
            string value;
            int parsed;
            if (_values.TryGetValue(key, out value) &&
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        /// <summary>Every entry whose key starts with the prefix, with the prefix stripped.</summary>
        public IEnumerable<KeyValuePair<string, string>> GetPrefixed(string prefix)
        {
            foreach (KeyValuePair<string, string> entry in _values)
            {
                if (entry.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && entry.Key.Length > prefix.Length)
                    yield return new KeyValuePair<string, string>(entry.Key.Substring(prefix.Length), entry.Value);
            }
        }

        public T GetEnum<T>(string key, T fallback) where T : struct
        {
            string value;
            if (!_values.TryGetValue(key, out value))
                return fallback;
            try
            {
                return (T)Enum.Parse(typeof(T), value, true);
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }

    public sealed class SettingsEntry
    {
        private SettingsEntry() { }

        public string Key { get; private set; }
        public string Value { get; private set; }
        public string Comment { get; private set; }
        public bool IsSectionBreak { get; private set; }

        public static SettingsEntry Of(string key, string value, string comment)
        {
            return new SettingsEntry { Key = key, Value = value, Comment = comment };
        }

        public static SettingsEntry Of(string key, double value, string comment)
        {
            return Of(key, value.ToString("0.####", CultureInfo.InvariantCulture), comment);
        }

        public static SettingsEntry Of(string key, int value, string comment)
        {
            return Of(key, value.ToString(CultureInfo.InvariantCulture), comment);
        }

        public static SettingsEntry Of(string key, bool value, string comment)
        {
            return Of(key, value ? "true" : "false", comment);
        }

        public static SettingsEntry Section(string title)
        {
            return new SettingsEntry { IsSectionBreak = true, Comment = title };
        }
    }
}
