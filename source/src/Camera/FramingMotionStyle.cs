namespace Gaffer.Camera
{
    /// <summary>
    /// How the camera may move once it knows where the shot should be. Aiming is identical either
    /// way, so this changes how often the picture visibly changes, not how it is composed.
    /// </summary>
    public enum FramingMotionStyle
    {
        /// <summary>Answer movement as it happens. Closest framing at any instant.</summary>
        Continuous,

        /// <summary>
        /// Hold the shot still and move in occasional complete steps: looser framing moment to
        /// moment, much less visible motion.
        /// </summary>
        SettleAndHold
    }
}
