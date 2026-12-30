using System;
using Microsoft.Win32;
using Gaffer.Camera;

namespace Gaffer.App
{
    /// <summary>
    /// Reports whether another application is using a camera, by reading the same consent store
    /// Windows itself uses to drive the "camera in use" indicator.
    ///
    /// An entry whose LastUsedTimeStop is zero is in use right now. Gaffer's own host is excluded:
    /// once we open the camera we appear in that list too, and counting ourselves would keep the
    /// gate open forever after the first frame.
    ///
    /// Polled on a short interval - the registry read is cheap, but not cheap enough for video
    /// rate.
    /// </summary>
    public sealed class ConsentStoreCameraActivity : ICameraActivityGate
    {
        private const string WebcamStore =
            @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";

        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

        private readonly object _gate = new object();
        private DateTime _nextPoll = DateTime.MinValue;
        private bool _inUse;

        public bool IsCameraInUseByAnotherApp
        {
            get
            {
                lock (_gate)
                {
                    if (DateTime.UtcNow >= _nextPoll)
                    {
                        _inUse = ReadInUse();
                        _nextPoll = DateTime.UtcNow + PollInterval;
                    }
                    return _inUse;
                }
            }
        }

        private static bool ReadInUse()
        {
            return AnyInUse(Registry.CurrentUser) || AnyInUse(Registry.LocalMachine);
        }

        private static bool AnyInUse(RegistryKey root)
        {
            try
            {
                using (RegistryKey store = root.OpenSubKey(WebcamStore, false))
                {
                    if (store == null)
                        return false;

                    foreach (string name in store.GetSubKeyNames())
                    {
                        using (RegistryKey entry = store.OpenSubKey(name, false))
                        {
                            if (entry == null)
                                continue;

                            // "NonPackaged" holds desktop apps as a further level of subkeys.
                            if (string.Equals(name, "NonPackaged", StringComparison.OrdinalIgnoreCase))
                            {
                                foreach (string desktopApp in entry.GetSubKeyNames())
                                {
                                    using (RegistryKey app = entry.OpenSubKey(desktopApp, false))
                                    {
                                        if (IsActive(app, desktopApp))
                                            return true;
                                    }
                                }
                                continue;
                            }

                            if (IsActive(entry, name))
                                return true;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // A locked-down or unreadable hive should not enable tracking by accident.
            }
            return false;
        }

        private static bool IsActive(RegistryKey entry, string name)
        {
            if (entry == null || IsOurOwnHost(name))
                return false;

            object start = entry.GetValue("LastUsedTimeStart");
            object stop = entry.GetValue("LastUsedTimeStop");
            if (start == null || stop == null)
                return false;

            return Convert.ToInt64(stop) == 0;
        }

        /// <summary>Gaffer runs inside PowerShell, so an entry for that host is us, not another app.</summary>
        private static bool IsOurOwnHost(string name)
        {
            return name != null && name.IndexOf("powershell", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
