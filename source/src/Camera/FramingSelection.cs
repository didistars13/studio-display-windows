using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gaffer.Camera
{
    /// <summary>
    /// A remembered framing: raw control values keyed by property. Pure and serialisable, so a
    /// framing can be persisted per camera and re-applied when the device reappears.
    /// </summary>
    public sealed class FramingSelection
    {
        private readonly Dictionary<CameraProperty, int> _values = new Dictionary<CameraProperty, int>();

        public FramingSelection()
        {
        }

        public FramingSelection(IEnumerable<KeyValuePair<CameraProperty, int>> values)
        {
            foreach (KeyValuePair<CameraProperty, int> pair in values)
                _values[pair.Key] = pair.Value;
        }

        public int Count { get { return _values.Count; } }

        public bool IsEmpty { get { return _values.Count == 0; } }

        public IEnumerable<KeyValuePair<CameraProperty, int>> Values { get { return _values; } }

        public bool TryGet(CameraProperty property, out int value)
        {
            return _values.TryGetValue(property, out value);
        }

        public void Set(CameraProperty property, int value)
        {
            _values[property] = value;
        }

        /// <summary>Serialises as "zoom:100,tilt:0" - short enough to live in the settings file.</summary>
        public string Format()
        {
            var text = new StringBuilder();
            foreach (CameraProperty property in CameraProperties.Framing)
            {
                int value;
                if (!_values.TryGetValue(property, out value))
                    continue;
                if (text.Length > 0)
                    text.Append(',');
                text.Append(property.ToString().ToLowerInvariant());
                text.Append(':');
                text.Append(value.ToString(CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        public static FramingSelection Parse(string specification)
        {
            var selection = new FramingSelection();
            if (string.IsNullOrEmpty(specification))
                return selection;

            foreach (string pair in specification.Split(','))
            {
                string[] parts = pair.Split(':');
                if (parts.Length != 2)
                    continue;

                CameraProperty property;
                int value;
                if (!CameraProperties.TryParse(parts[0], out property))
                    continue;
                if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    continue;
                selection.Set(property, value);
            }
            return selection;
        }
    }
}
