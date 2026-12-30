using System;

namespace Gaffer.Camera
{
    /// <summary>Where an axis should end up, in control units.</summary>
    public struct FramingTarget
    {
        public FramingTarget(bool hasTarget, double value)
        {
            HasTarget = hasTarget;
            Value = value;
        }

        public readonly bool HasTarget;
        public readonly double Value;

        public static readonly FramingTarget None = new FramingTarget(false, 0);
    }

    /// <summary>
    /// Decides where the crop should sit. It does not decide how to get there - a spring does that
    /// - so it stays a pure function of the face position and the axis calibration.
    ///
    /// Split this way because the two fail differently: an aiming mistake puts the subject in the
    /// wrong place, a motion mistake makes correct aiming look jerky.
    /// </summary>
    public static class FaceFramingController
    {
        /// <summary>
        /// Target for a pan or tilt axis. <paramref name="error"/> is the face's signed offset from
        /// where it should sit, as a fraction of the frame.
        /// </summary>
        public static FramingTarget PlanAxis(
            double error,
            int current,
            CameraControlRange range,
            AxisEstimator estimator,
            double visibleFraction,
            double gain)
        {
            if (range == null || estimator == null)
                return FramingTarget.None;

            // Without crop margin the axis is inert, however hard it is driven.
            if (1.0 - visibleFraction < 0.02)
                return FramingTarget.None;

            double target = current + estimator.Suggest(error, gain);
            return new FramingTarget(true, range.Clamp((int)Math.Round(target)));
        }

        /// <summary>
        /// Target zoom, chosen primarily for the reach it buys and only secondarily for face size.
        ///
        /// Measured on an Apple Studio Display: the whole tilt range moves the picture about 0.29
        /// of a frame at zoom 167, while a subject sitting below the camera can be 0.4 off centre -
        /// the crop cannot reach them. Reachable distance scales with how far the crop is inside
        /// the sensor (about 0.86 of a frame at zoom 300), so the answer is to zoom *in* until the
        /// subject is reachable. An earlier version widened instead, which threw away the authority
        /// it needed.
        /// </summary>
        public static FramingTarget PlanZoom(
            double faceHeight,
            double offsetX,
            double offsetY,
            int currentZoom,
            CameraControlRange zoomRange,
            AutoFramingOptions options,
            AxisCalibration panCalibration,
            AxisCalibration tiltCalibration,
            bool ignoreDeadband)
        {
            if (zoomRange == null)
                return FramingTarget.None;

            int floor = WorkingZoom(zoomRange, options);
            if (currentZoom < floor)
                return new FramingTarget(true, floor);

            if (faceHeight <= 0)
                return FramingTarget.None;

            // Tightness as a fixed fraction of frame height, which is the same as padding the face
            // box by a set number of face-heights for headroom and shoulders.
            double desired = options.TargetFaceHeight > 0
                ? currentZoom * (options.TargetFaceHeight / faceHeight)
                : currentZoom;

            // Zoom in far enough that the offsets to be corrected are reachable.
            int forReach = Math.Max(
                ZoomForReach(Math.Abs(offsetX), currentZoom, zoomRange, panCalibration, options),
                ZoomForReach(Math.Abs(offsetY), currentZoom, zoomRange, tiltCalibration, options));
            if (forReach > desired)
                desired = forReach;

            // The only reason to widen is that the subject would be clipped by the frame edge. Note
            // this asks "would they be cut off", not "are they near the edge": someone who always
            // sits low is permanently near an edge, and widening for that gives a needlessly wide
            // shot that never improves.
            double reachAfterCorrection = Math.Max(Math.Abs(offsetX), Math.Abs(offsetY));
            double headroom = options.ClipMargin - reachAfterCorrection;
            if (headroom > 0.01)
            {
                // Never widen by more than half in one decision, so a bad detection cannot throw
                // the shot open.
                double maximumScale = Math.Max(headroom * 2 / faceHeight, 0.5);
                desired = Math.Min(desired, currentZoom * maximumScale);
            }
            else
            {
                // Already at the point of clipping: hold, never tighten further.
                desired = Math.Min(desired, currentZoom);
            }

            double clamped = zoomRange.Clamp((int)Math.Round(desired));
            if (clamped < floor)
                clamped = floor;

            // The deadband stops noisy face-size estimates pumping the zoom. A deliberate change to
            // the requested framing is not noise, so it applies immediately.
            double relative = Math.Abs(clamped - currentZoom) / Math.Max(1.0, currentZoom);
            if (!ignoreDeadband && relative < options.ZoomDeadband)
                return FramingTarget.None;

            return new FramingTarget(true, clamped);
        }

        /// <summary>
        /// Smallest zoom at which <paramref name="offset"/> is within the axis's travel. Reach
        /// grows in proportion to zoom, so the requirement solves directly.
        /// </summary>
        public static int ZoomForReach(
            double offset,
            int currentZoom,
            CameraControlRange zoomRange,
            AxisCalibration calibration,
            AutoFramingOptions options)
        {
            if (calibration == null || zoomRange == null || offset <= options.EnterDeadband)
                return 0;

            double unitsNow = Math.Abs(calibration.UnitsFor(1.0, currentZoom));
            if (unitsNow < 1 || calibration.AxisSpan <= 0)
                return 0;

            // Reach available now, in frames: half the axis travel divided by units per frame.
            double reachNow = 0.5 * calibration.AxisSpan / unitsNow;
            if (reachNow <= 0)
                return 0;

            double needed = offset * options.ReachHeadroom;
            if (reachNow >= needed)
                return 0;

            double required = currentZoom * (needed / reachNow);
            return zoomRange.Clamp((int)Math.Ceiling(required));
        }

        /// <summary>Fraction of the sensor currently visible. 1 means the crop fills it.</summary>
        public static double VisibleFraction(int zoom, CameraControlRange zoomRange)
        {
            if (zoomRange == null || zoom <= 0 || zoomRange.Minimum <= 0)
                return 1.0;
            double visible = zoomRange.Minimum / (double)zoom;
            return visible > 1 ? 1 : (visible < 0.01 ? 0.01 : visible);
        }

        /// <summary>Minimum zoom that leaves usable pan and tilt headroom.</summary>
        public static int WorkingZoom(CameraControlRange zoomRange, AutoFramingOptions options)
        {
            double fraction = options.WorkingZoomFraction;
            if (fraction < 0) fraction = 0;
            if (fraction > 0.9) fraction = 0.9;
            return zoomRange.Quantise((int)Math.Round(zoomRange.Minimum + zoomRange.Span * fraction));
        }

        /// <summary>
        /// First estimate of control units per unit of framing error, from crop geometry. A
        /// starting point only; <see cref="AxisCalibration"/> measures the truth.
        /// </summary>
        public static double GeometricScale(CameraControlRange range, double visibleFraction)
        {
            double margin = 1.0 - visibleFraction;
            if (range == null || margin < 0.02)
                return 1;
            return range.Span * visibleFraction / margin;
        }
    }
}
