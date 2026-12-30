using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Gaffer.Hid
{
    /// <summary>
    /// An open HID collection, scoped to feature-report access. Field placement inside the report
    /// is delegated to HidP_*UsageValue so no byte offsets are hard-coded.
    /// </summary>
    public sealed class HidFeatureDevice : IDisposable
    {
        private IntPtr _handle;
        private IntPtr _preparsed;

        private HidFeatureDevice(string path, IntPtr handle, IntPtr preparsed, HidNative.HidpCaps caps)
        {
            Path = path;
            _handle = handle;
            _preparsed = preparsed;
            UsagePage = caps.UsagePage;
            Usage = caps.Usage;
            FeatureReportLength = caps.FeatureReportByteLength;
            FeatureValueCount = caps.NumberFeatureValueCaps;
        }

        public string Path { get; private set; }
        public ushort UsagePage { get; private set; }
        public ushort Usage { get; private set; }
        public int FeatureReportLength { get; private set; }
        public int FeatureValueCount { get; private set; }

        /// <summary>Opens for inspection only; zero desired access avoids sharing conflicts.</summary>
        public static HidFeatureDevice OpenForQuery(string path)
        {
            return Open(path, 0);
        }

        public static HidFeatureDevice OpenForIo(string path)
        {
            return Open(path, HidNative.GenericRead | HidNative.GenericWrite);
        }

        private static HidFeatureDevice Open(string path, uint access)
        {
            IntPtr handle = HidNative.CreateFile(
                path, access, HidNative.FileShareRead | HidNative.FileShareWrite,
                IntPtr.Zero, HidNative.OpenExisting, 0, IntPtr.Zero);

            if (handle == HidNative.InvalidHandle)
                return null;

            IntPtr preparsed;
            if (!HidNative.HidD_GetPreparsedData(handle, out preparsed))
            {
                HidNative.CloseHandle(handle);
                return null;
            }

            HidNative.HidpCaps caps;
            if (HidNative.HidP_GetCaps(preparsed, out caps) != HidNative.HidpStatusSuccess)
            {
                HidNative.HidD_FreePreparsedData(preparsed);
                HidNative.CloseHandle(handle);
                return null;
            }

            return new HidFeatureDevice(path, handle, preparsed, caps);
        }

        public bool TryGetAttributes(out ushort vendorId, out ushort productId)
        {
            var attributes = new HidNative.HiddAttributes();
            attributes.Size = Marshal.SizeOf(typeof(HidNative.HiddAttributes));
            bool ok = HidNative.HidD_GetAttributes(_handle, ref attributes);
            vendorId = attributes.VendorId;
            productId = attributes.ProductId;
            return ok;
        }

        public string ReadProductName()
        {
            var buffer = new byte[254];
            if (!HidNative.HidD_GetProductString(_handle, buffer, buffer.Length))
                return null;
            string text = System.Text.Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }

        /// <summary>Returns the descriptor entry for a feature usage, or null when absent.</summary>
        public HidValueField FindFeatureField(ushort usagePage, ushort usage)
        {
            if (FeatureValueCount == 0)
                return null;

            var caps = new HidNative.HidpValueCaps[FeatureValueCount];
            ushort count = (ushort)FeatureValueCount;
            if (HidNative.HidP_GetValueCaps(HidNative.HidpFeature, caps, ref count, _preparsed) != HidNative.HidpStatusSuccess)
                return null;

            for (int i = 0; i < count; i++)
            {
                if (caps[i].UsagePage != usagePage)
                    continue;
                if (caps[i].IsRange)
                {
                    if (usage < caps[i].UsageMin || usage > caps[i].UsageMax) continue;
                }
                else if (caps[i].UsageMin != usage)
                {
                    continue;
                }

                return new HidValueField(usagePage, usage, caps[i].ReportId,
                    caps[i].LogicalMin, caps[i].LogicalMax, caps[i].UnitsExp);
            }
            return null;
        }

        public byte[] ReadFeatureReport(byte reportId)
        {
            var report = new byte[FeatureReportLength];
            report[0] = reportId;
            if (!HidNative.HidD_GetFeature(_handle, report, report.Length))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "HidD_GetFeature failed");
            return report;
        }

        public void WriteFeatureReport(byte[] report)
        {
            if (!HidNative.HidD_SetFeature(_handle, report, report.Length))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "HidD_SetFeature failed");
        }

        public bool TryReadValue(byte[] report, ushort usagePage, ushort usage, out uint value)
        {
            return HidNative.HidP_GetUsageValue(HidNative.HidpFeature, usagePage, 0, usage, out value, _preparsed, report, report.Length)
                   == HidNative.HidpStatusSuccess;
        }

        public bool TryWriteValue(byte[] report, ushort usagePage, ushort usage, uint value)
        {
            return HidNative.HidP_SetUsageValue(HidNative.HidpFeature, usagePage, 0, usage, value, _preparsed, report, report.Length)
                   == HidNative.HidpStatusSuccess;
        }

        public void Dispose()
        {
            if (_preparsed != IntPtr.Zero)
            {
                HidNative.HidD_FreePreparsedData(_preparsed);
                _preparsed = IntPtr.Zero;
            }
            if (_handle != IntPtr.Zero && _handle != HidNative.InvalidHandle)
            {
                HidNative.CloseHandle(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }
}
