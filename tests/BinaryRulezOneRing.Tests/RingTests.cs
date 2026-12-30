using System;
using System.Linq;
using System.Threading.Tasks;
using BinaryRulezOneRing.Apps;
using Xunit;

namespace BinaryRulezOneRing.Tests
{
    public class RingTests
    {
        private readonly FakeComputer _computer = new FakeComputer();
        private readonly Ring _ring;

        public RingTests() { _ring = new Ring(_computer, Catalog.BuiltIn()); }

        private Task Check() => _ring.Check(Catalog.BuiltIn);
        private AppState App(string id) => _ring.Apps.Single(a => a.App.Id == id);

        [Fact]
        public async Task Installs_everything_with_a_single_question_from_Windows()
        {
            await Check();
            Assert.Equal(15, _ring.Missing.Count);
            var done = await _ring.Install(_ring.Missing);
            Assert.Equal(15, done.Count);
            Assert.Empty(_ring.Missing);
            Assert.False(_ring.Busy);
            Assert.Single(_computer.Log, l => l == "admin:LenovoPowerSwitch,MAJ-3-Clics,QuickFPS");
            Assert.Equal(13, _computer.Log.Count);
        }

        [Fact]
        public async Task Leaves_out_apps_made_for_other_hardware_unless_asked()
        {
            _computer.Lacking.Add("lenovo");
            await Check();
            Assert.DoesNotContain(App("LenovoPowerSwitch"), _ring.Missing);
            Assert.True(App("LenovoPowerSwitch").CanInstall);
            Assert.Single(await _ring.Install(new[] { App("LenovoPowerSwitch") }));
        }

        [Fact]
        public async Task Updates_only_what_is_late()
        {
            _computer.Installed["Split"] = new Version(1, 0, 0);
            _computer.Installed["MemWatch"] = new Version(1, 2, 0);
            await Check();
            Assert.Equal("Split", Assert.Single(_ring.Outdated).App.Id);
            await _ring.Install(_ring.Outdated);
            Assert.Equal(new[] { "Split" }, _computer.Log);
            Assert.Equal(new Version(1, 2, 0), App("Split").Installed);
        }

        [Fact]
        public async Task A_failure_does_not_stop_the_others()
        {
            _computer.Broken.Add("HorusTray");
            _computer.Refuse = true;
            await Check();
            Assert.Equal(11, (await _ring.Install(_ring.Missing)).Count);
            Assert.Contains("panne", App("HorusTray").Error);
            Assert.NotNull(App("QuickFPS").Error);
            Assert.True(App("HorusTray").CanInstall); // can be tried again
        }

        [Fact]
        public async Task Without_the_Internet_nothing_is_offered_and_nothing_breaks()
        {
            _computer.Offline = true;
            _computer.Installed["Split"] = new Version(1, 0, 0);
            await Check();
            Assert.True(_ring.Offline);
            Assert.Empty(_ring.Missing);
            Assert.Equal(new Version(1, 0, 0), App("Split").Installed);
        }

        [Fact]
        public async Task A_new_app_of_the_catalog_shows_up()
        {
            var one = Catalog.Parse("{\"apps\":[{\"id\":\"Split\",\"name\":\"Split\",\"exe\":\"Split.exe\",\"folder\":\"%LOCALAPPDATA%\\\\Programs\\\\Split\",\"fr\":\"a\",\"en\":\"b\"}]}");
            var ring = new Ring(_computer, one);
            await ring.Check(Catalog.BuiltIn);
            Assert.Equal(15, ring.Apps.Count);
        }

        [Fact]
        public async Task Uninstalls()
        {
            _computer.Installed["Split"] = new Version(1, 2, 0);
            await Check();
            await _ring.Uninstall(App("Split"));
            Assert.Null(App("Split").Installed);
            Assert.Null(App("Split").Error);
        }

        [Fact]
        public void The_catalog_is_complete()
        {
            var apps = Catalog.BuiltIn();
            Assert.Equal(15, apps.Count);
            Assert.Equal(15, apps.Select(a => a.Id).Distinct().Count());
            foreach (var app in apps)
            {
                Assert.Equal(app.Admin, app.Folder.StartsWith("%ProgramFiles%"));
                Assert.Contains("apps." + app.Id + ".png", typeof(Catalog).Assembly.GetManifestResourceNames());
            }
        }

        [Theory]
        [InlineData("../evil", "a.exe", @"%LOCALAPPDATA%\Programs\a")]
        [InlineData("a", @"..\a.exe", @"%LOCALAPPDATA%\Programs\a")]
        [InlineData("a", "a.exe", @"C:\Windows")]
        [InlineData("a", "a.exe", @"%LOCALAPPDATA%\..\a")]
        public void Refuses_strange_catalog_lines(string id, string exe, string folder) =>
            Assert.False(new AppEntry { Id = id, Name = "a", Exe = exe, Folder = folder, French = "a", English = "a" }.IsValid);

        [Fact]
        public void Reads_the_names_given_to_the_administrator_part()
        {
            Assert.Equal("QuickFPS,MAJ-3-Clics", CommandLine.Parse(new[] { "--apps", "QuickFPS,MAJ-3-Clics" }).Apps);
            Assert.Null(CommandLine.Parse(new[] { "--install", "--silent" }).Apps);
        }
    }
}
