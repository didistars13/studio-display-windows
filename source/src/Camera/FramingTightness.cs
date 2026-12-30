using System;

namespace Gaffer.Camera
{
    /// <summary>
    /// Maps a 0..1 slider position to how large the face should sit in the frame. The ends are the
    /// useful extremes: room around the shoulders at one, a close portrait at the other.
    /// </summary>
    public static class FramingTightness
    {
        /// <summary>Widest useful shot: head and shoulders with generous space around.</summary>
        public const double Widest = 0.22;

        /// <summary>Closest useful shot before the head starts to crowd the frame.</summary>
        public const double Closest = 0.55;

        public static double FromSlider(double position)
        {
            double clamped = Clamp01(position);
            return Widest + (Closest - Widest) * clamped;
        }

        public static double ToSlider(double targetFaceHeight)
        {
            return Clamp01((targetFaceHeight - Widest) / (Closest - Widest));
        }

        /// <summary>Keeps a hand-edited settings value inside the range the slider can represent.</summary>
        public static double Clamp(double targetFaceHeight)
        {
            if (double.IsNaN(targetFaceHeight)) return Widest;
            if (targetFaceHeight < Widest) return Widest;
            if (targetFaceHeight > Closest) return Closest;
            return targetFaceHeight;
        }

        private static double Clamp01(double value)
        {
            if (double.IsNaN(value)) return 0;
            if (value < 0) return 0;
            if (value > 1) return 1;
            return value;
        }
    }
}
