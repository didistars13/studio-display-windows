namespace Gaffer.Brightness
{
    /// <summary>
    /// HID usages this app speaks. Brightness lives on the VESA Virtual Controls page; the
    /// transition-time field Apple ships alongside it is on the vendor page.
    /// </summary>
    public static class VesaControls
    {
        public const ushort VirtualControlsPage = 0x0082;
        public const ushort BrightnessUsage = 0x0010;

        public const ushort TransitionPage = 0x000F;
        public const ushort TransitionTimeUsage = 0x0050;
    }
}
