using System;
using Gaffer.Hid;

namespace Gaffer.App
{
    /// <summary>
    /// The light of a Stream Deck's own little screens.
    ///
    /// A Stream Deck page has only so many keys and dials, so a knob for the deck's own light
    /// ends up on one page, and dimming it means going there. Here the app knows the level
    /// instead: "Screen off" takes the deck dark together with the screen and brings it back, and
    /// any button, on any page, can ask the app to change it.
    ///
    /// The deck is told through USB, beside the Stream Deck program, which does not mind: a
    /// "feature report" of 32 bytes, 03 08 and the percent. That is how the newer decks work
    /// (tried on a Stream Deck +, 0FD9:0084; the others in the list below are the same family by
    /// their makers' notes, untried here). The deck cannot be asked what its light is, which is
    /// why the level has to live in the app's settings.
    /// </summary>
    public sealed class StreamDeckLight
    {
        private const ushort Elgato = 0x0FD9;

        // Original V2, XL, MK.2, Plus, XL (2022), Neo, MK.2 (scissor keys).
        private static readonly ushort[] Family = { 0x006D, 0x006C, 0x0080, 0x0084, 0x008F, 0x009A, 0x00A5 };

        private string _path;
        private DateTime _lookedAt = DateTime.MinValue;
        private int _lastPercent = -1;

        /// <summary>True once a deck of the known family has been seen (looked for at most every few seconds).</summary>
        public bool Found
        {
            get { return Locate() != null; }
        }

        /// <summary>Sets the deck's light, 0 (dark) to 1. False when there is no deck or it refused.</summary>
        public bool Set(double level)
        {
            int percent = (int)Math.Round(Math.Max(0, Math.Min(1, level)) * 100);
            string path = Locate();
            if (path == null)
                return false;
            if (percent == _lastPercent)
                return true;

            try
            {
                // Reading and writing rights first; some setups only let a second program in without them.
                using (HidFeatureDevice deck = HidFeatureDevice.OpenForIo(path) ?? HidFeatureDevice.OpenForQuery(path))
                {
                    if (deck == null || deck.FeatureReportLength < 3)
                    {
                        Forget();
                        return false;
                    }
                    var report = new byte[deck.FeatureReportLength];
                    report[0] = 0x03;
                    report[1] = 0x08;
                    report[2] = (byte)percent;
                    deck.WriteFeatureReport(report);
                }
                _lastPercent = percent;
                return true;
            }
            catch (Exception)
            {
                Forget();       // unplugged, or asleep: look for it anew next time
                return false;
            }
        }

        /// <summary>After the Stream Deck program has started it sets its own light: say ours again.</summary>
        public void Again(double level)
        {
            _lastPercent = -1;
            Set(level);
        }

        private void Forget()
        {
            _path = null;
            _lastPercent = -1;
            _lookedAt = DateTime.MinValue;
        }

        private string Locate()
        {
            if (_path != null)
                return _path;
            if ((DateTime.UtcNow - _lookedAt).TotalSeconds < 5)
                return null;
            _lookedAt = DateTime.UtcNow;

            try
            {
                foreach (string path in HidDeviceEnumerator.EnumerateDevicePaths())
                {
                    if (path.IndexOf("vid_0fd9", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    using (HidFeatureDevice device = HidFeatureDevice.OpenForQuery(path))
                    {
                        if (device == null)
                            continue;
                        ushort vendor, product;
                        if (!device.TryGetAttributes(out vendor, out product) || vendor != Elgato)
                            continue;
                        if (Array.IndexOf(Family, product) < 0 || device.FeatureReportLength != 32)
                            continue;
                        _path = path;
                        return _path;
                    }
                }
            }
            catch (Exception)
            {
            }
            return null;
        }
    }
}
