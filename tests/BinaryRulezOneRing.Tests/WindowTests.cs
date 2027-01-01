using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BinaryRulezOneRing.Apps;
using BinaryRulezOneRing.Tray;
using BinaryRulezOneRing.UI;
using Xunit;

namespace BinaryRulezOneRing.Tests
{
    public class WindowTests
    {
        /// <summary>Windows Forms needs a thread of its own kind. Pictures go to the folder in ONERING_PICTURES, if any.</summary>
        private static void InWindow(Action<MainForm, Ring, FakeComputer> test, float zoom = 1, string language = "fr")
        {
            Exception error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Texts.Use(language);
                    var computer = new FakeComputer();
                    foreach (var id in new[] { "CapsAccents", "HorusTray", "MAJ-3-Clics", "QuickFPS" }) computer.Installed[id] = new Version(1, 2, 0);
                    foreach (var id in new[] { "ClaudeUtilisation", "DesertEagle" }) computer.Installed[id] = new Version(1, 1, 0);
                    computer.Lacking.Add("klim");
                    var ring = new Ring(computer, Catalog.BuiltIn());
                    using (var window = new MainForm(ring, zoom))
                    {
                        window.Location = new Point(0, 0);
                        window.Show();
                        Wait(ring.Check(Catalog.BuiltIn));
                        test(window, ring, computer);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new Xunit.Sdk.XunitException(error.ToString());
        }

        private static void Wait(Task task)
        {
            while (!task.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
            task.GetAwaiter().GetResult();
            Application.DoEvents();
        }

        private static void Photograph(Form window, string name)
        {
            Application.DoEvents();
            string folder = Environment.GetEnvironmentVariable("ONERING_PICTURES");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            using (var picture = new Bitmap(window.Width, window.Height))
            {
                window.DrawToBitmap(picture, new Rectangle(Point.Empty, window.Size));
                picture.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
            }
        }

        private static IEnumerable<Control> All(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => All(c).Concat(new[] { c }));
        private static AppRow Row(MainForm window, string name) => All(window).OfType<AppRow>().Single(r => r.Text == name);

        [Theory]
        [InlineData(1f, "fr"), InlineData(1.5f, "fr"), InlineData(1.5f, "en")]
        public void Shows_the_apps(float zoom, string language) => InWindow((window, ring, computer) =>
        {
            string name = language + "-" + zoom * 100;
            Photograph(window, "fenetre-" + name);
            ring.Apps[1].Step = Step.Downloading;
            ring.Apps[1].Progress = 0.6f;
            ring.Apps[2].Step = Step.Waiting;
            ring.Apps[3].Error = Texts.T("Échec : autorisation refusée", "Failed: permission denied");
            window.RefreshAll();
            Photograph(window, "travail-" + name);
        }, zoom, language);

        [Theory]
        [InlineData(1f), InlineData(1.5f)]
        public void Can_be_stretched_in_height(float zoom) => InWindow((window, ring, computer) =>
        {
            var list = All(window).OfType<Panel>().Single(p => p.AutoScroll);
            var check = All(window).OfType<FlatButton>().Single(b => b.Text == "Rechercher à nouveau");
            int width = window.Width, height = window.ClientSize.Height, listHeight = list.Height, footer = height - check.Bottom;
            foreach (int wanted in new[] { 560, 700 }) // the screen of the test machine is not higher
            {
                window.Size = new Size(width + 200, window.Height - window.ClientSize.Height + wanted);
                Application.DoEvents();
                Assert.Equal(width, window.Width);
                Assert.Equal(listHeight + window.ClientSize.Height - height, list.Height);
                Assert.Equal(footer, window.ClientSize.Height - check.Bottom);
                Assert.Equal(wanted, window.ClientSize.Height);
                Photograph(window, "hauteur-" + zoom * 100 + "-" + wanted);
            }
            window.Height = 10;
            Assert.InRange(list.Height, Row(window, "Split").Height * 2, height);

            using (var usual = new MainForm(ring, 0.5f))
            using (var tall = new MainForm(ring, 0.5f, 1200))
            {
                Assert.Equal(600, tall.ClientSize.Height);
                Assert.InRange(Row(tall, "Split").Width, Row(usual, "Split").Width + 1, 300); // everything fits: no scroll bar
            }
        }, zoom);

        [Fact]
        public void Offers_the_right_action() => InWindow((window, ring, computer) =>
        {
            Assert.Equal("Installer", Row(window, "Split").Button.Text);
            Assert.Equal("Mettre à jour", Row(window, "DesertEagle").Button.Text);
            Assert.Equal("1.1.0 → 1.2.0", Row(window, "DesertEagle").Versions);
            Assert.Equal("Ouvrir", Row(window, "QuickFPS").Button.Text);
            Assert.Equal("Installé", Row(window, "HorusTray").Button.Text);
            Assert.False(Row(window, "HorusTray").Button.Enabled);
            Assert.Equal("8 à installer · 2 à mettre à jour", MainForm.Summary(ring));

            List<AppState> asked = null;
            window.InstallAsked += states => asked = states;
            Row(window, "Split").Button.PerformClick();
            Assert.Equal("Split", Assert.Single(asked).App.Id);
            All(window).OfType<FlatButton>().Single(b => b.Text == "Tout installer (8)").PerformClick();
            Assert.Equal(8, asked.Count);
            Wait(ring.Install(asked.Concat(ring.Outdated)));
            Assert.Equal("Tout est installé et à jour.", MainForm.Summary(ring));
            Photograph(window, "tout-installe");
        });

        [Fact]
        public void The_menu_offers_the_same_actions() => InWindow((window, ring, computer) =>
        {
            window.Hide();
            using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var tray = new TrayApplication(new Settings(), ring, exit, show))
            {
                tray.FillMenu();
                var texts = tray.Menu.Items.Cast<ToolStripItem>().Select(i => i.Text).ToList();
                Assert.Contains("Tout installer (8)", texts);
                Assert.Contains("Tout mettre à jour (2)", texts);
                var one = tray.Menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Installer");
                Assert.Equal(9, one.DropDownItems.Count); // the mouse too
                string folder = Environment.GetEnvironmentVariable("ONERING_PICTURES");
                if (string.IsNullOrEmpty(folder)) return;
                Directory.CreateDirectory(folder);
                tray.Menu.Show(new Point(20, 20));
                one.ShowDropDown();
                Application.DoEvents();
                foreach (var menu in new[] { (Name: "menu", Strip: (ToolStripDropDown)tray.Menu), (Name: "menu-installer", Strip: one.DropDown) })
                    using (var picture = new Bitmap(menu.Strip.Width, menu.Strip.Height))
                    {
                        menu.Strip.DrawToBitmap(picture, new Rectangle(Point.Empty, menu.Strip.Size));
                        picture.Save(Path.Combine(folder, menu.Name + ".png"), ImageFormat.Png);
                    }
                tray.Menu.Close();
            }
        });

        [Fact]
        public void The_icon_of_the_tray_is_in_the_exe()
        {
            using (var icon = Pictures.RingIcon(16)) Assert.Equal(16, icon.Width);
        }
    }
}
