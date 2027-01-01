using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using BinaryRulezOneRing.Apps;
using static BinaryRulezOneRing.Texts;

namespace BinaryRulezOneRing.UI
{
    /// <summary>
    /// The window: what is left to install at the top, one line per app below.
    /// Its height can be changed, to see more apps. Closing it only hides it; the app stays in the notification area.
    /// </summary>
    internal sealed class MainForm : Form
    {
        // Layout in pixels at 100 % scaling.
        private const int W = 600, H = 640, MinH = 340, Pad = 14, Inner = W - 2 * Pad, ListTop = 154, FooterTop = H - 42, RowHeight = 58, RowGap = 6;

        private readonly Ring _ring;
        private readonly float _zoom;
        private readonly Font _title, _bold, _normal, _small;
        private readonly Label _summary, _checked;
        private readonly FlatButton _installAll, _updateAll, _check;
        private readonly Panel _list;
        private readonly List<AppRow> _rows = new List<AppRow>();
        private int _leftAt, _height;

        /// <summary>The user wants the versions looked up again.</summary>
        public event Action CheckAsked;
        /// <summary>The user has stretched the window: its new height, at 100 % scaling.</summary>
        public event Action<int> HeightChosen;
        public event Action<List<AppState>> InstallAsked;
        public event Action<AppState> OpenAsked, UninstallAsked, PageAsked;

        /// <param name="height">The height chosen before, at 100 % scaling, or 0.</param>
        public MainForm(Ring ring, float zoom, int height = 0)
        {
            _ring = ring;
            _zoom = zoom;
            _title = Theme.Font(16, zoom, true);
            _bold = Theme.Font(10, zoom, true);
            _normal = Theme.Font(9.5f, zoom);
            _small = Theme.Font(8.5f, zoom);

            Text = AppInfo.Name;
            AutoScaleMode = AutoScaleMode.None; // sizes are scaled by hand
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Font = _normal;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            ClientSize = new Size(Px(W), Px(H));

            AddLabel(_title, Theme.Accent, 100, 14, W - 100 - Pad, 32).Text = AppInfo.Name;
            _summary = AddLabel(_normal, Theme.Muted, 100, 46, W - 100 - Pad, 24);
            const int Gap = 8, Half = (Inner - Gap) / 2;
            _installAll = Add(this, new FlatButton(zoom) { Font = _bold }, Pad, 100, Half, 40);
            _installAll.Click += (s, e) => InstallAsked?.Invoke(_ring.Missing);
            _updateAll = Add(this, new FlatButton(zoom) { Font = _bold }, Pad + Half + Gap, 100, Half, 40);
            _updateAll.Click += (s, e) => InstallAsked?.Invoke(_ring.Outdated);
            _list = Add(this, new Panel { AutoScroll = true }, Pad, ListTop, W - Pad, FooterTop - ListTop - 6);
            _checked = AddLabel(_small, Theme.Off, Pad, FooterTop, 300, 32);
            _check = Add(this, new FlatButton(zoom) { Font = _normal }, W - Pad - 180, FooterTop, 180, 32);
            _check.Click += (s, e) => CheckAsked?.Invoke();

            // From here on, the list takes the height that is given to the window.
            _list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            _checked.Anchor = _check.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            MinimumSize = SizeFromClientSize(new Size(Px(W), Px(MinH)));
            MaximumSize = new Size(MinimumSize.Width, short.MaxValue);
            if (height > 0) Height = SizeFromClientSize(new Size(Px(W), Px(height))).Height;
            _height = (int)Math.Round(ClientSize.Height / zoom);
            _list.Resize += (s, e) => FitRows();

            _ring.Changed += RefreshAll;
            RefreshAll();
        }

        private int Px(float value) => (int)Math.Round(value * _zoom);

        private T Add<T>(Control parent, T control, int x, int y, int width, int height) where T : Control
        {
            control.Bounds = new Rectangle(Px(x), Px(y), Px(width), Px(height));
            parent.Controls.Add(control);
            return control;
        }

        private Label AddLabel(Font font, Color color, int x, int y, int width, int height) =>
            Add(this, new Label { Font = font, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoEllipsis = true }, x, y, width, height);

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.DrawImage(Pictures.Ring, new Rectangle(Px(Pad), Px(8), Px(76), Px(76)));
        }

        // ---- Content ----

        /// <summary>The state of the whole, in a few words.</summary>
        internal static string Summary(Ring ring)
        {
            int busy = ring.Apps.Count(a => a.IsBusy), missing = ring.Missing.Count, outdated = ring.Outdated.Count;
            if (busy > 0) return T("Travail en cours : ", "In progress: ") + busy + (busy > 1 ? T(" applications", " apps") : T(" application", " app"));
            if (ring.Offline) return T("GitHub ne répond pas. Vérifie ta connexion Internet.", "GitHub does not answer. Check your Internet connection.");
            if (ring.Checking && ring.Apps.All(a => a.Latest == null)) return T("Recherche des dernières versions…", "Looking for the latest versions…");
            var parts = new List<string>();
            if (missing > 0) parts.Add(missing + T(" à installer", " to install"));
            if (outdated > 0) parts.Add(outdated + T(" à mettre à jour", " to update"));
            return parts.Count == 0 ? T("Tout est installé et à jour.", "Everything is installed and up to date.") : string.Join(" · ", parts);
        }

