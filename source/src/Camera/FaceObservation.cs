using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// Where a face is in the frame, in normalised 0..1 coordinates so it is independent of capture
    /// resolution. Immutable, and carries its own age so a stale sighting can be told from a fresh
    /// one.
    /// </summary>
    public sealed class FaceObservation
    {
        public static readonly FaceObservation None = new FaceObservation(false, 0, 0, 0, 0, DateTime.MinValue);

        public FaceObservation(bool found, double centreX, double centreY, double width, double height, DateTime timestampUtc)
        {
            Found = found;
            CentreX = centreX;
            CentreY = centreY;
            Width = width;
            Height = height;
            TimestampUtc = timestampUtc;
        }

        public bool Found { get; private set; }

        /// <summary>Face centre, 0..1 across the frame. 0.5 is dead centre.</summary>
        public double CentreX { get; private set; }
        public double CentreY { get; private set; }

        /// <summary>Face size as a fraction of the frame.</summary>
        public double Width { get; private set; }
        public double Height { get; private set; }

        public DateTime TimestampUtc { get; private set; }

        /// <summary>Signed horizontal error from centre, -0.5..0.5. Positive means the face is right of centre.</summary>
        public double OffsetX { get { return CentreX - 0.5; } }

        /// <summary>Signed vertical error from centre. Positive means the face is below centre.</summary>
        public double OffsetY { get { return CentreY - 0.5; } }

        public static FaceObservation FromPixels(double x, double y, double width, double height, double frameWidth, double frameHeight, DateTime timestampUtc)
        {
            if (frameWidth <= 0 || frameHeight <= 0)
                return None;

            return new FaceObservation(
                true,
                (x + width / 2) / frameWidth,
                (y + height / 2) / frameHeight,
                width / frameWidth,
                height / frameHeight,
                timestampUtc);
        }
    }
}
