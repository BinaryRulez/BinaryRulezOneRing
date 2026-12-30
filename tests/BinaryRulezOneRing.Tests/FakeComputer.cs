using System;
using System.Collections.Generic;
using System.Linq;
using BinaryRulezOneRing.Apps;

namespace BinaryRulezOneRing.Tests
{
    /// <summary>A computer where installing only changes a number.</summary>
    internal sealed class FakeComputer : Computer
    {
        public readonly Dictionary<string, Version> Installed = new Dictionary<string, Version>(), Latest = new Dictionary<string, Version>();
        public readonly HashSet<string> Broken = new HashSet<string>(), Lacking = new HashSet<string>();
        public readonly List<string> Log = new List<string>();
        public bool Refuse, Offline;

        public FakeComputer()
        {
            foreach (var app in Catalog.BuiltIn()) Latest[app.Id] = new Version(1, 2, 0);
        }

        public override bool Has(string need) => need == null || !Lacking.Contains(need);
        public override Version InstalledVersion(AppEntry app) => Installed.TryGetValue(app.Id, out var version) ? version : null;
        public override bool IsRunning(AppEntry app) => Installed.ContainsKey(app.Id);

        public override Version LatestVersion(AppEntry app)
        {
            if (Offline) throw new System.Net.WebException("no network");
            return Latest[app.Id];
        }

        public override void Install(AppEntry app, Version version, Action<float?> progress)
        {
            lock (Log) Log.Add(app.Id);
            progress(0.5f);
            progress(null);
            if (Broken.Contains(app.Id)) throw new InvalidOperationException("panne");
            lock (Log) Installed[app.Id] = version;
        }

        public override bool InstallAsAdministrator(AppEntry[] apps)
        {
            lock (Log)
            {
                Log.Add("admin:" + string.Join(",", apps.Select(a => a.Id)));
                if (Refuse) return false;
                foreach (var app in apps) Installed[app.Id] = Latest[app.Id];
                return true;
            }
        }

        public override void Uninstall(AppEntry app) => Installed.Remove(app.Id);
        public override void Open(AppEntry app) => Log.Add("open:" + app.Id);
    }
}
