namespace Gaffer.Camera
{
    /// <summary>
    /// Supplies the latest face sighting. Behind an interface so the auto-framing control law can
    /// be driven from scripted sightings in tests rather than from a real camera and a real face.
    /// </summary>
    public interface IFaceSource
    {
        bool IsRunning { get; }

        /// <summary>Most recent sighting, or <see cref="FaceObservation.None"/> if nothing has been seen.</summary>
        FaceObservation Latest { get; }

        /// <summary>Human-readable state for the UI: what it is doing, or why it cannot.</summary>
        string Status { get; }

        /// <summary>Frames examined since starting - the honest signal that capture is actually working.</summary>
        int FramesProcessed { get; }

        void Start(string cameraId);

        void Stop();
    }
}