        public void RefreshAll()
        {
            int missing = _ring.Missing.Count, outdated = _ring.Outdated.Count;
            SetText(_summary, Summary(_ring));
            SetText(_installAll, T("Tout installer", "Install all") + Count(missing));
            SetText(_updateAll, T("Tout mettre à jour", "Update all") + Count(outdated));
            _installAll.Enabled = _installAll.Golden = missing > 0;
            _updateAll.Enabled = _updateAll.Golden = outdated > 0;
            SetText(_check, _ring.Checking ? T("Recherche…", "Checking…") : T("Rechercher à nouveau", "Check again"));
            _check.Enabled = !_ring.Checking;
            SetText(_checked, _ring.LastCheck == default(DateTime) ? "" : T("Vérifié à ", "Checked at ") + _ring.LastCheck.ToString("HH:mm")
                + (Discovery.Failed ? T(" (sans les nouveaux projets)", " (without new projects)") : ""));
            RefreshRows();
        }

        private static string Count(int number) => number == 0 ? "" : " (" + number + ")";

        private static void SetText(Control control, string text)
        {
            if (control.Text != text) control.Text = text;
        }

        private void RefreshRows()
        {
            var apps = _ring.Apps;
            if (_rows.Count != apps.Count)
            {
                _list.SuspendLayout();
                while (_rows.Count > apps.Count)
                {
                    _rows[_rows.Count - 1].Dispose();
                    _rows.RemoveAt(_rows.Count - 1);
                }
                while (_rows.Count < apps.Count)
                {
                    var row = new AppRow(_zoom, _bold, _normal, _small);
                    row.Button.Click += (s, e) => Act(row.State);
                    row.More += (r, where) => ShowActions(r);
                    _list.Controls.Add(row);
                    row.Top = _list.AutoScrollPosition.Y + _rows.Count * Px(RowHeight + RowGap);
                    _rows.Add(row);
                }
                FitRows();
                _list.ResumeLayout();
            }
            for (int i = 0; i < apps.Count; i++) _rows[i].Show(apps[i]);
        }

        /// <summary>The scroll bar takes its place only when the apps do not all fit.</summary>
        private void FitRows()
        {
            int width = Px(Inner) - (_rows.Count * Px(RowHeight + RowGap) > _list.Height ? SystemInformation.VerticalScrollBarWidth : 0);
            foreach (var row in _rows) row.Size = new Size(width, Px(RowHeight));
        }

        private void Act(AppState state)
        {
            if (state.CanInstall || state.CanUpdate) InstallAsked?.Invoke(new List<AppState> { state });
            else OpenAsked?.Invoke(state);
        }

        private void ShowActions(AppRow row)
        {
            var state = row.State;
            var menu = new ContextMenuStrip();
            if (state.Installed != null) menu.Items.Add(T("Ouvrir", "Open"), null, (s, e) => OpenAsked?.Invoke(state));
            menu.Items.Add(T("Page GitHub", "GitHub page"), null, (s, e) => PageAsked?.Invoke(state));
            if (state.Installed != null) menu.Items.Add(T("Désinstaller…", "Uninstall…"), null, (s, e) => UninstallAsked?.Invoke(state));
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose)); // after the click has been handled
            menu.Show(row.MoreButton, new Point(0, row.MoreButton.Height));
        }

        // ---- Window ----

        public void Toggle()
        {
            // The click itself has just taken the focus away.
            bool wasInFront = Visible && (ActiveForm == this || Environment.TickCount - _leftAt < 400);
            if (wasInFront) Hide();
            else BringUp();
        }

        /// <summary>Shows the window above the notification area.</summary>
        public void BringUp()
        {
            if (!Visible)
            {
                var area = Screen.PrimaryScreen.WorkingArea;
                Height = Math.Min(Height, area.Height - 2 * Px(12)); // the screen may have changed
                Location = new Point(Math.Max(area.Left, area.Right - Width - Px(12)), Math.Max(area.Top, area.Bottom - Height - Px(12)));
                Show();
            }
            WindowState = FormWindowState.Normal;
            Activate();
            SetForegroundWindow(Handle);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            int height = (int)Math.Round(ClientSize.Height / _zoom);
            if (height == _height) return; // only moved
            _height = height;
            HeightChosen?.Invoke(height);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            const int HitTest = 0x84, Left = 10, Right = 11, Top = 12, TopLeft = 13, TopRight = 14, Bottom = 15, BottomLeft = 16, BottomRight = 17, Border = 18;
            if (message.Msg != HitTest) return;
            // The width is fixed: no resize pointer on the sides.
            switch ((int)message.Result)
            {
                case Left: case Right: message.Result = (IntPtr)Border; break;
                case TopLeft: case TopRight: message.Result = (IntPtr)Top; break;
                case BottomLeft: case BottomRight: message.Result = (IntPtr)Bottom; break;
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            _leftAt = Environment.TickCount;
            base.OnDeactivate(e);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys != Keys.Escape) return base.ProcessCmdKey(ref message, keys);
            Hide();
            return true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            const int UseImmersiveDarkMode = 20;
            int on = 1;
            try
            {
                DwmSetWindowAttribute(Handle, UseImmersiveDarkMode, ref on, sizeof(int));
                SetWindowTheme(_list.Handle, "DarkMode_Explorer", null); // the scroll bar
            }
            catch (DllNotFoundException) { } // only colours
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; // the program stays in the notification area
                Hide();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _ring.Changed -= RefreshAll;
            base.Dispose(disposing);
            if (!disposing) return;
            _title.Dispose();
            _bold.Dispose();
            _normal.Dispose();
            _small.Dispose();
        }

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr window, string name, string list);
    }
}
