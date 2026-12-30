using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Gaffer.Camera
{
    /// <summary>
    /// A camera reached through DirectShow. Binds the capture filter lazily and drops it on any
    /// failure so unplugging and reattaching recovers by itself, exactly as the display controller
    /// does.
    ///
    /// Capabilities are discovered by asking: a control the camera does not implement answers
    /// ERROR_NOT_FOUND, so the supported set is whatever survives the sweep. Nothing is assumed
    /// from the device's name.
    /// </summary>
    public sealed class DirectShowCameraDevice : ICameraDevice, IDisposable
    {
        private readonly object _gate = new object();
        private readonly string _monikerDisplayName;

        private object _filter;
        private CameraNative.IAMVideoProcAmp _procAmp;
        private CameraNative.IAMCameraControl _cameraControl;
        private List<CameraControlRange> _controls;

        internal DirectShowCameraDevice(string name, string id, string monikerDisplayName)
        {
            Name = name;
            Id = id;
            _monikerDisplayName = monikerDisplayName;
        }

        public string Name { get; private set; }
        public string Id { get; private set; }

        public bool IsAvailable
        {
            get { lock (_gate) { return EnsureBound(); } }
        }

        public IEnumerable<CameraControlRange> SupportedControls
        {
            get
            {
                lock (_gate)
                {
                    if (!EnsureBound())
                        return new CameraControlRange[0];
                    return _controls.ToArray();
                }
            }
        }

        public CameraControlRange FindControl(CameraProperty property)
        {
            lock (_gate)
            {
                if (!EnsureBound())
                    return null;
                foreach (CameraControlRange range in _controls)
                {
                    if (range.Property == property)
                        return range;
                }
                return null;
            }
        }

        public bool TryGet(CameraProperty property, out int value, out bool isAuto)
        {
            value = 0;
            isAuto = false;
            lock (_gate)
            {
                if (!EnsureBound())
                    return false;
                try
                {
                    int flags;
                    int hr = CameraProperties.SetOf(property) == CameraPropertySet.VideoProcAmp
                        ? _procAmp.Get(CameraProperties.IndexOf(property), out value, out flags)
                        : _cameraControl.Get(CameraProperties.IndexOf(property), out value, out flags);
                    isAuto = (flags & CameraNative.FlagAuto) != 0;
                    return hr == 0;
                }
                catch (Exception)
                {
                    Drop();
                    return false;
                }
            }
        }

        public bool TrySet(CameraProperty property, int value, bool auto)
        {
            lock (_gate)
            {
                if (!EnsureBound())
                    return false;

                CameraControlRange range = FindControlLocked(property);
                if (range == null)
                    return false;
                if (auto && !range.SupportsAuto)
                    return false;
                if (!auto && !range.SupportsManual)
                    return false;

                int flags = auto ? CameraNative.FlagAuto : CameraNative.FlagManual;
                try
                {
                    int hr = CameraProperties.SetOf(property) == CameraPropertySet.VideoProcAmp
                        ? _procAmp.Set(CameraProperties.IndexOf(property), range.Quantise(value), flags)
                        : _cameraControl.Set(CameraProperties.IndexOf(property), range.Quantise(value), flags);
                    return hr == 0;
                }
                catch (Exception)
                {
                    Drop();
                    return false;
                }
            }
        }

        private CameraControlRange FindControlLocked(CameraProperty property)
        {
            foreach (CameraControlRange range in _controls)
            {
                if (range.Property == property)
                    return range;
            }
            return null;
        }

        private bool EnsureBound()
        {
            if (_filter != null)
                return true;

            object filter = CameraDiscovery.BindFilter(_monikerDisplayName);
            if (filter == null)
                return false;

            _filter = filter;
            _procAmp = filter as CameraNative.IAMVideoProcAmp;
            _cameraControl = filter as CameraNative.IAMCameraControl;
            _controls = DiscoverControls();
            return true;
        }

        private List<CameraControlRange> DiscoverControls()
        {
            var found = new List<CameraControlRange>();
            foreach (CameraProperty property in CameraProperties.All)
            {
                CameraControlRange range = QueryRange(property);
                if (range != null)
                    found.Add(range);
            }
            return found;
        }

        private CameraControlRange QueryRange(CameraProperty property)
        {
            try
            {
                int min, max, step, defaultValue, flags;
                int index = CameraProperties.IndexOf(property);
                int hr;

                if (CameraProperties.SetOf(property) == CameraPropertySet.VideoProcAmp)
                {
                    if (_procAmp == null) return null;
                    hr = _procAmp.GetRange(index, out min, out max, out step, out defaultValue, out flags);
                }
                else
                {
                    if (_cameraControl == null) return null;
                    hr = _cameraControl.GetRange(index, out min, out max, out step, out defaultValue, out flags);
                }

                if (hr != 0 || max <= min)
                    return null;
                return new CameraControlRange(property, min, max, step, defaultValue, flags);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void Drop()
        {
            if (_filter != null)
            {
                try { Marshal.ReleaseComObject(_filter); }
                catch (Exception) { }
                _filter = null;
            }
            _procAmp = null;
            _cameraControl = null;
            _controls = null;
        }

        public void Dispose()
        {
            lock (_gate) { Drop(); }
        }
    }
}
