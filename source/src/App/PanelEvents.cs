using System;

namespace Gaffer.App
{
    /// <summary>A toggle in the panel changed state. Shared by the adaptive and follow switches.</summary>
    public sealed class AdaptiveToggleEventArgs : EventArgs
    {
        public AdaptiveToggleEventArgs(bool enabled)
        {
            Enabled = enabled;
        }

        public bool Enabled { get; private set; }
    }

    /// <summary>The framing tightness slider moved.</summary>
    public sealed class TightnessChangedEventArgs : EventArgs
    {
        public TightnessChangedEventArgs(double targetFaceHeight, bool isDragging)
        {
            TargetFaceHeight = targetFaceHeight;
            IsDragging = isDragging;
        }

        public double TargetFaceHeight { get; private set; }

        /// <summary>True while the drag is still in progress, so settings are written only on release.</summary>
        public bool IsDragging { get; private set; }
    }
}

namespace Gaffer.App
{
    /// <summary>The user picked how brightness is decided: by hand, by the clock, or by the light sensor.</summary>
    public sealed class BrightnessModeEventArgs : System.EventArgs
    {
        public BrightnessModeEventArgs(BrightnessMode mode)
        {
            Mode = mode;
        }

        public BrightnessMode Mode { get; private set; }
    }
}
