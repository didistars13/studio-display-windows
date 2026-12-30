using System;
using Gaffer.Hid;

namespace Gaffer.Brightness
{
    /// <summary>
    /// Reads and writes display luminance over the VESA Virtual Controls HID feature report. Owns
    /// exactly one concern: keeping a usable handle to the display and moving bytes. Any I/O
    /// failure drops the cached handle so the next call re-discovers the device - that is what
    /// makes sleep, unplug and dock-switch recover on their own.
    /// </summary>
    public sealed class VesaHidBrightnessController : IBrightnessController, IDisposable
    {
        private readonly object _gate = new object();

        private HidFeatureDevice _device;
        private HidValueField _luminance;
        private HidValueField _transition;
        private string _deviceName = "No display";

        public bool IsConnected
        {
            get { lock (_gate) { return EnsureOpen(); } }
        }

        public string DeviceName
        {
            get { lock (_gate) { return _deviceName; } }
        }

        public HidValueField LuminanceField
        {
            get { lock (_gate) { return EnsureOpen() ? _luminance : null; } }
        }

        public bool SupportsHardwareFade
        {
            get { lock (_gate) { return EnsureOpen() && _transition != null; } }
        }

        public bool TryReadRaw(out uint raw)
        {
            raw = 0;
            lock (_gate)
            {
                if (!EnsureOpen())
                    return false;
                try
                {
                    byte[] report = _device.ReadFeatureReport(_luminance.ReportId);
                    return _device.TryReadValue(report, _luminance.UsagePage, _luminance.Usage, out raw);
                }
                catch (Exception)
                {
                    Drop();
                    return false;
                }
            }
        }

        public bool TryWriteRaw(uint raw, int fadeMilliseconds)
        {
            lock (_gate)
            {
                if (!EnsureOpen())
                    return false;
                try
                {
                    // Read-modify-write: the report carries fields we must not clobber.
                    byte[] report = _device.ReadFeatureReport(_luminance.ReportId);

                    if (!_device.TryWriteValue(report, _luminance.UsagePage, _luminance.Usage, _luminance.Clamp(raw)))
                        return false;

                    if (_transition != null)
                    {
                        uint fade = _transition.Clamp(MillisecondsToUnits(fadeMilliseconds, _transition));
                        _device.TryWriteValue(report, _transition.UsagePage, _transition.Usage, fade);
                    }

                    _device.WriteFeatureReport(report);
                    return true;
                }
                catch (Exception)
                {
                    Drop();
                    return false;
                }
            }
        }

        /// <summary>Converts milliseconds into the descriptor's own time units.</summary>
        private static long MillisecondsToUnits(int milliseconds, HidValueField field)
        {
            if (milliseconds <= 0)
                return 0;
            double unitsPerMillisecond = 0.001 / field.UnitScale;
            return (long)Math.Round(milliseconds * unitsPerMillisecond);
        }

        private bool EnsureOpen()
        {
            if (_device != null)
                return true;

            BrightnessDeviceMatch match = BrightnessDeviceLocator.FindFirst();
            if (match == null)
            {
                _deviceName = "No display";
                return false;
            }

            HidFeatureDevice device = HidFeatureDevice.OpenForIo(match.Path);
            if (device == null)
                return false;

            HidValueField luminance = device.FindFeatureField(VesaControls.VirtualControlsPage, VesaControls.BrightnessUsage);
            if (luminance == null)
            {
                device.Dispose();
                return false;
            }

            _device = device;
            _luminance = luminance;
            _transition = device.FindFeatureField(VesaControls.TransitionPage, VesaControls.TransitionTimeUsage);
            _deviceName = DisplayNameResolver.Resolve(match.VendorId, match.ProductId, match.ProductName);
            return true;
        }

        private void Drop()
        {
            if (_device != null)
            {
                _device.Dispose();
                _device = null;
            }
            _luminance = null;
            _transition = null;
        }

        public void Dispose()
        {
            lock (_gate) { Drop(); }
        }
    }
}
