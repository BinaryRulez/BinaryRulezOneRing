using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace BinaryRulezOneRing.Apps
{
    [DataContract]
    internal sealed class CatalogFile
    {
        [DataMember(Name = "apps")] public List<AppEntry> Apps { get; set; }
    }

    /// <summary>One line of apps.json: an app of the BinaryRulez account, and how to install it.</summary>
    [DataContract]
    internal sealed class AppEntry
    {
        /// <summary>Also the name of its repository.</summary>
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "exe")] public string Exe { get; set; }
        [DataMember(Name = "folder")] public string Folder { get; set; }
        /// <summary>Makes the downloaded exe install itself without any question.</summary>
        [DataMember(Name = "args")] public string Arguments { get; set; }
        /// <summary>When its installer does not start it: the arguments that start it without opening its window.</summary>
        [DataMember(Name = "start")] public string Start { get; set; }
        /// <summary>Installed for the whole computer.</summary>
        [DataMember(Name = "admin")] public bool Admin { get; set; }
        /// <summary>Launching it again opens its window. The others only have their icon.</summary>
        [DataMember(Name = "window")] public bool HasWindow { get; set; }
        /// <summary>The hardware it is made for (see <see cref="Machine"/>), or null.</summary>
        [DataMember(Name = "needs")] public string Needs { get; set; }
        [DataMember(Name = "fr")] public string French { get; set; }
        [DataMember(Name = "en")] public string English { get; set; }

        /// <summary>Found on GitHub, not in apps.json: installed with the habits shared by all the apps.</summary>
        public bool Discovered { get; set; }

        public string Description => Texts.T(French, English);
        public string RepositoryUrl => "https://github.com/" + AppInfo.RepositoryOwner + "/" + Id;
        public string InstalledFolder => Folder == null ? Path.GetDirectoryName(InstalledExe) : Environment.ExpandEnvironmentVariables(Folder);
        public string InstalledExe => Folder == null ? Discovery.FindInstalled(Exe) : Path.Combine(InstalledFolder, Exe);

        public bool IsValid =>
            Id != null && Regex.IsMatch(Id, @"\A\w[\w.-]*\z") && !string.IsNullOrWhiteSpace(Name)
            && Exe != null && Regex.IsMatch(Exe, @"\A\w[\w.-]*\.exe\z")
            && Folder != null && Regex.IsMatch(Folder, @"\A%(LOCALAPPDATA|ProgramFiles)%(\\\w[\w -]*)+\z")
            && French != null && English != null;
    }

    /// <summary>
    /// The list of apps. The one on GitHub wins, so that a new app shows up without a new version of this program.
    /// The projects that are not in it yet are added by <see cref="Discovery"/>.
    /// </summary>
    internal static class Catalog
    {
        private const string Url = "https://raw.githubusercontent.com/" + AppInfo.RepositoryOwner + "/" + AppInfo.RepositoryName + "/main/apps.json";

        public static List<AppEntry> BuiltIn()
        {
            using (var stream = typeof(Catalog).Assembly.GetManifestResourceStream("apps.json"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return Parse(reader.ReadToEnd());
        }

        /// <summary>The list on GitHub, or the built-in one when it cannot be read.</summary>
        public static List<AppEntry> Listed()
        {
            try { return Parse(Web.GetText(Url)); }
            catch (Exception) { return BuiltIn(); }
        }

        /// <summary>The new projects first, then the list.</summary>
        public static List<AppEntry> Latest()
        {
            var listed = Listed();
            var all = Discovery.Find(listed.Select(a => a.Id), Web.GetText).Concat(listed).ToList();
            foreach (var app in all) UI.Pictures.Fetch(app);
            return all;
        }

        public static List<AppEntry> Parse(string json)
        {
            var serializer = new DataContractJsonSerializer(typeof(CatalogFile));
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json.TrimStart('\uFEFF'))))
            {
                var apps = ((CatalogFile)serializer.ReadObject(stream)).Apps?.Where(a => a.IsValid).ToList();
                if (apps == null || apps.Count == 0) throw new InvalidDataException("apps.json has no app.");
                return apps;
            }
        }
    }
}
