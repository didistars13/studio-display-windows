using Gaffer.Hid;

namespace Gaffer.Brightness
{
    /// <summary>
    /// Abstraction over "a display whose luminance can be read and written". The UI and the
    /// adaptive engine depend only on this, so both are testable with a fake.
    /// </summary>
    public interface IBrightnessController
    {
        bool IsConnected { get; }

        /// <summary>Human-readable device name, e.g. "Studio Display".</summary>
        string DeviceName { get; }

        /// <summary>Descriptor-provided luminance field; null when no display is attached.</summary>
        HidValueField LuminanceField { get; }

        /// <summary>True when the display can ramp brightness in hardware.</summary>
        bool SupportsHardwareFade { get; }

        bool TryReadRaw(out uint raw);

        bool TryWriteRaw(uint raw, int fadeMilliseconds);
    }
}
