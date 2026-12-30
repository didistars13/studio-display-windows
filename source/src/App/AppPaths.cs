using System;
using System.IO;
using System.Reflection;

namespace Gaffer.App
{
    /// <summary>
    /// Single place that knows where Studio Display keeps its files.
    ///
    /// Everything lives in one folder beside the program (app, settings, camera part), so the
    /// whole thing can be looked at, copied or removed as one piece.
    /// </summary>
    public static class AppPaths
    {
        public const string ProductName = "Studio Display";

        /// <summary>Name without a space, for registry values, mutexes and task names.</summary>
        public const string ProductId = "StudioDisplay";

        /// <summary>Directory holding StudioDisplay.Core.dll and StudioDisplay.ps1.</summary>
        public static string InstallDirectory
        {
            get
            {
                string location = Assembly.GetExecutingAssembly().Location;
                return string.IsNullOrEmpty(location)
                    ? Environment.CurrentDirectory
                    : Path.GetDirectoryName(location);
            }
        }

        public static string SettingsDirectory
        {
            get { return InstallDirectory; }
        }

        public static string SettingsFilePath
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        public static string LauncherPath
        {
            get { return Path.Combine(InstallDirectory, "StudioDisplay.ps1"); }
        }

        /// <summary>The camera part (Python) sits beside the app folder.</summary>
        public static string CameraDirectory
        {
            get { return Path.Combine(Path.GetDirectoryName(InstallDirectory) ?? InstallDirectory, "camera"); }
        }

        public static string LogPath(string name)
        {
            return Path.Combine(InstallDirectory, name);
        }

        public static void EnsureSettingsDirectory()
        {
            Directory.CreateDirectory(SettingsDirectory);
        }
    }
}
