using System.Collections.Generic;
using Gaffer.Hid;

namespace Gaffer.Brightness
{
    public sealed class BrightnessDeviceMatch
    {
        public string Path { get; set; }
        public string ProductName { get; set; }
        public ushort VendorId { get; set; }
        public ushort ProductId { get; set; }
    }

    /// <summary>
    /// Finds HID collections that expose VESA brightness as a writable feature value.
    /// Model-agnostic: any display speaking this standard usage is supported.
    /// </summary>
    public static class BrightnessDeviceLocator
    {
        public static IEnumerable<BrightnessDeviceMatch> FindAll()
        {
            foreach (string path in HidDeviceEnumerator.EnumerateDevicePaths())
            {
                BrightnessDeviceMatch match = Inspect(path);
                if (match != null)
                    yield return match;
            }
        }

        public static BrightnessDeviceMatch FindFirst()
        {
            foreach (BrightnessDeviceMatch match in FindAll())
                return match;
            return null;
        }

        private static BrightnessDeviceMatch Inspect(string path)
        {
            using (HidFeatureDevice device = HidFeatureDevice.OpenForQuery(path))
            {
                if (device == null || device.FeatureReportLength == 0)
                    return null;

                HidValueField field = device.FindFeatureField(VesaControls.VirtualControlsPage, VesaControls.BrightnessUsage);
                if (field == null)
                    return null;

                ushort vendorId, productId;
                device.TryGetAttributes(out vendorId, out productId);

                return new BrightnessDeviceMatch
                {
                    Path = path,
                    ProductName = device.ReadProductName() ?? "Display",
                    VendorId = vendorId,
                    ProductId = productId
                };
            }
        }
    }
}
