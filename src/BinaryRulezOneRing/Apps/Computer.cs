using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using BinaryRulezOneRing.Setup;
using static BinaryRulezOneRing.Texts;

namespace BinaryRulezOneRing.Apps
{
    /// <summary>What the ring reads and changes outside of itself. Every method may be slow. Replaced in the tests.</summary>
    internal class Computer
    {
        private const int InstallerMs = 180000;

        public virtual bool Has(string need) => Machine.Has(need);

        public virtual Version InstalledVersion(AppEntry app)
        {
            try
            {
                if (!File.Exists(app.InstalledExe)) return null;
                return Updater.ParseVersion(FileVersionInfo.GetVersionInfo(app.InstalledExe).FileVersion);
            }
            catch (IOException) { return null; } // being replaced
        }

        public virtual bool IsRunning(AppEntry app)
        {
            var found = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app.Exe));
            foreach (var process in found) process.Dispose();
            return found.Length > 0;
        }

        /// <summary>Null when the app has no release.</summary>
        public virtual Version LatestVersion(AppEntry app)
        {
            try
            {
                var tag = Regex.Match(Web.RedirectOf(app.RepositoryUrl + "/releases/latest") ?? "", @"/tag/v([\d.]+)$");
                return tag.Success ? Updater.ParseVersion(tag.Groups[1].Value) : null;
            }
            catch (Exception ex) when (Web.IsNotFound(ex)) { return null; }
        }

        /// <summary>Installs or updates one app.</summary>
        /// <param name="progress">Share of the download, then null while the app installs itself.</param>
        public virtual void Install(AppEntry app, Version version, Action<float?> progress)
        {
            string folder = CreateWorkFolder();
            try
            {
                string exe = Path.Combine(folder, app.Exe), release = app.RepositoryUrl + "/releases/download/v" + version.ToString(3) + "/";
                Web.Download(release + app.Exe, exe, share => progress(share));
                string expected = PublishedChecksum(release, app.Exe);
                if (!string.Equals(expected, Sha256(exe), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(T("le fichier téléchargé est abîmé", "the downloaded file is damaged"));

                progress(null);
                int code = Run(exe, app.Arguments, InstallerMs);
                if (code != 0) throw new InvalidOperationException(T("son installateur a échoué, code ", "its installer failed, code ") + code);
                // The habits of a new project are not known: its installer may ask for administrator rights and end before the work is done.
                for (int i = 0; app.Discovered && i < 120 && !(InstalledVersion(app) >= version); i++) Thread.Sleep(500);
                if (!string.IsNullOrEmpty(app.Start)) Installer.Launch(app.InstalledExe, app.Start);
            }
            finally { DeleteFolder(folder); }
        }

        /// <summary>Installs the apps that need administrator rights: Windows asks only once for all of them.</summary>
        /// <returns>False if the user said no.</returns>
        public virtual bool InstallAsAdministrator(AppEntry[] apps)
        {
            try
            {
                var start = new ProcessStartInfo(Installer.CurrentExePath, "--apps " + string.Join(",", apps.Select(a => a.Id))) { UseShellExecute = true, Verb = "runas" };
                using (var process = Process.Start(start)) process.WaitForExit();
                return true; // what is installed now tells which ones worked
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; }
        }

        /// <summary>The other side of <see cref="InstallAsAdministrator"/>. Trusts nothing but the names it was given.</summary>
        /// <returns>The number of failures.</returns>
        public int InstallHere(string ids)
        {
            var wanted = ids.Split(',');
            int failures = 0;
            foreach (var app in Catalog.Listed().Where(a => wanted.Contains(a.Id)))
            {
                try { Install(app, LatestVersion(app), _ => { }); }
                catch (Exception) { failures++; }
            }
            return failures;
        }

        public virtual void Uninstall(AppEntry app)
        {
            string exe = app.InstalledExe, folder = app.InstalledFolder; // a new project is found through its entry, which is about to go
            Run(exe, "--uninstall --quiet --silent", InstallerMs);
            // A running exe cannot delete itself: the apps leave that to a command that may take a moment.
            for (int i = 0; i < 140 && File.Exists(exe); i++) Thread.Sleep(500);
            // Some apps try only once to remove their folder, which stays, empty, if an antivirus still holds a file.
            for (int i = 0; i < 40 && Directory.Exists(folder); i++)
            {
                try { Directory.Delete(folder, false); } // refuses if anything is left in it
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Thread.Sleep(250); }
            }
        }

        public virtual void Open(AppEntry app) => Installer.Launch(app.InstalledExe, null);

        // ---- Helpers ----

        public static bool IsAdministrator
        {
            get { using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }
        }

        /// <summary>With administrator rights, a folder that normal programs cannot write to: they could otherwise swap the exe before it runs.</summary>
        private static string CreateWorkFolder()
        {
            string name = AppInfo.Name + "-" + Guid.NewGuid().ToString("N");
            if (!IsAdministrator) return Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;

            var rights = new DirectorySecurity();
            rights.SetAccessRuleProtection(true, false);
            foreach (var group in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                rights.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(group, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return Directory.CreateDirectory(Path.Combine(windows, "Temp", name), rights).FullName;
        }

        private static void DeleteFolder(string folder)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try { Directory.Delete(folder, true); return; }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Thread.Sleep(250); } // the exe has just stopped
            }
        }

        private static int Run(string exe, string arguments, int timeoutMs)
        {
            // Not started in its own folder: an app being uninstalled could then not delete it.
            using (var process = Process.Start(new ProcessStartInfo(exe, arguments ?? "") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }))
            {
                // Only the installer itself: the app that it starts stays open.
                if (!process.WaitForExit(timeoutMs)) throw new TimeoutException(T("son installateur ne répond pas", "its installer does not answer"));
                return process.ExitCode;
            }
        }

        private static string PublishedChecksum(string release, string exe)
        {
            string text;
            try { text = Web.GetText(release + Updater.ChecksumAssetName); }
            catch (Exception ex) when (Web.IsNotFound(ex)) { text = Web.GetText(release + exe + ".sha256"); }
            return Updater.FindChecksum(text, exe) ?? throw new InvalidDataException(T("sa somme de contrôle n'est pas publiée", "its checksum is not published"));
        }

        private static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }
    }
}
