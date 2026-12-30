using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace Gaffer.App
{
    /// <summary>
    /// Start-at-sign-in through a Windows scheduled task of the user's own, the way the old
    /// Studio Lid app was started. No elevation is needed for one's own sign-in.
    ///
    /// A task rather than the Run key because the task starts the app again if it ever stops
    /// with an error, and the lid part must not stay away unnoticed.
    /// </summary>
    public static class AutoStart
    {
        public const string TaskName = AppPaths.ProductName;

        private static DateTime _checkedAt = DateTime.MinValue;
        private static bool _cached;

        public static bool IsEnabled
        {
            get
            {
                if ((DateTime.UtcNow - _checkedAt).TotalSeconds > 30)
                {
                    _cached = Query();
                    _checkedAt = DateTime.UtcNow;
                }
                return _cached;
            }
        }

        public static void Enable()
        {
            if (Exists())
                Run("/change /tn \"" + TaskName + "\" /enable");
            else
                Create();
            _checkedAt = DateTime.MinValue;
        }

        public static void Disable()
        {
            if (Exists())
                Run("/change /tn \"" + TaskName + "\" /disable");
            _checkedAt = DateTime.MinValue;
        }

        public static void Set(bool enabled)
        {
            if (enabled) Enable();
            else Disable();
        }

        private static bool Exists()
        {
            string output;
            return Run("/query /tn \"" + TaskName + "\"", out output) == 0;
        }

        /// <summary>True when the task exists and is not switched off. Reads the XML: its words do not change with the Windows language.</summary>
        private static bool Query()
        {
            string xml;
            if (Run("/query /tn \"" + TaskName + "\" /xml", out xml) != 0 || string.IsNullOrEmpty(xml))
                return false;

            int start = xml.IndexOf("<Settings>", StringComparison.OrdinalIgnoreCase);
            int end = xml.IndexOf("</Settings>", StringComparison.OrdinalIgnoreCase);
            if (start < 0 || end < start)
                return true;
            return xml.Substring(start, end - start).IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static void Create()
        {
            string file = Path.Combine(Path.GetTempPath(), "studio-display-task.xml");
            try
            {
                File.WriteAllText(file, BuildXml(), Encoding.Unicode);
                Run("/create /tn \"" + TaskName + "\" /xml \"" + file + "\" /f");
            }
            catch (Exception)
            {
            }
            finally
            {
                try { File.Delete(file); }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// Launches through the signed PowerShell host, hidden. If the app ends with an error the
        /// task starts it again after a minute, up to ten times.
        /// </summary>
        private static string BuildXml()
        {
            WindowsIdentity me = WindowsIdentity.GetCurrent();
            string host = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            string arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File \""
                               + AppPaths.LauncherPath + "\"";

            var xml = new StringBuilder();
            xml.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
            xml.AppendLine("<Task version=\"1.3\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
            xml.AppendLine("  <RegistrationInfo><Description>Studio Display: lid, brightness, camera and microphone for the Apple screen.</Description></RegistrationInfo>");
            xml.AppendLine("  <Principals><Principal id=\"Author\"><UserId>" + me.User.Value + "</UserId><LogonType>InteractiveToken</LogonType></Principal></Principals>");
            xml.AppendLine("  <Settings>");
            xml.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
            xml.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
            xml.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
            xml.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
            xml.AppendLine("    <RestartOnFailure><Count>10</Count><Interval>PT1M</Interval></RestartOnFailure>");
            xml.AppendLine("    <StartWhenAvailable>true</StartWhenAvailable>");
            xml.AppendLine("  </Settings>");
            xml.AppendLine("  <Triggers><LogonTrigger><UserId>" + SecurityElement.Escape(me.Name) + "</UserId></LogonTrigger></Triggers>");
            xml.AppendLine("  <Actions Context=\"Author\"><Exec>");
            xml.AppendLine("    <Command>" + SecurityElement.Escape(host) + "</Command>");
            xml.AppendLine("    <Arguments>" + SecurityElement.Escape(arguments) + "</Arguments>");
            xml.AppendLine("    <WorkingDirectory>" + SecurityElement.Escape(AppPaths.InstallDirectory) + "</WorkingDirectory>");
            xml.AppendLine("  </Exec></Actions>");
            xml.AppendLine("</Task>");
            return xml.ToString();
        }

        private static int Run(string arguments)
        {
            string output;
            return Run(arguments, out output);
        }

        private static int Run(string arguments, out string output)
        {
            output = null;
            try
            {
                var info = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe"),
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process process = Process.Start(info))
                {
                    output = process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(8000))
                        return -1;
                    return process.ExitCode;
                }
            }
            catch (Exception)
            {
                return -1;
            }
        }
    }
}
