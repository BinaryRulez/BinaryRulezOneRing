using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BinaryRulez;
using BinaryRulezOneRing.Apps;
using BinaryRulezOneRing.Setup;
using BinaryRulezOneRing.UI;
using static BinaryRulezOneRing.Texts;
using Timer = System.Windows.Forms.Timer;

namespace BinaryRulezOneRing.Tray
{
    internal sealed class TrayApplication : ApplicationContext
    {
        private const int DayMs = 24 * 3600 * 1000;
        private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

        private readonly Settings _settings;
        private readonly EventWaitHandle _exitEvent, _showEvent;
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly Icon _icon = Pictures.RingIcon(SystemInformation.SmallIconSize.Width);
        private readonly Timer _timer = new Timer { Interval = 200 };
        private readonly Ring _ring;
        private readonly UpdateMenu _updates;
        private readonly MainForm _window;
        private int _nextUpdateCheck = Environment.TickCount + 60000;
        private bool _closed;

        public TrayApplication(Settings settings, Ring ring, EventWaitHandle exitEvent, EventWaitHandle showEvent)
        {
            _settings = settings;
            _ring = ring;
            _exitEvent = exitEvent;
            _showEvent = showEvent;

            _window = new MainForm(_ring, FitZoom(), settings.WindowHeight) { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) };
            _window.HeightChosen += height => { _settings.WindowHeight = height; _settings.Save(); };
            _window.CheckAsked += Check;
            _window.InstallAsked += Install;
            _window.OpenAsked += Open;
            _window.UninstallAsked += UninstallApp;
            _window.PageAsked += state => Browse(state.App.RepositoryUrl);
            _window.VisibleChanged += (s, e) => { if (_window.Visible) Follow(); };
            _ring.Changed += ShowState;

