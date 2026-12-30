using System;
using System.IO;

namespace Gaffer.App
{
    /// <summary>
    /// Keeps one entry called "Studio Display" in the Start menu, so the app can be found and
    /// started by name like any other.
    ///
    /// Done by the app itself at start rather than by an installer, because only a program the
    /// user (or Windows) started writes into the user's real Start menu folder.
    /// </summary>
    public static class StartMenu
    {
        public static void Ensure()
        {
            // The shortcut is made through an old Windows helper that wants a thread of its own kind.
            var thread = new System.Threading.Thread(Make) { IsBackground = true };
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join(5000);
        }

        private static void Make()
        {
            try
            {
                string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string path = Path.Combine(programs, AppPaths.ProductName + ".lnk");
                string host = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    @"WindowsPowerShell\v1.0\powershell.exe");
                string arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File \""
                                   + AppPaths.LauncherPath + "\"";

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                    return;
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic shortcut = shell.CreateShortcut(path);
                if (!File.Exists(path) || !string.Equals((string)shortcut.Arguments, arguments, StringComparison.OrdinalIgnoreCase))
                {
                    shortcut.TargetPath = host;
                    shortcut.Arguments = arguments;
                    shortcut.WorkingDirectory = AppPaths.InstallDirectory;
                    shortcut.Description = "Lid, brightness, camera and microphone for the Apple screen";
                    shortcut.WindowStyle = 7;
                    string icon = Path.Combine(AppPaths.InstallDirectory, "StudioDisplay.ico");
                    if (File.Exists(icon))
                        shortcut.IconLocation = icon;
                    shortcut.Save();
                }

                // This app is the old "Studio Lid" under its new name: its Start menu entry goes,
                // so the old one is not started beside the new one by mistake. The old program
                // itself is left where it is.
                string old = Path.Combine(programs, "Studio Lid.lnk");
                if (File.Exists(old))
                    File.Delete(old);
            }
            catch (Exception)
            {
                // A missing Start menu entry must never stop the app.
            }
        }
    }
}
