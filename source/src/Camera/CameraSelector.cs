using System;
using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// Picks which camera a feature should act on. Separated out and working over the interface so
    /// the preference rules are testable without any cameras present.
    ///
    /// A named preference wins if that camera can do the job; otherwise the first camera that can.
    /// "Can do the job" is decided by the controls the camera reports, never by its name - the
    /// Studio Display camera supports framing but no image controls, and a laptop camera is often
    /// the reverse.
    /// </summary>
    public static class CameraSelector
    {
        /// <summary>
        /// Prefers the camera with the most framing travel to spend. A camera offering +/-1700 of
        /// digital tilt is built for reframing; one offering +/-16 is ticking a box, and picking it
        /// merely because it enumerated first would put the useless control in front of the user.
        /// </summary>
        public static ICameraDevice ChooseForFraming(IEnumerable<ICameraDevice> cameras, string preferredName)
        {
            return Choose(cameras, preferredName, CameraProperties.Framing, TotalTravel);
        }

        /// <summary>Prefers the camera implementing the most of the controls the tone curve drives.</summary>
        public static ICameraDevice ChooseForImage(IEnumerable<ICameraDevice> cameras, string preferredName)
        {
            return Choose(cameras, preferredName, CameraProperties.ImageTone, CountSupported);
        }

        private static ICameraDevice Choose(
            IEnumerable<ICameraDevice> cameras,
            string preferredName,
            CameraProperty[] required,
            Func<ICameraDevice, CameraProperty[], long> score)
        {
            if (cameras == null)
                return null;

            ICameraDevice best = null;
            long bestScore = -1;

            foreach (ICameraDevice camera in cameras)
            {
                if (camera == null || !SupportsAny(camera, required))
                    continue;

                // An explicit preference always wins over the heuristic.
                if (Matches(camera, preferredName))
                    return camera;

                long candidate = score(camera, required);
                if (candidate > bestScore)
                {
                    bestScore = candidate;
                    best = camera;
                }
            }

            return best;
        }

        private static long TotalTravel(ICameraDevice camera, CameraProperty[] properties)
        {
            long travel = 0;
            foreach (CameraProperty property in properties)
            {
                CameraControlRange range = camera.FindControl(property);
                if (range != null && range.SupportsManual)
                    travel += range.Span;
            }
            return travel;
        }

        private static long CountSupported(ICameraDevice camera, CameraProperty[] properties)
        {
            long count = 0;
            foreach (CameraProperty property in properties)
            {
                CameraControlRange range = camera.FindControl(property);
                if (range != null && range.SupportsManual)
                    count++;
            }
            return count;
        }

        public static bool SupportsAny(ICameraDevice camera, CameraProperty[] properties)
        {
            foreach (CameraProperty property in properties)
            {
                CameraControlRange range = camera.FindControl(property);
                if (range != null && range.SupportsManual)
                    return true;
            }
            return false;
        }

        private static bool Matches(ICameraDevice camera, string preferredName)
        {
            if (string.IsNullOrEmpty(preferredName) || camera.Name == null)
                return false;
            return camera.Name.IndexOf(preferredName.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Settings-file-safe key for a camera name.</summary>
        public static string ToSettingsKey(string cameraName)
        {
            if (string.IsNullOrEmpty(cameraName))
                return "unknown";

            var text = new System.Text.StringBuilder(cameraName.Length);
            foreach (char character in cameraName)
                text.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '_');
            return text.ToString();
        }
    }
}
