using System;
using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// Owns the discovered cameras and re-enumerates them on a back-off.
    ///
    /// Enumeration binds a COM filter per camera, which is far too expensive to repeat every tick,
    /// so results are cached; an unavailable camera shortens the interval because that is the case
    /// where something has just been unplugged or is about to come back.
    /// </summary>
    public sealed class CameraRegistry : IDisposable
    {
        private static readonly TimeSpan HealthyInterval = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan RecoveryInterval = TimeSpan.FromSeconds(5);

        private readonly object _gate = new object();
        private List<DirectShowCameraDevice> _cameras = new List<DirectShowCameraDevice>();
        private DateTime _nextRefresh = DateTime.MinValue;

        public IList<ICameraDevice> Cameras
        {
            get
            {
                lock (_gate)
                {
                    RefreshIfDue();
                    return _cameras.ToArray();
                }
            }
        }

        public ICameraDevice ChooseForFraming(string preferredName)
        {
            return CameraSelector.ChooseForFraming(Cameras, preferredName);
        }

        public ICameraDevice ChooseForImage(string preferredName)
        {
            return CameraSelector.ChooseForImage(Cameras, preferredName);
        }

        /// <summary>Forces a re-enumeration on the next access.</summary>
        public void Invalidate()
        {
            lock (_gate) { _nextRefresh = DateTime.MinValue; }
        }

        private void RefreshIfDue()
        {
            if (DateTime.UtcNow < _nextRefresh)
                return;

            List<DirectShowCameraDevice> discovered;
            try
            {
                discovered = new List<DirectShowCameraDevice>(CameraDiscovery.FindAll());
            }
            catch (Exception)
            {
                discovered = new List<DirectShowCameraDevice>();
            }

            // Keep existing instances for cameras that are still present: they hold a bound filter,
            // and the adaptive engine keys its captured originals off the device id.
            var kept = new List<DirectShowCameraDevice>();
            foreach (DirectShowCameraDevice found in discovered)
            {
                DirectShowCameraDevice existing = FindById(_cameras, found.Id);
                if (existing != null)
                {
                    kept.Add(existing);
                    found.Dispose();
                }
                else
                {
                    kept.Add(found);
                }
            }

            foreach (DirectShowCameraDevice previous in _cameras)
            {
                if (FindById(kept, previous.Id) == null)
                    previous.Dispose();
            }

            _cameras = kept;
            _nextRefresh = DateTime.UtcNow + (kept.Count == 0 ? RecoveryInterval : HealthyInterval);
        }

        private static DirectShowCameraDevice FindById(IEnumerable<DirectShowCameraDevice> cameras, string id)
        {
            foreach (DirectShowCameraDevice camera in cameras)
            {
                if (string.Equals(camera.Id, id, StringComparison.OrdinalIgnoreCase))
                    return camera;
            }
            return null;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                foreach (DirectShowCameraDevice camera in _cameras)
                    camera.Dispose();
                _cameras.Clear();
            }
        }
    }
}
