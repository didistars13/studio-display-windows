using System.Collections.Generic;

namespace Gaffer.Camera
{
    public enum FramingPreset
    {
        /// <summary>Widest field of view the sensor offers, centred.</summary>
        FullWide,

        /// <summary>Keep the current zoom, but centre pan, tilt and roll.</summary>
        Centre,

        /// <summary>Every control back to the value the camera reports as its default.</summary>
        FactoryDefault
    }

    /// <summary>
    /// Turns a preset into concrete control values for whatever framing controls a camera happens
    /// to expose.
    ///
    /// Pure: given the same ranges and current values it always produces the same answer, so the
    /// awkward cases - a camera with tilt but no pan, an asymmetric range - are testable.
    /// </summary>
    public static class CameraFramingPresets
    {
        public static IDictionary<CameraProperty, int> Resolve(
            FramingPreset preset,
            IEnumerable<CameraControlRange> ranges,
            IDictionary<CameraProperty, int> current)
        {
            var targets = new Dictionary<CameraProperty, int>();

            foreach (CameraControlRange range in ranges)
            {
                if (!IsFraming(range.Property))
                    continue;

                switch (preset)
                {
                    case FramingPreset.FullWide:
                        // Zoom all the way out; a digital pan or tilt has nothing to move within at
                        // the widest setting, so those go to the middle of their travel.
                        targets[range.Property] = range.Property == CameraProperty.Zoom
                            ? range.Minimum
                            : Midpoint(range);
                        break;

                    case FramingPreset.Centre:
                        if (range.Property == CameraProperty.Zoom)
                        {
                            int zoom;
                            if (current != null && current.TryGetValue(CameraProperty.Zoom, out zoom))
                                targets[range.Property] = range.Clamp(zoom);
                        }
                        else
                        {
                            targets[range.Property] = Midpoint(range);
                        }
                        break;

                    default:
                        targets[range.Property] = range.Clamp(range.Default);
                        break;
                }
            }

            return targets;
        }

        public static bool IsFraming(CameraProperty property)
        {
            foreach (CameraProperty framing in CameraProperties.Framing)
            {
                if (framing == property)
                    return true;
            }
            return false;
        }

        /// <summary>Centre of the control's travel, which is where a symmetric pan or tilt reads as "straight ahead".</summary>
        private static int Midpoint(CameraControlRange range)
        {
            return range.Quantise(range.Minimum + range.Span / 2);
        }
    }
}
