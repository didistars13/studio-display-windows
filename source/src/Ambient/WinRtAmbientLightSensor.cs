using System;

#if WINRT
using Windows.Devices.Sensors;
#endif

namespace Gaffer.Ambient
{
    /// <summary>
    /// Reads the ambient light sensor through the Windows sensor stack. On an Apple Studio Display that
    /// sensor is built into the display itself, which is the ideal place for it: it measures the light
    /// actually falling on the screen you are looking at.
    ///
    /// Polled, and it does not subscribe to ReadingChanged. That has a real cost, described below,
    /// and it is a deliberate choice rather than an oversight.
    ///
    /// Subscribing is what makes the driver sample. Without a subscriber GetCurrentReading returns the
    /// value captured when the sensor was opened, with an unchanging Timestamp, for the life of the
    /// process, so adaptive mode responds to the room once at startup and never again. But holding that
    /// subscription in this process crashed the CLR three times in two days: an access violation reading
    /// an address inside no loaded module, i.e. a stale pointer into a module that had been unloaded,
    /// reported as ExecutionEngineException with nothing catchable. The same binary polling instead ran
    /// for ten days with no fault in the entire Windows event log.
    ///
    /// So the reading can be stale, and <see cref="IsReporting"/> says whether it is, rather than
    /// letting adaptive mode present a frozen number as if it were live. Making this both fresh and
    /// stable needs the subscription held somewhere its failure cannot take the app down.
    /// </summary>
    public sealed class WinRtAmbientLightSensor : IAmbientLightSensor, IReportingAmbientLightSensor
    {
        private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(5);

        /// <summary>
        /// A reading whose timestamp has not moved for this long is treated as not reporting. Generous,
        /// because a genuinely unchanging room produces a genuinely unchanging value on some drivers.
        /// </summary>
        private static readonly TimeSpan ReportingTimeout = TimeSpan.FromSeconds(30);

#if WINRT
        private LightSensor _sensor;
        private DateTime _nextProbe = DateTime.MinValue;
        private DateTimeOffset _lastStamp = DateTimeOffset.MinValue;
        private DateTime _lastStampChangedAt = DateTime.MinValue;

        public bool IsAvailable
        {
            get { return Acquire() != null; }
        }

        /// <summary>
        /// Whether the sensor is actually producing new samples. False means the value from
        /// <see cref="ReadLux"/> is the last one the driver captured and will not change.
        /// </summary>
        public bool IsReporting
        {
            get
            {
                if (_lastStampChangedAt == DateTime.MinValue)
                    return true;   // nothing to judge yet; assume the best until proven otherwise
                return DateTime.UtcNow - _lastStampChangedAt <= ReportingTimeout;
            }
        }

        public double ReadLux()
        {
            LightSensor sensor = Acquire();
            if (sensor == null)
                return double.NaN;

            try
            {
                LightSensorReading reading = sensor.GetCurrentReading();
                if (reading == null)
                    return double.NaN;

                if (reading.Timestamp != _lastStamp)
                {
                    _lastStamp = reading.Timestamp;
                    _lastStampChangedAt = DateTime.UtcNow;
                }

                return reading.IlluminanceInLux;
            }
            catch (Exception)
            {
                _sensor = null;
                _nextProbe = DateTime.UtcNow + ProbeInterval;
                return double.NaN;
            }
        }

        private LightSensor Acquire()
        {
            if (_sensor != null)
                return _sensor;
            if (DateTime.UtcNow < _nextProbe)
                return null;

            try
            {
                _sensor = LightSensor.GetDefault();
            }
            catch (Exception)
            {
                _sensor = null;
            }

            if (_sensor == null)
                _nextProbe = DateTime.UtcNow + ProbeInterval;
            return _sensor;
        }
#else
        public bool IsAvailable { get { return false; } }

        public bool IsReporting { get { return false; } }

        public double ReadLux() { return double.NaN; }
#endif
    }
}