            _tray.Icon = _icon;
            _tray.ContextMenuStrip = _menu;
            _updates = new UpdateMenu(_tray, AppInfo.Name, AppInfo.Version, FindUpdate, () => French)
            {
                Subject = () => T(" de l'Anneau", " of the ring"),
                Obstacle = () => _ring.Busy ? T("Attends la fin des installations en cours, puis réessaie.", "Wait for the current installations to finish, then try again.") : null,
            };
            _menu.Items.Add("…"); // an empty menu never opens
            _menu.Opening += (s, e) => { FillMenu(); e.Cancel = false; Follow(); };
            _tray.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) _window.Toggle(); };
            _timer.Tick += (s, e) => Tick();
        }

        /// <summary>The scaling of the screen, or less if the window would not fit.</summary>
        private static float FitZoom()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                return Math.Min(g.DpiX / 96f, Screen.PrimaryScreen.WorkingArea.Height / 700f);
        }

        public void Start(bool openWindow)
        {
            var handle = _window.Handle; // also makes the window able to receive calls before it is first shown
            ShowState();
            _tray.Visible = true;
            _timer.Start();
            Installer.EnableAutostart(); // launching the app again turns the automatic start back on
            if (openWindow) _window.BringUp(); // looks for the versions as well
            else Check();
            // An update leaves its installer in the temp folder; it is removed once that installer has finished.
            Task.Delay(TimeSpan.FromSeconds(20)).ContinueWith(_ => Updater.CleanupDownloads());
        }

        private void Tick()
        {
            if (_exitEvent.WaitOne(0)) // an installer or an update: the automatic start is kept
            {
                Shutdown();
                return;
            }
            if (_showEvent.WaitOne(0)) _window.BringUp();
            if (_settings.AutoUpdate && Environment.TickCount - _nextUpdateCheck > 0) CheckEveryDay();
        }

        private void ShowState()
        {
            string text = AppInfo.Name + "\n" + UI.MainForm.Summary(_ring);
            if (text.Length > 63) text = text.Substring(0, 62) + "…"; // the limit of Windows Forms
            if (_tray.Text != text) _tray.Text = text;
        }

        // ---- Apps ----

        private async void Follow()
        {
            if (DateTime.Now - _ring.LastCheck > Fresh) await _ring.Check(Catalog.Latest);
            else await _ring.Look();
        }

        private async void Check() => await _ring.Check(Catalog.Latest);

        private async void Install(List<AppState> states)
        {
            if (states.Count == 0) return;
            var done = await _ring.Install(states);
            if (_closed || _window.Visible) return; // the window already shows it
            var failed = states.Except(done).ToList();
            if (failed.Count > 0)
                _updates.Notify(AppInfo.Name, T("Échec : ", "Failed: ") + string.Join(", ", failed.Select(s => s.App.Name)), ToolTipIcon.Warning, _window.BringUp);
            else
                _updates.Notify(AppInfo.Name, T("En place : ", "Ready: ") + string.Join(", ", done.Select(s => s.App.Name)), ToolTipIcon.Info, _window.BringUp);
        }

        private async void Open(AppState state) => await _ring.Open(state);

        private async void UninstallApp(AppState state)
        {
            string question = T("Désinstaller " + state.App.Name + " ?\n\nSes réglages seront supprimés aussi.", "Uninstall " + state.App.Name + "?\n\nIts settings will be removed too.");
            if (MessageBox.Show(_window, question, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) await _ring.Uninstall(state);
        }

        private static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

        // ---- Menu ----

        internal ContextMenuStrip Menu => _menu;

        internal void FillMenu()
        {
            while (_menu.Items.Count > 0) _menu.Items[0].Dispose();
            List<AppState> missing = _ring.Missing, outdated = _ring.Outdated;
            _menu.Items.Add(Item(T("Ouvrir l'Anneau", "Open the ring"), false, _window.BringUp));
            _menu.Items.Add(new ToolStripSeparator());

            var installAll = Item(T("Tout installer", "Install all") + (missing.Count > 0 ? " (" + missing.Count + ")" : ""), false, () => Install(missing));
            installAll.Enabled = missing.Count > 0;
            _menu.Items.Add(installAll);
            var updateAll = Item(T("Tout mettre à jour", "Update all") + (outdated.Count > 0 ? " (" + outdated.Count + ")" : ""), false, () => Install(outdated));
            updateAll.Enabled = outdated.Count > 0;
            _menu.Items.Add(updateAll);
            _menu.Items.Add(AppMenu(T("Installer", "Install"), _ring.Apps.Where(a => a.CanInstall), s => Install(new List<AppState> { s })));
            _menu.Items.Add(AppMenu(T("Mettre à jour", "Update"), outdated, s => Install(new List<AppState> { s })));
            _menu.Items.Add(AppMenu(T("Ouvrir", "Open"), _ring.Apps.Where(a => a.Installed != null && !a.IsBusy && (a.App.HasWindow || !a.Running)), Open));

            _menu.Items.Add(new ToolStripSeparator());
            _updates.AddTo(_menu.Items);
            _menu.Items.Add(Item(T("Rechercher chaque jour", "Check every day"), _settings.AutoUpdate, () => { _settings.AutoUpdate = !_settings.AutoUpdate; _settings.Save(); }));
            _menu.Items.Add(SubMenu("Language / Langue", new[] { ("auto", T("Automatique", "Automatic")), ("fr", "Français"), ("en", "English") }
                .Select(l => Item(l.Item2, _settings.Language == l.Item1, () => SetLanguage(l.Item1)))));
            _menu.Items.Add(Item(AppInfo.Name + " " + AppInfo.VersionText + T(" sur GitHub", " on GitHub"), false, () => Browse(AppInfo.RepositoryUrl)));
            _menu.Items.Add(Item(T("Désinstaller…", "Uninstall…"), false, Uninstall));
            _menu.Items.Add(Item(T("Quitter", "Quit"), false, Quit));
        }

        private static ToolStripMenuItem AppMenu(string text, IEnumerable<AppState> states, Action<AppState> action)
        {
            var menu = SubMenu(text, states.Select(state =>
            {
                var item = Item(state.App.Name, false, () => action(state));
                item.Image = Pictures.Of(state);
                return item;
            }));
            menu.Enabled = menu.DropDownItems.Count > 0;
            return menu;
        }

        private static ToolStripMenuItem Item(string text, bool isChecked, Action action) =>
            new ToolStripMenuItem(text, null, (s, e) => action()) { Checked = isChecked };

        private static ToolStripMenuItem SubMenu(string text, IEnumerable<ToolStripMenuItem> items)
        {
            var menu = new ToolStripMenuItem(text);
            menu.DropDownItems.AddRange(items.ToArray<ToolStripItem>());
            return menu;
        }

        private void SetLanguage(string language)
        {
            _settings.Language = language;
            _settings.Save();
            Use(language);
            _window.RefreshAll();
            ShowState();
        }

        // ---- Updates ----

        /// <summary>Only an update of this program is announced: each app already announces its own.</summary>
        private async void CheckEveryDay()
        {
            _nextUpdateCheck = Environment.TickCount + DayMs;
            await _updates.Search(false);
            await _ring.Check(Catalog.Latest);
        }

        private static AppUpdate FindUpdate()
        {
            GitHubRelease release = Updater.GetLatestRelease();
            if (!Updater.IsNewer(release.Version, AppInfo.Version)) return null;
            // The new version closes this one through the exit event, installs itself and starts.
            return new AppUpdate(release.Version, () => Installer.Launch(Updater.Download(release), "--install"));
        }

        // ---- End ----

        private void Uninstall()
        {
            if (MessageBox.Show(Installer.ConfirmText, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _timer.Stop();
            _window.Hide();
            _tray.Visible = false;
            Installer.RemoveInstallation(); // the folder itself is deleted shortly after this process exits
            MessageBox.Show(Installer.DoneText, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Shutdown();
        }

        /// <summary>Closes, and does not start with the next session.</summary>
        private void Quit()
        {
            Installer.DisableAutostart();
            Shutdown();
        }

        private void Shutdown()
        {
            if (_closed) return;
            _closed = true;
            _timer.Stop();
            _window.Hide();
            _tray.Visible = false;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Shutdown();
                _timer.Dispose();
                _window.Dispose();
                _tray.Dispose();
                _updates.Dispose();
                _menu.Dispose();
                _icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
