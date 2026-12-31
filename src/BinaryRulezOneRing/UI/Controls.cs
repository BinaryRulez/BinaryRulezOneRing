using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BinaryRulezOneRing.Apps;
using static BinaryRulezOneRing.Texts;

namespace BinaryRulezOneRing.UI
{
    internal static class Shapes
    {
        public static GraphicsPath Rounded(RectangleF area, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(1, Math.Min(2 * radius, Math.Min(area.Width, area.Height)));
            path.AddArc(area.Left, area.Top, d, d, 180, 90);
            path.AddArc(area.Right - d, area.Top, d, d, 270, 90);
            path.AddArc(area.Right - d, area.Bottom - d, d, d, 0, 90);
            path.AddArc(area.Left, area.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Fill(Graphics g, RectangleF area, float radius, Color color)
        {
            if (area.Width <= 0 || area.Height <= 0) return;
            using (var path = Rounded(area, radius))
            using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
        }
    }

    /// <summary>A button drawn by hand: rounded, gold when it is the thing to do.</summary>
    internal sealed class FlatButton : Button
    {
        private readonly float _zoom;
        private bool _hover, _golden;

        public FlatButton(float zoom)
        {
            _zoom = zoom;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public bool Golden
        {
            get => _golden;
            set
            {
                if (_golden == value) return;
                _golden = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var area = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            bool golden = Golden && Enabled, hover = _hover && Enabled;
            // On a card, a plain button needs a lighter colour than the card.
            var plain = Parent.BackColor == Theme.Card ? (hover ? Theme.Track : Theme.CardHover) : hover ? Theme.CardHover : Theme.Card;
            Shapes.Fill(g, area, 7 * _zoom, golden ? (hover ? Theme.AccentHover : Theme.Accent) : plain);
            if (Focused && ShowFocusCues)
                using (var path = Shapes.Rounded(area, 7 * _zoom))
                using (var pen = new Pen(Theme.Fore)) g.DrawPath(pen, path);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Theme.Off : golden ? Color.Black : Theme.Fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>One app: icon, name, versions, what it does, and the button for the next thing to do.</summary>
    internal sealed class AppRow : Control
    {
        private readonly float _zoom;
        private readonly Font _bold, _small;
        private readonly FlatButton _more;

        public AppRow(float zoom, Font bold, Font normal, Font small)
        {
            _zoom = zoom;
            _bold = bold;
            _small = small;
            BackColor = Theme.Card;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Button = new FlatButton(zoom) { Font = normal };
            _more = new FlatButton(zoom) { Font = bold, Text = "⋯" };
            _more.Click += (s, e) => More?.Invoke(this, new Point(0, _more.Height));
            Controls.Add(Button);
            Controls.Add(_more);
        }

        public FlatButton Button { get; }
        public Control MoreButton => _more;
        public AppState State { get; private set; }
        /// <summary>The user asks for the other actions.</summary>
        public event Action<AppRow, Point> More;

        public void Show(AppState state)
        {
            State = state;
            Text = AccessibleName = state.App.Name;
            Button.Golden = state.CanInstall && state.Suits || state.CanUpdate;
            Button.Text = state.IsBusy ? "…"
                : state.Installed == null ? T("Installer", "Install")
                : state.CanUpdate ? T("Mettre à jour", "Update")
                : !state.Running ? T("Lancer", "Start")
                : state.App.HasWindow ? T("Ouvrir", "Open")
                : T("Installé", "Installed");
            Button.Enabled = state.CanInstall || state.CanUpdate || state.Installed != null && !state.IsBusy && (state.App.HasWindow || !state.Running);
            Button.AccessibleName = Button.Text + " " + state.App.Name;
            _more.AccessibleName = T("Autres actions : ", "More actions: ") + state.App.Name;
            _more.Enabled = !state.IsBusy;
            Invalidate();
        }

        internal string Versions =>
            State.Installed == null ? (State.Latest == null ? "" : State.Latest.ToString())
            : State.Latest != null && State.Latest > State.Installed ? State.Installed + " → " + State.Latest
            : State.Installed.ToString();

        internal string Detail
        {
            get
            {
                switch (State.Step)
                {
                    case Step.Waiting: return T("En attente…", "Waiting…");
                    case Step.Downloading: return T("Téléchargement…", "Downloading…");
                    case Step.Installing: return T("Installation…", "Installing…");
                    case Step.Removing: return T("Désinstallation…", "Uninstalling…");
                }
                if (State.Error != null) return State.Error;
                if (State.App.Discovered && State.Installed == null) return T("Nouveau", "New") + " · " + State.App.Description;
                return !State.Suits && State.Installed == null ? Machine.MadeFor(State.App.Needs) + " · " + State.App.Description : State.App.Description;
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int height = Px(32), top = (Height - height) / 2;
            _more.Bounds = new Rectangle(Width - Px(10) - Px(32), top, Px(32), height);
            Button.Bounds = new Rectangle(_more.Left - Px(6) - Px(112), top, Px(112), height);
            base.OnLayout(e);
        }

        private int Px(float value) => (int)Math.Round(value * _zoom);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            if (State == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Shapes.Fill(g, new RectangleF(0, 0, Width - 1, Height - 1), 8 * _zoom, Theme.Card);

            var place = new Rectangle(Px(12), (Height - Px(32)) / 2, Px(32), Px(32));
            var icon = Pictures.Of(State);
            const TextFormatFlags Flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
            if (icon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(icon, place);
            }
            else
            {
                Shapes.Fill(g, place, 6 * _zoom, Theme.Track);
                TextRenderer.DrawText(g, State.App.Name.Substring(0, 1), _bold, place, Theme.Accent, Flags | TextFormatFlags.HorizontalCenter);
            }

            int left = Px(56), right = Button.Left - Px(10), half = Height / 2;
            int name = Math.Min(right - left, TextRenderer.MeasureText(g, State.App.Name, _bold, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2);
            TextRenderer.DrawText(g, State.App.Name, _bold, new Rectangle(left, Px(7), name, half - Px(6)), Theme.Fore, Flags);
            int versions = left + name + Px(8);
            if (versions < right)
                TextRenderer.DrawText(g, Versions, _small, new Rectangle(versions, Px(8), right - versions, half - Px(6)), State.CanUpdate ? Theme.Accent : Theme.Off, Flags);
            var color = State.IsBusy ? Theme.Accent : State.Error != null ? Theme.Bad : Theme.Muted;
            TextRenderer.DrawText(g, Detail, _small, new Rectangle(left, half, right - left, half - Px(8)), color, Flags);

            if (State.Step != Step.Downloading) return;
            var bar = new RectangleF(left, Height - Px(7), right - left, Px(3));
            Shapes.Fill(g, bar, bar.Height / 2, Theme.Track);
            Shapes.Fill(g, new RectangleF(bar.X, bar.Y, bar.Width * State.Progress, bar.Height), bar.Height / 2, Theme.Accent);
        }
    }
}
