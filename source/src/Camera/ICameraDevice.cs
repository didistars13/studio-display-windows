using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// A camera whose controls can be inspected and set. Behind an interface so the framing and
    /// tone logic can be tested against a fake device instead of whatever webcam happens to be
    /// plugged in - cameras vary far more than displays do.
    /// </summary>
    public interface ICameraDevice
    {
        string Name { get; }

        /// <summary>Stable per-device identity, used to remember settings across reconnects.</summary>
        string Id { get; }

        bool IsAvailable { get; }

        /// <summary>Controls this camera actually implements. Empty for a camera exposing none.</summary>
        IEnumerable<CameraControlRange> SupportedControls { get; }

        CameraControlRange FindControl(CameraProperty property);

        bool TryGet(CameraProperty property, out int value, out bool isAuto);

        bool TrySet(CameraProperty property, int value, bool auto);
    }
}
