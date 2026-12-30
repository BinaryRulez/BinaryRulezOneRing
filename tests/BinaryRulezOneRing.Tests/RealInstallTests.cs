using System;
using System.Diagnostics;
using System.IO;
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
            var ring = new Ring(new Computer(), Catalog.BuiltIn());
            var clock = Stopwatch.StartNew();
            await ring.Check(Catalog.BuiltIn);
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

            clock.Restart();
            await Task.WhenAll(ring.Apps.Select(ring.Uninstall));
            _output.WriteLine("Removed in " + clock.Elapsed);
            foreach (var a in ring.Apps.Where(a => Directory.Exists(a.App.InstalledFolder)))
                _output.WriteLine(a.App.Id + " leaves: " + string.Join(", ", Directory.GetFileSystemEntries(a.App.InstalledFolder, "*", SearchOption.AllDirectories)));
            foreach (var a in ring.Apps.Where(a => a.Error != null)) _output.WriteLine(a.App.Id + ": " + a.Error);
            Assert.All(ring.Apps, a => Assert.Null(a.Installed));
            Assert.Empty(ring.Apps.Where(a => Directory.Exists(a.App.InstalledFolder)).Select(a => a.App.Id));
            Assert.Empty(stopped);
        }
    }
}
