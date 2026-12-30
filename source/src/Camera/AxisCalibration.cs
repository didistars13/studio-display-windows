using System;
using System.Globalization;

namespace Gaffer.Camera
{
    /// <summary>
    /// How many control units move the subject one frame-width across the picture, sign included.
    /// One number per axis, measured rather than assumed.
    ///
    /// This replaces a proportional feedback loop. Trackers driving mechanical PTZ -
    /// obs-face-tracker, Frigate - need PID because they command motor *velocity* and cannot know
    /// where the camera will stop. A digital crop is a different problem: pan and tilt are absolute
    /// positions, and moving the crop does not move the subject on the sensor, so the correct
    /// position solves in one step:
    ///
    ///     desired = current + offsetInFrame * unitsPerOffset
    ///
    /// That is a deadbeat correction - exact, applied once, with no loop gain to tune. The single
    /// unknown is this constant, and one probe move measures it.
    /// </summary>
    public sealed class AxisCalibration
    {
        /// <summary>A probe must shift the subject at least this much to be worth dividing by.</summary>
        public const double MinimumProbeShift = 0.02;

        private AxisCalibration(double unitsPerOffset, int zoom, double axisSpan)
        {
            UnitsPerOffset = unitsPerOffset;
            Zoom = zoom;
            AxisSpan = axisSpan;
        }

        /// <summary>Control units per unit of in-frame offset. Negative when the axis works inverted.</summary>
        public double UnitsPerOffset { get; private set; }

        /// <summary>Zoom this was measured at; the relationship scales with the crop.</summary>
        public int Zoom { get; private set; }

        /// <summary>Total travel of the axis, so the reachable distance can be worked out.</summary>
        public double AxisSpan { get; private set; }

        /// <summary>
        /// Derives the constant from a probe: the axis moved <paramref name="probeUnits"/> and the
        /// subject's offset went from <paramref name="offsetBefore"/> to <paramref
        /// name="offsetAfter"/>.
        /// </summary>
        public static bool TryMeasure(
            double probeUnits,
            double offsetBefore,
            double offsetAfter,
            double span,
            int zoom,
            out AxisCalibration calibration)
        {
            calibration = null;

            double shift = offsetAfter - offsetBefore;
            if (Math.Abs(probeUnits) < 1 || Math.Abs(shift) < MinimumProbeShift)
                return false;

            // Moving +probeUnits shifted the subject by `shift`, so removing one unit of offset
            // takes -probeUnits/shift. The sign of that is the axis direction.
            double unitsPerOffset = -probeUnits / shift;

            // A whole frame of correction should demand neither more than the axis has nor absurdly
            // little; either means the probe measured noise.
            double magnitude = Math.Abs(unitsPerOffset);
            if (magnitude < span * 0.05 || magnitude > span * 20)
                return false;

            calibration = new AxisCalibration(unitsPerOffset, zoom, span);
            return true;
        }

        /// <summary>Falls back to crop geometry when no probe has succeeded yet.</summary>
        public static AxisCalibration FromGeometry(CameraControlRange range, double visibleFraction, int zoom)
        {
            double margin = 1.0 - visibleFraction;
            double units = margin < 0.02 ? range.Span : range.Span * visibleFraction / margin;
            return new AxisCalibration(units, zoom, range.Span);
        }

        /// <summary>An explicit constant, expressed at a given zoom.</summary>
        public static AxisCalibration At(double unitsPerOffset, int zoom, double axisSpan)
        {
            return new AxisCalibration(unitsPerOffset, zoom, axisSpan);
        }

        /// <summary>
        /// Folds in a fresh measurement taken at <paramref name="zoom"/>, keeping half the previous
        /// estimate so one noisy reading cannot throw the aim off.
        /// </summary>
        public AxisCalibration Blended(double measuredUnitsPerOffset, int zoom)
        {
            double previous = UnitsFor(1.0, zoom);
            double blended = previous * 0.5 + measuredUnitsPerOffset * 0.5;
            if (Math.Abs(blended) < 1)
                return this;
            return new AxisCalibration(blended, zoom, AxisSpan);
        }

        /// <summary>Units to apply to remove an offset.</summary>
        public double UnitsFor(double offset, int currentZoom)
        {
            return offset * UnitsPerOffset * ZoomRatio(currentZoom);
        }

        /// <summary>
        /// The crop scales with zoom, so an offset measured at one zoom needs proportionally fewer
        /// units at a tighter one.
        /// </summary>
        private double ZoomRatio(int currentZoom)
        {
            if (Zoom <= 0 || currentZoom <= 0)
                return 1.0;
            return Zoom / (double)currentZoom;
        }

        public string Format()
        {
            return UnitsPerOffset.ToString("0.##", CultureInfo.InvariantCulture) + "@" +
                   Zoom.ToString(CultureInfo.InvariantCulture) + "/" +
                   AxisSpan.ToString("0", CultureInfo.InvariantCulture);
        }

        public static AxisCalibration Parse(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;

            string[] parts = text.Split('@');
            double units;
            if (parts.Length != 2)
                return null;
            if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out units))
                return null;

            // Tail is "zoom" or "zoom/span"; the span is optional so older files still load.
            string[] tail = parts[1].Split('/');
            int zoom;
            double span = 0;
            if (!int.TryParse(tail[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out zoom))
                return null;
            if (tail.Length > 1)
                double.TryParse(tail[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out span);
            if (Math.Abs(units) < 1 || zoom <= 0)
                return null;

            return new AxisCalibration(units, zoom, span);
        }
    }
}
