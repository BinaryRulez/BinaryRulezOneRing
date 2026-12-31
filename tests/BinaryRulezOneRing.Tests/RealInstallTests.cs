using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using BinaryRulezOneRing.Apps;
using Xunit;
using Xunit.Abstractions;

namespace BinaryRulezOneRing.Tests
{
    /// <summary>Installs the published apps for real, then removes them. Only on a machine made for that: ONERING_REAL_INSTALL=1.</summary>
    public class RealInstallTests
    {
        private readonly ITestOutputHelper _output;

        public RealInstallTests(ITestOutputHelper output) { _output = output; }

        [Fact]
        public async Task Installs_starts_and_removes_every_app()
        {
            if (Environment.GetEnvironmentVariable("ONERING_REAL_INSTALL") != "1") return;
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            // Two of them, one with administrator rights, are left out of the list: they must be found on GitHub.
            var hidden = new[] { "Split", "QuickFPS" };
            var listed = Catalog.BuiltIn().Where(a => !hidden.Contains(a.Id)).ToList();
            var found = Discovery.Find(listed.Select(a => a.Id), GetWithToken);
            _output.WriteLine("Found: " + string.Join(", ", found.Select(a => a.Id + " (" + a.Exe + ")")));
            Assert.False(Discovery.Failed);
            Assert.All(hidden, id => Assert.Contains(found, a => a.Id == id));
            found.RemoveAll(a => !hidden.Contains(a.Id));

            var ring = new Ring(new Computer(), listed);
            var clock = Stopwatch.StartNew();
            await ring.Check(() => found.Concat(listed).ToList());
            Assert.Equal(Catalog.BuiltIn().Count, ring.Apps.Count);
            _output.WriteLine("Checked in " + clock.Elapsed);
            Assert.All(ring.Apps, a => Assert.True(a.CanInstall, a.App.Id + ": latest " + a.Latest + ", installed " + a.Installed));
            foreach (var need in new[] { "lenovo", "nvidia", "klim", "battery" }) _output.WriteLine("Has " + need + ": " + Machine.Has(need));

            clock.Restart();
            var done = await ring.Install(ring.Apps);
            _output.WriteLine("Installed in " + clock.Elapsed);
            await Task.Delay(4000);
            await ring.Look();
            foreach (var a in ring.Apps) _output.WriteLine(a.App.Id + ": " + a.Installed + (a.Running ? ", running" : ", not running") + (a.Error == null ? "" : ", " + a.Error));
            Assert.Equal(ring.Apps.Count, done.Count);
            Assert.All(ring.Apps, a => Assert.Equal(a.Latest, a.Installed));
            var stopped = ring.Apps.Where(a => !a.Running).Select(a => a.App.Id).ToList();

            // The work folders are cleaned up.
            foreach (var temp in new[] { Path.GetTempPath(), Environment.ExpandEnvironmentVariables(@"%SystemRoot%\Temp") })
                Assert.Empty(Directory.GetDirectories(temp, AppInfo.Name + "-*"));

            var folders = ring.Apps.ToDictionary(a => a.App.Id, a => a.App.InstalledFolder);
            Assert.EndsWith(@"Program Files\QuickFPS", folders["QuickFPS"]);
            clock.Restart();
            await Task.WhenAll(ring.Apps.Select(ring.Uninstall));
            _output.WriteLine("Removed in " + clock.Elapsed);
            foreach (var a in ring.Apps.Where(a => Directory.Exists(folders[a.App.Id])))
                _output.WriteLine(a.App.Id + " leaves: " + string.Join(", ", Directory.GetFileSystemEntries(folders[a.App.Id], "*", SearchOption.AllDirectories)));
            foreach (var a in ring.Apps.Where(a => a.Error != null)) _output.WriteLine(a.App.Id + ": " + a.Error);
            Assert.All(ring.Apps, a => Assert.Null(a.Installed));
            Assert.Empty(ring.Apps.Where(a => Directory.Exists(folders[a.App.Id])).Select(a => a.App.Id));
            Assert.Empty(stopped);
        }

        /// <summary>The machines of GitHub share their address, hence its 60 questions an hour.</summary>
        private static string GetWithToken(string url)
        {
            using (var client = new WebClient { Encoding = Encoding.UTF8 })
            {
                client.Headers[HttpRequestHeader.UserAgent] = AppInfo.Name;
                client.Headers[HttpRequestHeader.Authorization] = "Bearer " + Environment.GetEnvironmentVariable("ONERING_GITHUB_TOKEN");
                return client.DownloadString(url);
            }
        }
    }
}
