namespace Gaffer.Ambient
{
    /// <summary>An ambient light source, in lux. Polled rather than event-driven so callers own the cadence.</summary>
    public interface IAmbientLightSensor
    {
        bool IsAvailable { get; }

        /// <summary>Current illuminance in lux, or double.NaN when no reading is available.</summary>
        double ReadLux();
    }

    /// <summary>
    /// Implemented by sensors that can tell whether they are still sampling. Separate from
    /// <see cref="IAmbientLightSensor"/> because it is a property of one platform's driver behaviour,
    /// not of the idea of a light sensor.
    /// </summary>
    public interface IReportingAmbientLightSensor
    {
        /// <summary>False when readings are being served but never updated.</summary>
        bool IsReporting { get; }
    }

    /// <summary>Stand-in used when the machine has no light sensor, so adaptive code paths stay uniform.</summary>
    public sealed class NullAmbientLightSensor : IAmbientLightSensor
    {
        public bool IsAvailable { get { return false; } }

        public double ReadLux() { return double.NaN; }
    }
}
