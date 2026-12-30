namespace Gaffer.Ambient
{
    /// <summary>Tuning knobs for adaptive mode. Defaults are the shipped feel; all are settings-file overridable.</summary>
    public sealed class AdaptiveOptions
    {
        public AdaptiveOptions()
        {
            RiseSeconds = 2.0;
            FallSeconds = 8.0;
            RelativeDeadband = 0.06;
            MinimumNitsStep = 1.5;
            MinNits = 8.0;
            MaxNits = 600.0;
            OffsetLimitEv = AdaptiveOffset.DefaultLimitEv;
            FadeMilliseconds = 1200;
            PauseAfterUserSeconds = 4.0;
        }

        /// <summary>Time constant for following a brightening room.</summary>
        public double RiseSeconds { get; set; }

        /// <summary>Time constant for following a darkening room. Slower than the rise.</summary>
        public double FallSeconds { get; set; }

        /// <summary>Fraction of current luminance a target must differ by before it is applied.</summary>
        public double RelativeDeadband { get; set; }

        /// <summary>Smallest write worth making, in nits.</summary>
        public double MinimumNitsStep { get; set; }

        public double MinNits { get; set; }
        public double MaxNits { get; set; }

        /// <summary>How far the learned preference may pull the curve, in stops.</summary>
        public double OffsetLimitEv { get; set; }

        /// <summary>Hardware ramp time for adaptive corrections, so they are never a visible step.</summary>
        public int FadeMilliseconds { get; set; }

        /// <summary>Quiet period after a manual adjustment, so the app never fights the user.</summary>
        public double PauseAfterUserSeconds { get; set; }
    
        /// <summary>Copies every value in place, so a live engine can be re-tuned without rebuilding.</summary>
        public void CopyFrom(AdaptiveOptions other)
        {
            if (other == null)
                return;

            RiseSeconds = other.RiseSeconds;
            FallSeconds = other.FallSeconds;
            RelativeDeadband = other.RelativeDeadband;
            MinimumNitsStep = other.MinimumNitsStep;
            MinNits = other.MinNits;
            MaxNits = other.MaxNits;
            OffsetLimitEv = other.OffsetLimitEv;
            FadeMilliseconds = other.FadeMilliseconds;
            PauseAfterUserSeconds = other.PauseAfterUserSeconds;
        }
}
}
