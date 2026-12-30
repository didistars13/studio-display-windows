namespace Gaffer.Camera
{
    /// <summary>Tuning for ambient-driven camera image adjustment.</summary>
    public sealed class AdaptiveImageOptions
    {
        public AdaptiveImageOptions()
        {
            // Slower than the display's response. A screen changing brightness is
            // unremarkable; a webcam image shifting mid-sentence is noticed by everyone on the
            // call.
            RiseSeconds = 6.0;
            FallSeconds = 12.0;
            Deadband = 0.04;
        }

        public double RiseSeconds { get; set; }
        public double FallSeconds { get; set; }

        /// <summary>Minimum change, as a fraction of a control's travel, before it is written.</summary>
        public double Deadband { get; set; }
    
        /// <summary>Copies every value in place, so a live engine can be re-tuned without rebuilding.</summary>
        public void CopyFrom(AdaptiveImageOptions other)
        {
            if (other == null)
                return;

            RiseSeconds = other.RiseSeconds;
            FallSeconds = other.FallSeconds;
            Deadband = other.Deadband;
        }
}
}
