using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MuteMyMic
{
    // Shown once, on the very first start: language and autostart.
    class FirstRunForm : Form
    {
        public string Language;
        public bool Autostart;

        readonly List<Font> fonts = new List<Font>();
        readonly Font fTitle, fBody, fSmall;
        TextLabel welcome, chooseLabel, laterLabel;
        OptionRow autostartRow;
        PillButton continueBtn;
        readonly ListBox langList;
        readonly Card frame;
        readonly int width;

        public FirstRunForm()
        {
            Language = L.SystemLanguage();
            L.Set(Language);
            using (var g = CreateGraphics()) Theme.K = g.DpiX / 96f;

            Text = "Mute my Mic";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            Icon = IconPainter.ToIcon(IconPainter.DrawBadge(32, true));

            // Fixed fonts: the language list is shown in every script, so no CJK switch here.
            fTitle = Keep(Theme.Display(19f));
            fBody = Keep(Theme.Mono(9f));
            fSmall = Keep(Theme.Mono(8f));
            width = Theme.Px(340);

            langList = new ListBox
            {
                IntegralHeight = false,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Bg,
                ForeColor = Theme.Ink,
                Font = fBody,
                DrawMode = DrawMode.OwnerDrawFixed,
            };
            langList.ItemHeight = Theme.Px(24);
            langList.Items.AddRange(L.NativeNames);
            langList.SelectedIndex = L.IndexOf(Language);
            langList.DrawItem += DrawLanguage;
            langList.SelectedIndexChanged += (s, e) =>
            {
                Language = L.Codes[langList.SelectedIndex];
                L.Set(Language);
                Build();
            };
            langList.DoubleClick += (s, e) => Finish();
            frame = new Card();
            frame.Controls.Add(langList);

            Build();
        }

        Font Keep(Font f)
        {
            fonts.Add(f);
            return f;
        }

        // Lays the window out again in the chosen language.
        void Build()
        {
            SuspendLayout();
            foreach (Control c in ControlsArray())
                if (c != frame) { Controls.Remove(c); c.Dispose(); }

            int pad = Theme.Px(24), y = Theme.Px(18);
            welcome = new TextLabel(L.Get("first.welcome"), fTitle, Theme.Ink, width) { Location = new Point(pad, y) };
            y = welcome.Bottom + Theme.Px(14);
            chooseLabel = new TextLabel(L.Get("first.choose_lang").TrimEnd(':', '：').ToUpper(System.Globalization.CultureInfo.CurrentCulture),
                                        fSmall, Theme.Ink, width) { Location = new Point(pad, y) };
            y = chooseLabel.Bottom + Theme.Px(6);

            frame.Bounds = new Rectangle(pad, y, width, langList.ItemHeight * 7 + Theme.Px(16));
            langList.Bounds = new Rectangle(Theme.Px(8), Theme.Px(8), width - Theme.Px(16), langList.ItemHeight * 7);
            y = frame.Bottom + Theme.Px(10);

            autostartRow = new OptionRow(L.Get("set.autostart"), Autostart, fBody) { Last = true };
            autostartRow.Arrange(width);
            autostartRow.Location = new Point(pad, y);
            autostartRow.Switch.Changed += v => Autostart = v;
            y = autostartRow.Bottom + Theme.Px(8);

            laterLabel = new TextLabel(L.Get("first.later"), fSmall, Theme.Dim, width) { Location = new Point(pad, y) };
            y = laterLabel.Bottom + Theme.Px(16);

            continueBtn = new PillButton(L.Get("first.continue"), true, fSmall);
            continueBtn.Location = new Point(pad + width - continueBtn.Width, y);
            continueBtn.Click += (s, e) => Finish();
            y = continueBtn.Bottom + pad;

            if (!Controls.Contains(frame)) Controls.Add(frame);
            Controls.AddRange(new Control[] { welcome, chooseLabel, autostartRow, laterLabel, continueBtn });
            AcceptButton = continueBtn;
            ClientSize = new Size(width + 2 * pad, y);
            ResumeLayout(true);
            langList.Focus();
        }

        Control[] ControlsArray()
        {
            var a = new Control[Controls.Count];
            Controls.CopyTo(a, 0);
            return a;
        }

        void DrawLanguage(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, e.Bounds);
            Color back = Theme.Bg;
            if (selected)
            {
                Theme.Smooth(g);
                var r = new RectangleF(e.Bounds.X, e.Bounds.Y + 1, e.Bounds.Width - 1, e.Bounds.Height - 2);
                using (var path = Theme.Round(r, r.Height / 2))
                using (var b = new SolidBrush(Theme.Ink))
                    g.FillPath(b, path);
                back = Theme.Ink;
            }
            var tr = new Rectangle(e.Bounds.X + Theme.Px(12), e.Bounds.Y, e.Bounds.Width - Theme.Px(12), e.Bounds.Height);
            TextRenderer.DrawText(g, L.NativeNames[e.Index], e.Font, tr, selected ? Theme.Bg : Theme.Ink, back,
                                  TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.StyleWindow(this);
        }

        // The window icon and the fonts are ours to free — after the window is gone.
        protected override void Dispose(bool disposing)
        {
            Icon icon = Icon;
            base.Dispose(disposing);
            if (disposing)
            {
                if (icon != null) icon.Dispose();
                foreach (var f in fonts) f.Dispose();
            }
        }

        void Finish()
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
