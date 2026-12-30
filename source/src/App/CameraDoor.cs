using System;
using System.IO;
using Microsoft.Win32;

namespace Gaffer.App
{
    /// <summary>
    /// Tells Windows that our camera exists, so call programs list it.
    ///
    /// The camera is the small library StudioDisplay.Camera.dll beside the app. Entering it for
    /// this user only needs no administrator and touches nothing other users or Windows itself
    /// rely on; taking the entry out again removes the camera completely.
    /// </summary>
    public static class CameraDoor
    {
        public const string ClassId = "{B1DC591C-5174-4FD7-B032-2E4A573C2062}";

        /// <summary>The list Windows keeps of things that are cameras.</summary>
        private const string CameraCategory = "{860BB310-5D01-11d0-BD3B-00A0C911CE86}";

        private const string ClassKey = @"Software\Classes\CLSID\" + ClassId;
        private const string ListKey = @"Software\Classes\CLSID\" + CameraCategory + @"\Instance\" + ClassId;

        public static string LibraryPath
        {
            get { return Path.Combine(AppPaths.InstallDirectory, "StudioDisplay.Camera.dll"); }
        }

        private static string CodeBase
        {
            get { return "file:///" + LibraryPath.Replace('\\', '/'); }
        }

        /// <summary>True when Windows points at the library that is beside this app.</summary>
        public static bool IsRegistered
        {
            get
            {
                try
                {
                    using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                    using (RegistryKey server = root.OpenSubKey(ClassKey + @"\InprocServer32"))
                    using (RegistryKey listed = root.OpenSubKey(ListKey))
                    {
                        return server != null && listed != null
                            && string.Equals(server.GetValue("CodeBase") as string, CodeBase, StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// <summary>Enters the camera, for 64-bit and for 32-bit call programs alike.</summary>
        public static bool Register()
        {
            if (!File.Exists(LibraryPath))
                return false;
            try
            {
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
                    {
                        using (RegistryKey entry = root.CreateSubKey(ClassKey))
                            entry.SetValue(string.Empty, CameraFollowHost.CameraName);

                        // The library is written in C#, so Windows is pointed at the .NET runtime
                        // and told which library and which class in it to load.
                        using (RegistryKey server = root.CreateSubKey(ClassKey + @"\InprocServer32"))
                        {
                            server.SetValue(string.Empty, "mscoree.dll");
                            server.SetValue("ThreadingModel", "Both");
                            Describe(server);
                            using (RegistryKey version = server.CreateSubKey("1.0.0.0"))
                                Describe(version);
                        }

                        using (RegistryKey listed = root.CreateSubKey(ListKey))
                        {
                            listed.SetValue("FriendlyName", CameraFollowHost.CameraName);
                            listed.SetValue("CLSID", ClassId);
                        }
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void Unregister()
        {
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
                    {
                        root.DeleteSubKeyTree(ListKey, false);
                        root.DeleteSubKeyTree(ClassKey, false);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static void Describe(RegistryKey key)
        {
            key.SetValue("Class", "StudioDisplay.Camera.FollowCameraFilter");
            key.SetValue("Assembly", "StudioDisplay.Camera, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");
            key.SetValue("RuntimeVersion", "v4.0.30319");
            key.SetValue("CodeBase", CodeBase);
        }
    }
}
