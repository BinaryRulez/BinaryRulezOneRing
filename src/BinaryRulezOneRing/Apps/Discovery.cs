using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using BinaryRulezOneRing.Setup;
using Microsoft.Win32;

namespace BinaryRulezOneRing.Apps
{
    [DataContract]
    internal sealed class GitHubRepository
    {
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "description")] public string Description { get; set; }
        [DataMember(Name = "fork")] public bool Fork { get; set; }
        [DataMember(Name = "archived")] public bool Archived { get; set; }
    }

    /// <summary>
    /// Finds the projects of the account that apps.json does not know yet and that have a Windows program to install.
    /// They follow the habits of the others: an exe in the latest release with its checksum, which installs itself
    /// with "--install --quiet" and registers in "Installed apps".
    /// </summary>
    internal static class Discovery
    {
        private const string Api = "https://api.github.com/", Publisher = AppInfo.Publisher;
        private static List<AppEntry> _last = new List<AppEntry>();

        /// <summary>The last search could not be done: GitHub answers 60 questions an hour.</summary>
        public static bool Failed { get; private set; }

        /// <param name="known">The names of the projects that need no search.</param>
        /// <param name="get">Reads a page.</param>
        public static List<AppEntry> Find(IEnumerable<string> known, Func<string, string> get)
        {
            var skip = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase) { AppInfo.RepositoryName };
            try
            {
                var repositories = Read<List<GitHubRepository>>(get(Api + "users/" + AppInfo.RepositoryOwner + "/repos?per_page=100&sort=created"));
                _last = repositories.Where(r => !r.Fork && !r.Archived && !skip.Contains(r.Name)).Select(r => Examine(r, get)).Where(a => a != null).ToList();
                Failed = false;
            }
            catch (Exception) { Failed = true; } // what was found before is kept
            return _last.Where(a => !skip.Contains(a.Id)).ToList();
        }

        private static AppEntry Examine(GitHubRepository repository, Func<string, string> get)
        {
            GitHubRelease release;
            try { release = Updater.ParseRelease(get(Api + "repos/" + AppInfo.RepositoryOwner + "/" + repository.Name + "/releases/latest")); }
            catch (Exception ex) when (Web.IsNotFound(ex)) { return null; } // nothing published
            if (release.Version == null || release.Assets == null) return null;

            // The same exe is often there twice, once with the version in its name.
            var exes = release.Assets.Select(a => a.Name).Where(n => Regex.IsMatch(n, @"\A\w[\w.-]*\.exe\z", RegexOptions.IgnoreCase) && !Regex.IsMatch(n, @"\d+\.\d+")).ToList();
            string exe = exes.FirstOrDefault(n => string.Equals(n, repository.Name + ".exe", StringComparison.OrdinalIgnoreCase)) ?? exes.FirstOrDefault();
            if (exe == null || release.FindAsset(Updater.ChecksumAssetName) == null && release.FindAsset(exe + ".sha256") == null) return null;

            string description = string.IsNullOrWhiteSpace(repository.Description) ? null : repository.Description.Trim();
            return new AppEntry
            {
                Id = repository.Name, Name = repository.Name, Exe = exe, Arguments = "--install --quiet", HasWindow = true, Discovered = true,
                French = description ?? "Nouvel utilitaire BinaryRulez", English = description ?? "New BinaryRulez app",
            };
        }

        /// <summary>Where "Installed apps" says that this exe is, or the usual place.</summary>
        public static string FindInstalled(string exe)
        {
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (var list = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                        foreach (string name in list?.GetSubKeyNames() ?? new string[0])
                            using (var entry = list.OpenSubKey(name))
                            {
                                if (entry?.GetValue("Publisher") as string != Publisher) continue;
                                string icon = Regex.Replace(entry.GetValue("DisplayIcon") as string ?? "", @",-?\d+$", "").Trim('"');
                                if (icon.EndsWith("\\" + exe, StringComparison.OrdinalIgnoreCase)) return icon;
                            }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Path.GetFileNameWithoutExtension(exe), exe);
        }

        private static T Read<T>(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json))) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
    }
}
