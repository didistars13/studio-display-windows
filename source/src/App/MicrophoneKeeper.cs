using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Gaffer.App
{
    /// <summary>
    /// Keeps the screen's own microphone as the one Windows uses, for calls too.
    ///
    /// The Studio Display blends its three microphones itself and hands Windows one finished voice
    /// channel, so there is nothing to mix here. What goes wrong is elsewhere: each time Bluetooth
    /// headphones connect, Windows makes their tiny hands-free microphone the microphone "for
    /// calls" (16 kHz, telephone quality), and every meeting program then uses that one. This puts
    /// the screen's microphone back whenever that happens.
    /// </summary>
    public sealed class MicrophoneKeeper
    {
        private const int Capture = 1;
        private const int ActiveDevices = 1;
        private const string NameFragment = "Studio Display";

        private string _lastNote = string.Empty;

        public MicrophoneKeeper()
        {
            Status = "Checking...";
        }

        /// <summary>The switch.</summary>
        public bool Enabled { get; set; }

        /// <summary>True while the screen's microphone is plugged in and working.</summary>
        public bool Present { get; private set; }

        public string Status { get; private set; }

        /// <summary>Looks at Windows' choice and corrects it. Call every few seconds.</summary>
        public void Tick()
        {
            IMMDeviceEnumerator enumerator = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                string wanted = FindScreenMicrophone(enumerator);
                Present = wanted != null;
                if (!Present)
                {
                    Status = "The screen's microphone is not connected";
                    return;
                }

                string[] roleNames = { "everyday use", "music", "calls" };
                int foreign = 0, corrected = 0;
                for (int role = 0; role < 3; role++)
                {
                    string current = DefaultFor(enumerator, role);
                    if (string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase))
                        continue;
                    foreign++;
                    if (!Enabled)
                        continue;
                    if (SetDefault(wanted, role))
                    {
                        corrected++;
                        Note("put the screen's microphone back for " + roleNames[role]);
                    }
                }

                if (!Enabled)
                    Status = foreign == 0
                        ? "Off (Windows uses the screen's microphone anyway)"
                        : "Off: Windows uses another microphone";
                else
                    Status = foreign == corrected
                        ? "Calls use the screen's microphone"
                        : "Windows refused the change";
            }
            catch (Exception error)
            {
                Status = "Could not ask Windows";
                Note("error: " + error.Message);
            }
            finally
            {
                Release(enumerator);
            }
        }

        private static string FindScreenMicrophone(IMMDeviceEnumerator enumerator)
        {
            IMMDeviceCollection devices;
            if (enumerator.EnumAudioEndpoints(Capture, ActiveDevices, out devices) != 0 || devices == null)
                return null;
            try
            {
                uint count;
                devices.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device;
                    if (devices.Item(i, out device) != 0 || device == null)
                        continue;
                    try
                    {
                        string name = FriendlyName(device);
                        if (name != null && name.IndexOf(NameFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string id;
                            if (device.GetId(out id) == 0)
                                return id;
                        }
                    }
                    finally
                    {
                        Release(device);
                    }
                }
                return null;
            }
            finally
            {
                Release(devices);
            }
        }

        private static string DefaultFor(IMMDeviceEnumerator enumerator, int role)
        {
            IMMDevice device;
            if (enumerator.GetDefaultAudioEndpoint(Capture, role, out device) != 0 || device == null)
                return null;
            try
            {
                string id;
                return device.GetId(out id) == 0 ? id : null;
            }
            finally
            {
                Release(device);
            }
        }

        private static bool SetDefault(string deviceId, int role)
        {
            object client = null;
            try
            {
                client = new PolicyConfigClientCom();
                return ((IPolicyConfig)client).SetDefaultEndpoint(deviceId, role) == 0;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                Release(client);
            }
        }

        private static string FriendlyName(IMMDevice device)
        {
            IPropertyStore store;
            if (device.OpenPropertyStore(0, out store) != 0 || store == null)
                return null;
            try
            {
                var key = new PropertyKey { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 14 };
                PropVariant value;
                if (store.GetValue(ref key, out value) != 0)
                    return null;
                try
                {
                    return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;   // VT_LPWSTR
                }
                finally
                {
                    PropVariantClear(ref value);
                }
            }
            finally
            {
                Release(store);
            }
        }

        private void Note(string text)
        {
            if (text == _lastNote)
                return;
            _lastNote = text;
            try
            {
                string path = AppPaths.LogPath("microphone.log");
                if (File.Exists(path) && new FileInfo(path).Length > 131072)
                    File.WriteAllText(path, string.Empty);
                File.AppendAllText(path, DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }

        private static void Release(object com)
        {
            if (com != null && Marshal.IsComObject(com))
            {
                try { Marshal.ReleaseComObject(com); }
                catch (Exception) { }
            }
        }

        // ---- Windows sound interfaces ----------------------------------------------------------

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant value);

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid FormatId;
            public int PropertyId;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Pointer;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom
        {
        }

        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        private class PolicyConfigClientCom
        {
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid interfaceId, int context, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }

        /// <summary>
        /// The interface Windows' own sound settings use to choose the default device. Microsoft
        /// never published it, but it has been the same since Windows 7 and every device-switching
        /// tool relies on it. Only SetDefaultEndpoint is used; the others hold its place in the table.
        /// </summary>
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string device, IntPtr format);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string device, int isDefault, IntPtr format);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string device);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string device, IntPtr endpointFormat, IntPtr mixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string device, int isDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string device, IntPtr period);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string device, IntPtr mode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string device, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string device, int fxStore, IntPtr key, IntPtr value);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string device, int fxStore, IntPtr key, IntPtr value);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string device, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string device, int visible);
        }
    }
}
