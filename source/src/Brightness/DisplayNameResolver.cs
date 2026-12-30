namespace Gaffer.Brightness
{
    /// <summary>
    /// Turns USB ids into the name people actually use for the panel. The HID product string on an
    /// Apple display reads "HID Relay", which is not what belongs in a tray tooltip.
    /// </summary>
    public static class DisplayNameResolver
    {
        public const ushort AppleVendorId = 0x05AC;

        public static string Resolve(ushort vendorId, ushort productId, string hidProductName)
        {
            if (vendorId == AppleVendorId)
            {
                switch (productId)
                {
                    case 0x1114:
                    case 0x1118:    // the newer Studio Display
                    case 0x1115:
                        return "Studio Display";
                    case 0x9243:
                        return "Pro Display XDR";
                }
                return "Apple Display";
            }

            if (!string.IsNullOrEmpty(hidProductName) && !LooksLikePlumbing(hidProductName))
                return hidProductName;

            return "Display";
        }

        private static bool LooksLikePlumbing(string name)
        {
            string lowered = name.ToLowerInvariant();
            return lowered.Contains("hid relay")
                   || lowered.Contains("hid-compliant")
                   || lowered.Contains("vendor-defined")
                   || lowered.Contains("usb input");
        }
    }
}
