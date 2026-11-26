using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MuteMyMic
{
    // Small panel that opens from the tray icon (right click): microphone state (click to mute or
    // unmute), Settings and Exit. Closes as soon as it loses focus.
    class TrayPanel : Form
    {
        public event Action ToggleRequested, SettingsRequested, ExitRequested;

        readonly List<Font> fonts = new List<Font>();
        readonly StatusPill status;

        public TrayPanel(bool muted)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            BackColor = Theme.Bg;
            using (var g = CreateGraphics()) Theme.K = g.DpiX / 96f;

            Font fState = Keep(Theme.Display(11f)), fSmall = Keep(Theme.Mono(8f));
            int pad = Theme.Px(14), width = Theme.Px(340), inner = width - 2 * pad, y = pad;

            status = new StatusPill
            {
                StateFont = fState,
                HintFont = fSmall,
                StateText = L.Get(muted ? "st.muted" : "st.live"),
                HintText = L.Get("st.hint"),
                Muted = muted,
                Bounds = new Rectangle(pad, y, inner, Theme.Px(62)),
            };
            status.AccessibleDescription = L.Get("st.hint");
            status.ToggleRequested += () => { if (ToggleRequested != null) ToggleRequested(); };
            Controls.Add(status);
            y = status.Bottom + Theme.Px(12);

            // Menu texts end with "..."; on a button that opens a window directly it is just noise.
            var settings = new PillButton(L.Get("menu.settings").TrimEnd('.', '…', '。', '．', ' '), false, fSmall);
            var exit = new PillButton(L.Get("menu.exit"), false, fSmall);
            settings.Location = new Point(pad, y);
            exit.Location = new Point(width - pad - exit.Width, y);
            settings.Click += (s, e) => { Close(); if (SettingsRequested != null) SettingsRequested(); };
            exit.Click += (s, e) => { Close(); if (ExitRequested != null) ExitRequested(); };
            Controls.Add(settings);
            Controls.Add(exit);
            y = settings.Bottom + pad;

            ClientSize = new Size(width, y);
        }

        Font Keep(Font f)
        {
            fonts.Add(f);
            return f;
        }

        public void SetMuted(bool muted)
        {
            status.Muted = muted;
            status.StateText = L.Get(muted ? "st.muted" : "st.live");
            status.Invalidate();
        }

        /// <summary>Opens next to the tray: above the taskbar, centred on the click, inside the screen.</summary>
        public void ShowNear(Point click)
        {
            Rectangle wa = Screen.FromPoint(click).WorkingArea;
            int gap = Theme.Px(10);
            int x = Math.Max(wa.Left + gap, Math.Min(wa.Right - Width - gap, click.X - Width / 2));
            int y = click.Y > wa.Bottom - gap ? wa.Bottom - Height - gap                       // taskbar at the bottom
                  : click.Y < wa.Top + gap ? wa.Top + gap                                       // taskbar at the top
                  : Math.Max(wa.Top + gap, Math.Min(wa.Bottom - Height - gap, click.Y - Height / 2));
            Location = new Point(x, y);
            Show();
            Activate();
            SetForegroundWindow(Handle); // so that clicking elsewhere closes the panel
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;       // CS_DROPSHADOW
                cp.ExStyle |= 0x80;             // WS_EX_TOOLWINDOW: not in Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.StyleWindow(this);
            Theme.RoundCorners(this);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            BeginInvoke(new Action(() => { if (!IsDisposed) Close(); }));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // Hairline frame for Windows 10, where the window has no rounded border of its own.
            using (var pen = new Pen(Theme.Faint, 1)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) foreach (var f in fonts) f.Dispose();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);
    }

    // Colours for the language menu, so it matches the light or dark window.
    class ThemeMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemeMenuRenderer() : base(new Colors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = Theme.Ink;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Theme.Smooth(e.Graphics);
            Rectangle r = e.ImageRectangle;
            float d = Math.Min(r.Width, r.Height) * 0.4f;
            using (var b = new SolidBrush(Theme.Ink))
                e.Graphics.FillEllipse(b, r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
        }

        class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Bg; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Bg; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Bg; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Bg; } }
            public override Color MenuBorder { get { return Theme.Faint; } }
            public override Color MenuItemBorder { get { return Theme.Faint; } }
            public override Color MenuItemSelected { get { return Theme.Soft; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.Soft; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.Soft; } }
            public override Color CheckBackground { get { return Theme.Bg; } }
            public override Color CheckSelectedBackground { get { return Theme.Soft; } }
            public override Color CheckPressedBackground { get { return Theme.Soft; } }
            public override Color SeparatorDark { get { return Theme.Faint; } }
            public override Color SeparatorLight { get { return Theme.Bg; } }
        }
    }
}
