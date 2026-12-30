using System;
using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// Keeps a chosen framing in force.
    ///
    /// Digital pan/tilt/zoom is not persisted by the camera: unplug the display, plug it back in,
    /// and Windows hands you the firmware defaults again - on a Studio Display that means zoomed in
    /// and aimed low. This watches for the camera reappearing and re-applies the framing that was
    /// chosen, so it survives a dock cycle or a reboot.
    /// </summary>
    public sealed class CameraFramingKeeper
    {
        private readonly Func<ICameraDevice> _cameraProvider;

        private string _appliedCameraId;
        private bool _wasAvailable;

        public CameraFramingKeeper(Func<ICameraDevice> cameraProvider)
        {
            if (cameraProvider == null) throw new ArgumentNullException("cameraProvider");
            _cameraProvider = cameraProvider;
        }

        /// <summary>Framing to hold. Empty means "leave the camera alone".</summary>
        public FramingSelection Desired { get; set; }

        public bool SupportsFraming
        {
            get { return ReadRanges().Count > 0; }
        }

        public IList<CameraControlRange> ReadRanges()
        {
            var framing = new List<CameraControlRange>();
            ICameraDevice camera = _cameraProvider();
            if (camera == null)
                return framing;

            foreach (CameraProperty property in CameraProperties.Framing)
            {
                CameraControlRange range = camera.FindControl(property);
                if (range != null && range.SupportsManual)
                    framing.Add(range);
            }
            return framing;
        }

        public IDictionary<CameraProperty, int> ReadCurrentValues()
        {
            var values = new Dictionary<CameraProperty, int>();
            ICameraDevice camera = _cameraProvider();
            if (camera == null)
                return values;

            foreach (CameraControlRange range in ReadRanges())
            {
                int value;
                bool isAuto;
                if (camera.TryGet(range.Property, out value, out isAuto))
                    values[range.Property] = value;
            }
            return values;
        }

        public FramingSelection ReadCurrentSelection()
        {
            return new FramingSelection(ReadCurrentValues());
        }

        /// <summary>Applies a preset and returns the framing that resulted, for persisting.</summary>
        public FramingSelection ApplyPreset(FramingPreset preset)
        {
            IDictionary<CameraProperty, int> targets =
                CameraFramingPresets.Resolve(preset, ReadRanges(), ReadCurrentValues());

            var selection = new FramingSelection(targets);
            Desired = selection;
            Apply();
            return selection;
        }

        public bool SetSingle(CameraProperty property, int value)
        {
            ICameraDevice camera = _cameraProvider();
            if (camera == null)
                return false;

            CameraControlRange range = camera.FindControl(property);
            if (range == null || !range.SupportsManual)
                return false;

            if (!camera.TrySet(property, value, false))
                return false;

            if (Desired == null)
                Desired = new FramingSelection();
            Desired.Set(property, range.Quantise(value));
            _appliedCameraId = camera.Id;
            return true;
        }

        /// <summary>Writes the desired framing now. Returns how many controls were set.</summary>
        public int Apply()
        {
            ICameraDevice camera = _cameraProvider();
            if (camera == null || Desired == null || Desired.IsEmpty)
                return 0;

            int applied = 0;
            foreach (CameraProperty property in CameraProperties.Framing)
            {
                int value;
                if (!Desired.TryGet(property, out value))
                    continue;
                if (camera.TrySet(property, value, false))
                    applied++;
            }

            if (applied > 0)
                _appliedCameraId = camera.Id;
            return applied;
        }

        /// <summary>Re-applies the framing when the camera appears, or when a different one does.</summary>
        public void Tick()
        {
            ICameraDevice camera = _cameraProvider();
            bool available = camera != null && camera.IsAvailable;

            if (!available)
            {
                _wasAvailable = false;
                return;
            }

            bool reappeared = !_wasAvailable;
            bool differentCamera = camera.Id != _appliedCameraId;
            _wasAvailable = true;

            if (reappeared || differentCamera)
                Apply();
        }
    }
}
