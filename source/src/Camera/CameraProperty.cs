using System;

namespace Gaffer.Camera
{
    /// <summary>Which DirectShow property set a control lives on.</summary>
    public enum CameraPropertySet
    {
        VideoProcAmp,
        CameraControl
    }

    /// <summary>
    /// A camera control, encoding its property set in the high byte and its DirectShow index in the
    /// low byte. Keeping both in one value means callers pass a single identifier around and the
    /// plumbing works out where to send it.
    /// </summary>
    public enum CameraProperty
    {
        Brightness = 0x0000,
        Contrast = 0x0001,
        Hue = 0x0002,
        Saturation = 0x0003,
        Sharpness = 0x0004,
        Gamma = 0x0005,
        ColorEnable = 0x0006,
        WhiteBalance = 0x0007,
        BacklightCompensation = 0x0008,
        Gain = 0x0009,

        Pan = 0x0100,
        Tilt = 0x0101,
        Roll = 0x0102,
        Zoom = 0x0103,
        Exposure = 0x0104,
        Iris = 0x0105,
        Focus = 0x0106
    }

    public static class CameraProperties
    {
        /// <summary>Framing controls, in the order they should be presented.</summary>
        public static readonly CameraProperty[] Framing =
        {
            CameraProperty.Zoom,
            CameraProperty.Tilt,
            CameraProperty.Pan,
            CameraProperty.Roll
        };

        /// <summary>Controls adaptive image tuning may drive, in the order they are applied.</summary>
        public static readonly CameraProperty[] ImageTone =
        {
            CameraProperty.Brightness,
            CameraProperty.Contrast,
            CameraProperty.BacklightCompensation
        };

        public static readonly CameraProperty[] All =
        {
            CameraProperty.Brightness, CameraProperty.Contrast, CameraProperty.Hue,
            CameraProperty.Saturation, CameraProperty.Sharpness, CameraProperty.Gamma,
            CameraProperty.ColorEnable, CameraProperty.WhiteBalance,
            CameraProperty.BacklightCompensation, CameraProperty.Gain,
            CameraProperty.Pan, CameraProperty.Tilt, CameraProperty.Roll, CameraProperty.Zoom,
            CameraProperty.Exposure, CameraProperty.Iris, CameraProperty.Focus
        };

        public static CameraPropertySet SetOf(CameraProperty property)
        {
            return ((int)property & 0x0100) != 0 ? CameraPropertySet.CameraControl : CameraPropertySet.VideoProcAmp;
        }

        public static int IndexOf(CameraProperty property)
        {
            return (int)property & 0xFF;
        }

        public static string DisplayName(CameraProperty property)
        {
            switch (property)
            {
                case CameraProperty.BacklightCompensation: return "Backlight compensation";
                case CameraProperty.WhiteBalance: return "White balance";
                case CameraProperty.ColorEnable: return "Colour";
                default: return property.ToString();
            }
        }

        public static bool TryParse(string text, out CameraProperty property)
        {
            property = CameraProperty.Brightness;
            if (string.IsNullOrEmpty(text))
                return false;
            try
            {
                property = (CameraProperty)Enum.Parse(typeof(CameraProperty), text.Trim(), true);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
