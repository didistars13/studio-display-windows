using System;

namespace Gaffer.Ambient
{
    /// <summary>
    /// The learned "I like it brighter than that" correction, held in stops (EV) rather than nits
    /// so a single learned preference stays valid across the whole curve: +1 EV means twice the
    /// curve's suggestion in a dark room and in daylight alike.
    ///
    /// Pure helpers; the engine owns the stored value.
    /// </summary>
    public static class AdaptiveOffset
    {
        public const double DefaultLimitEv = 2.0;

        /// <summary>Derives the correction implied by the user picking <paramref name="preferredNits"/>.</summary>
        public static double FromPreference(double preferredNits, double curveNits, double limitEv)
        {
            if (curveNits <= 0 || preferredNits <= 0)
                return 0.0;

            double ev = Math.Log(preferredNits / curveNits, 2);
            double limit = Math.Abs(limitEv);
            if (ev > limit) return limit;
            if (ev < -limit) return -limit;
            return ev;
        }

        public static double Apply(double curveNits, double offsetEv)
        {
            return curveNits * Math.Pow(2, offsetEv);
        }
    }
}
