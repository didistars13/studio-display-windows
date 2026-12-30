using System;

namespace Gaffer.Hid
{
    /// <summary>
    /// A numeric field inside a HID report, described by the device's own report descriptor.
    /// Reading the range from the descriptor keeps the app free of per-model magic numbers.
    /// </summary>
    public sealed class HidValueField
    {
        public HidValueField(ushort usagePage, ushort usage, byte reportId, int logicalMin, int logicalMax, uint unitsExponent)
        {
            UsagePage = usagePage;
            Usage = usage;
            ReportId = reportId;
            LogicalMin = logicalMin;
            LogicalMax = logicalMax;
            UnitsExponent = unitsExponent;
        }

        public ushort UsagePage { get; private set; }
        public ushort Usage { get; private set; }
        public byte ReportId { get; private set; }
        public int LogicalMin { get; private set; }
        public int LogicalMax { get; private set; }
        public uint UnitsExponent { get; private set; }

        /// <summary>Physical units per logical unit, e.g. 0.01 for a field expressed in centinits.</summary>
        public double UnitScale
        {
            get { return Math.Pow(10, DecodeExponent(UnitsExponent)); }
        }

        public uint Clamp(long raw)
        {
            if (raw < LogicalMin) return (uint)LogicalMin;
            if (raw > LogicalMax) return (uint)LogicalMax;
            return (uint)raw;
        }

        /// <summary>HID encodes unit exponents as a nibble: 0..7 map to 0..7, 8..15 map to -8..-1.</summary>
        internal static int DecodeExponent(uint nibble)
        {
            return nibble > 7 ? (int)nibble - 16 : (int)nibble;
        }
    }
}
