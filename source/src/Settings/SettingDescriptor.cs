using System;
using System.Collections.Generic;

namespace Gaffer.Settings
{
    /// <summary>
    /// One editable setting, described rather than drawn.
    ///
    /// The settings window is a renderer over these: a descriptor knows its label, its help text
    /// and how to read and write the value, and nothing about WPF. That keeps what is configurable
    /// in one list, makes a new setting a line, and lets the bindings be tested without a window.
    /// </summary>
    public abstract class SettingDescriptor
    {
        protected SettingDescriptor(string label, string description)
        {
            if (string.IsNullOrEmpty(label)) throw new ArgumentException("label");
            Label = label;
            Description = description;
        }

        public string Label { get; private set; }

        /// <summary>One line explaining what the setting does. Shown under the label.</summary>
        public string Description { get; private set; }

        /// <summary>Optional gate; a setting whose precondition is unmet is shown disabled.</summary>
        public Func<bool> Available { get; set; }

        public bool IsAvailable
        {
            get { return Available == null || Available(); }
        }
    }

    public sealed class ToggleSetting : SettingDescriptor
    {
        public ToggleSetting(string label, string description, Func<bool> read, Action<bool> write)
            : base(label, description)
        {
            if (read == null) throw new ArgumentNullException("read");
            if (write == null) throw new ArgumentNullException("write");
            Read = read;
            Write = write;
        }

        public Func<bool> Read { get; private set; }
        public Action<bool> Write { get; private set; }
    }

    /// <summary>A bounded number. Bounds exist so the UI can offer a slider and refuse nonsense.</summary>
    public sealed class NumberSetting : SettingDescriptor
    {
        public NumberSetting(
            string label, string description,
            double minimum, double maximum, double step,
            Func<double> read, Action<double> write)
            : base(label, description)
        {
            if (read == null) throw new ArgumentNullException("read");
            if (write == null) throw new ArgumentNullException("write");
            if (maximum <= minimum) throw new ArgumentException("maximum must exceed minimum");

            Minimum = minimum;
            Maximum = maximum;
            Step = step > 0 ? step : (maximum - minimum) / 100.0;
            Read = read;
            Write = write;
            Format = "0.##";
        }

        public double Minimum { get; private set; }
        public double Maximum { get; private set; }
        public double Step { get; private set; }

        /// <summary>Numeric format for the readout, e.g. "0" for whole numbers.</summary>
        public string Format { get; set; }

        /// <summary>Suffix shown after the value, e.g. "nits" or "s".</summary>
        public string Unit { get; set; }

        public Func<double> Read { get; private set; }
        public Action<double> Write { get; private set; }

        public double Clamp(double value)
        {
            if (double.IsNaN(value)) return Minimum;
            if (value < Minimum) return Minimum;
            if (value > Maximum) return Maximum;
            return value;
        }

        /// <summary>Position of the current value in 0..1, for a slider.</summary>
        public double ToFraction(double value)
        {
            return (Clamp(value) - Minimum) / (Maximum - Minimum);
        }

        public double FromFraction(double fraction)
        {
            double raw = Minimum + (Maximum - Minimum) * fraction;
            if (Step <= 0)
                return Clamp(raw);
            return Clamp(Math.Round(raw / Step) * Step);
        }
    }

    public sealed class SettingChoice
    {
        public SettingChoice(string value, string label)
        {
            Value = value;
            Label = label;
        }

        public string Value { get; private set; }
        public string Label { get; private set; }
    }

    public sealed class ChoiceSetting : SettingDescriptor
    {
        public ChoiceSetting(
            string label, string description,
            IList<SettingChoice> choices,
            Func<string> read, Action<string> write)
            : base(label, description)
        {
            if (choices == null || choices.Count < 2) throw new ArgumentException("choices");
            if (read == null) throw new ArgumentNullException("read");
            if (write == null) throw new ArgumentNullException("write");

            Choices = choices;
            Read = read;
            Write = write;
        }

        public IList<SettingChoice> Choices { get; private set; }
        public Func<string> Read { get; private set; }
        public Action<string> Write { get; private set; }
    }

    public sealed class TextSetting : SettingDescriptor
    {
        public TextSetting(string label, string description, Func<string> read, Action<string> write)
            : base(label, description)
        {
            if (read == null) throw new ArgumentNullException("read");
            if (write == null) throw new ArgumentNullException("write");
            Read = read;
            Write = write;
        }

        public Func<string> Read { get; private set; }
        public Action<string> Write { get; private set; }
        public string Placeholder { get; set; }

        /// <summary>Optional validator; the UI marks invalid input rather than storing it.</summary>
        public Func<string, bool> IsValid { get; set; }

        public bool Accepts(string value)
        {
            return IsValid == null || IsValid(value);
        }
    }

    /// <summary>A key gesture, captured by pressing it rather than typed.</summary>
    public sealed class HotkeySetting : SettingDescriptor
    {
        public HotkeySetting(string label, string description, Func<string> read, Action<string> write)
            : base(label, description)
        {
            if (read == null) throw new ArgumentNullException("read");
            if (write == null) throw new ArgumentNullException("write");
            Read = read;
            Write = write;
        }

        public Func<string> Read { get; private set; }
        public Action<string> Write { get; private set; }
    }

    /// <summary>A button. For the things that are done rather than set.</summary>
    public sealed class ActionSetting : SettingDescriptor
    {
        public ActionSetting(string label, string description, string buttonText, Action invoke)
            : base(label, description)
        {
            if (invoke == null) throw new ArgumentNullException("invoke");
            ButtonText = buttonText;
            Invoke = invoke;
        }

        public string ButtonText { get; private set; }
        public Action Invoke { get; private set; }
    }

    /// <summary>A titled run of related settings.</summary>
    public sealed class SettingGroup
    {
        public SettingGroup(string title, params SettingDescriptor[] settings)
        {
            if (settings == null || settings.Length == 0) throw new ArgumentException("settings");
            Title = title;
            Settings = settings;
        }

        public string Title { get; private set; }
        public IList<SettingDescriptor> Settings { get; private set; }
    }

    /// <summary>One entry in the window's sidebar.</summary>
    public sealed class SettingPage
    {
        public SettingPage(string title, string summary, params SettingGroup[] groups)
        {
            if (groups == null || groups.Length == 0) throw new ArgumentException("groups");
            Title = title;
            Summary = summary;
            Groups = groups;
        }

        public string Title { get; private set; }
        public string Summary { get; private set; }
        public IList<SettingGroup> Groups { get; private set; }
    }
}
