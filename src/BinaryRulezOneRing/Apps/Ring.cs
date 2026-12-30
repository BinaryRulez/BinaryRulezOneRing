using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static BinaryRulezOneRing.Texts;

namespace BinaryRulezOneRing.Apps
{
    internal enum Step { None, Waiting, Downloading, Installing, Removing }

    /// <summary>One app and where it stands on this computer.</summary>
    internal sealed class AppState
    {
        public AppState(AppEntry app) { App = app; }

        public AppEntry App { get; set; }
        public Version Installed { get; set; }
        /// <summary>Null as long as GitHub has not answered.</summary>
        public Version Latest { get; set; }
        public bool Running { get; set; }
        /// <summary>The hardware it is made for is here.</summary>
        public bool Suits { get; set; } = true;
        public Step Step { get; set; }
        /// <summary>Share of the download, from 0 to 1.</summary>
        public float Progress { get; set; }
        public string Error { get; set; }

        public bool IsBusy => Step != Step.None;
        public bool CanInstall => Installed == null && Latest != null && !IsBusy;
        public bool CanUpdate => Installed != null && Latest != null && Latest > Installed && !IsBusy;
    }

    /// <summary>One ring to install them all. Used from the thread of the window only; the slow work goes to other threads.</summary>
    internal sealed class Ring
    {
        private readonly Computer _computer;
        private readonly SemaphoreSlim _oneAtATime = new SemaphoreSlim(1, 1);

        public Ring(Computer computer, IEnumerable<AppEntry> apps)
        {
            _computer = computer;
            Apps = apps.Select(a => new AppState(a)).ToList();
        }

        public List<AppState> Apps { get; private set; }
        public bool Checking { get; private set; }
        /// <summary>The last check could not reach GitHub.</summary>
        public bool Offline { get; private set; }
        public DateTime LastCheck { get; private set; }
        public bool Busy => Apps.Any(a => a.IsBusy);

        /// <summary>What "Install all" installs: an app made for other hardware is left out.</summary>
        public List<AppState> Missing => Apps.Where(a => a.CanInstall && a.Suits).ToList();
        public List<AppState> Outdated => Apps.Where(a => a.CanUpdate).ToList();

        public event Action Changed;

        /// <summary>Reads what is installed and running. Quick, without the Internet.</summary>
        public async Task Look()
        {
            foreach (var state in Apps.Where(a => !a.IsBusy).ToList())
            {
                var app = state.App;
                var seen = await Task.Run(() => new { Installed = _computer.InstalledVersion(app), Running = _computer.IsRunning(app), Suits = _computer.Has(app.Needs) });
                if (state.IsBusy) continue;
                state.Installed = seen.Installed;
                state.Running = seen.Running;
                state.Suits = seen.Suits;
            }
            Changed?.Invoke();
        }

        /// <summary>Asks GitHub for the list of apps and their latest versions.</summary>
        public async Task Check(Func<List<AppEntry>> readCatalog)
        {
            if (Checking) return;
            Checking = true;
            Changed?.Invoke();
            try
            {
                Merge(await Task.Run(readCatalog));
                await Look();
                int failures = 0;
                await Task.WhenAll(Apps.ToList().Select(async state =>
                {
                    try { state.Latest = await Task.Run(() => _computer.LatestVersion(state.App)); }
                    catch (Exception) { failures++; } // the version known before is kept
                }));
                Offline = failures == Apps.Count;
                if (!Offline) LastCheck = DateTime.Now;
            }
            finally
            {
                Checking = false;
                Changed?.Invoke();
            }
        }

        private void Merge(List<AppEntry> apps)
        {
            var before = Apps;
            Apps = apps.Select(app =>
            {
                var state = before.FirstOrDefault(s => s.App.Id == app.Id) ?? new AppState(app);
                state.App = app;
                return state;
            }).Concat(before.Where(s => s.IsBusy && apps.All(a => a.Id != s.App.Id))).ToList();
        }

        /// <summary>Installs or updates these apps.</summary>
        /// <returns>The ones that worked.</returns>
        public async Task<List<AppState>> Install(IEnumerable<AppState> wanted)
        {
            var states = wanted.Where(s => s.CanInstall || s.CanUpdate).ToList();
            foreach (var state in states)
            {
                state.Error = null;
                state.Step = Step.Waiting;
            }
            Changed?.Invoke();

            await _oneAtATime.WaitAsync();
            try
            {
                // First the question of Windows, while the user is still there. Both groups then go on together.
                var admin = InstallAsAdministrator(states.Where(s => s.App.Admin).ToList());
                foreach (var state in states.Where(s => !s.App.Admin)) await InstallOne(state);
                await admin;
            }
            finally { _oneAtATime.Release(); }
            return states.Where(s => s.Error == null).ToList();
        }

        private async Task InstallOne(AppState state)
        {
            state.Step = Step.Downloading;
            state.Progress = 0;
            Changed?.Invoke();
            var progress = new Progress<float?>(share =>
            {
                if (!state.IsBusy) return; // a late report
                if (share == null) state.Step = Step.Installing;
                else state.Progress = share.Value;
                Changed?.Invoke();
            });
            string error = null;
            try { await Task.Run(() => _computer.Install(state.App, state.Latest, share => ((IProgress<float?>)progress).Report(share))); }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            await Finish(state, error);
        }

        private async Task InstallAsAdministrator(List<AppState> states)
        {
            if (states.Count == 0) return;
            foreach (var state in states) state.Step = Step.Installing;
            Changed?.Invoke();
            string error = null;
            try
            {
                var apps = states.Select(s => s.App).ToArray();
                if (!await Task.Run(() => _computer.InstallAsAdministrator(apps))) error = T("autorisation refusée", "permission denied");
            }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            foreach (var state in states) await Finish(state, error);
        }

        private async Task Finish(AppState state, string error)
        {
            state.Installed = await Task.Run(() => _computer.InstalledVersion(state.App));
            state.Running = await Task.Run(() => _computer.IsRunning(state.App));
            if (error == null && (state.Installed == null || state.Installed < state.Latest)) error = T("l'installateur n'a pas abouti", "the installer did not finish");
            state.Error = error == null ? null : T("Échec : ", "Failed: ") + error;
            state.Step = Step.None;
            Changed?.Invoke();
        }

        public async Task Uninstall(AppState state)
        {
            if (state.IsBusy || state.Installed == null) return;
            state.Error = null;
            state.Step = Step.Removing;
            Changed?.Invoke();
            string error = null;
            try { await Task.Run(() => _computer.Uninstall(state.App)); }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            state.Installed = await Task.Run(() => _computer.InstalledVersion(state.App));
            state.Running = await Task.Run(() => _computer.IsRunning(state.App));
            if (error == null && state.Installed != null) error = T("l'application est toujours là", "the app is still there");
            state.Error = error == null ? null : T("Désinstallation impossible : ", "Could not uninstall: ") + error;
            state.Step = Step.None;
            Changed?.Invoke();
        }

        public async Task Open(AppState state)
        {
            state.Error = null;
            try { await Task.Run(() => _computer.Open(state.App)); }
            catch (Exception ex) { state.Error = ex.GetBaseException().Message; }
            await Task.Delay(1500); // the time to start
            await Look();
        }
    }
}
