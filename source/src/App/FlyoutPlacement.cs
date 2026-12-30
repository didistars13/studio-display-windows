using System;
using System.Windows;

namespace Gaffer.App
{
    /// <summary>
    /// Pure geometry for "where should the panel appear". Kept free of window handles so the
    /// awkward cases - taskbar on the left, panel taller than the anchor, multi-monitor work areas
    /// - are testable without a desktop.
    /// </summary>
    public static class FlyoutPlacement
    {
        public const double DefaultMargin = 12;

        public static Point Resolve(
            FlyoutAnchor anchor,
            Rect anchorRect,
            Rect workArea,
            Size flyoutSize,
            Point cursor,
            double margin)
        {
            Point candidate;
            switch (anchor)
            {
                case FlyoutAnchor.BottomLeft:
                    candidate = new Point(
                        workArea.Left + margin,
                        workArea.Bottom - flyoutSize.Height - margin);
                    break;

                case FlyoutAnchor.BottomRight:
                    candidate = new Point(
                        workArea.Right - flyoutSize.Width - margin,
                        workArea.Bottom - flyoutSize.Height - margin);
                    break;

                case FlyoutAnchor.Cursor:
                    candidate = AboveOrBelow(new Rect(cursor.X, cursor.Y, 0, 0), workArea, flyoutSize, margin);
                    break;

                default:
                    candidate = anchorRect.IsEmpty || anchorRect.Width <= 0
                        ? AboveOrBelow(new Rect(cursor.X, cursor.Y, 0, 0), workArea, flyoutSize, margin)
                        : AboveOrBelow(anchorRect, workArea, flyoutSize, margin);
                    break;
            }

            return ClampToWorkArea(candidate, workArea, flyoutSize, margin);
        }

        /// <summary>Prefers to sit above the anchor; flips below when there is no room.</summary>
        private static Point AboveOrBelow(Rect anchorRect, Rect workArea, Size flyoutSize, double margin)
        {
            double x = anchorRect.Left + anchorRect.Width / 2 - flyoutSize.Width / 2;
            double above = anchorRect.Top - flyoutSize.Height - margin;
            double below = anchorRect.Bottom + margin;

            bool fitsAbove = above >= workArea.Top + margin;
            return new Point(x, fitsAbove ? above : below);
        }

        /// <summary>Pushes a position back inside the work area, keeping the margin where it can.</summary>
        public static Point ClampIntoWorkArea(Point candidate, Rect workArea, Size flyoutSize, double margin)
        {
            return ClampToWorkArea(candidate, workArea, flyoutSize, margin);
        }

        private static Point ClampToWorkArea(Point candidate, Rect workArea, Size flyoutSize, double margin)
        {
            double maxX = workArea.Right - flyoutSize.Width - margin;
            double maxY = workArea.Bottom - flyoutSize.Height - margin;

            double x = Clamp(candidate.X, workArea.Left + margin, Math.Max(workArea.Left + margin, maxX));
            double y = Clamp(candidate.Y, workArea.Top + margin, Math.Max(workArea.Top + margin, maxY));
            return new Point(x, y);
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
