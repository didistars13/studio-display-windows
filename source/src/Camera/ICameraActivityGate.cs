namespace Gaffer.Camera
{
    /// <summary>
    /// Decides whether Gaffer may open the camera for face detection.
    ///
    /// Reading frames turns the camera on and lights its indicator, so face-following waits until
    /// another application already has a camera open and stops as soon as that ends. Gaffer never
    /// brings the camera up on its own.
    /// </summary>
    public interface ICameraActivityGate
    {
        /// <summary>True when an application other than Gaffer currently has a camera open.</summary>
        bool IsCameraInUseByAnotherApp { get; }
    }

    /// <summary>Permits tracking unconditionally. Used in tests, where no real camera is involved.</summary>
    public sealed class AlwaysActiveCameraGate : ICameraActivityGate
    {
        public bool IsCameraInUseByAnotherApp { get { return true; } }
    }
}
