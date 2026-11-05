using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MuteMyMic
{
    // Owner-drawn controls for the sage look. Each paints its own background in Theme.Bg.
    class Widget : Control
    {
        public Widget()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Ink;
        }

        protected bool Hover;

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected bool ShowFocus
        {
            get { return Focused && ShowFocusCues; }
        }

        protected static int Px(float v)
        {
            return Theme.Px(v);
        }
    }

    // On/off switch: an outlined capsule, filled with ink when on.
    class Pill : Widget
    {
        bool on;
        public event Action<bool> Changed;

        public Pill(bool value)
        {
            on = value;
            Size = new Size(Px(52), Px(28));
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                Invalidate();
                if (Changed != null) Changed(on);
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && Enabled) Checked = !Checked;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke, f = Px(3);
            var r = new RectangleF(f, f, Width - 2 * f - 1, Height - 2 * f - 1);
            Color ink = Enabled ? Theme.Ink : Theme.Faint;
            using (var path = Theme.Round(r, r.Height / 2))
            {
                if (on) using (var b = new SolidBrush(ink)) g.FillPath(b, path);
                using (var pen = new Pen(ink, s)) g.DrawPath(pen, path);
            }
            float knob = r.Height - Px(6);
            float kx = on ? r.Right - Px(3) - knob : r.X + Px(3);
            var kr = new RectangleF(kx, r.Y + Px(3), knob, knob);
            using (var b = new SolidBrush(Theme.Bg)) g.FillEllipse(b, kr);
            if (!on) using (var pen = new Pen(ink, s)) g.DrawEllipse(pen, kr);
            if (ShowFocus) Theme.DrawFocus(g, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height / 2f);
        }
    }

    // Capsule push button; filled for the main action. Works as AcceptButton / CancelButton.
    class PillButton : Widget, IButtonControl
    {
        readonly bool filled;
        public DialogResult DialogResult { get; set; }

        public PillButton(string text, bool filled, Font font)
        {
            this.filled = filled;
            Font = font;
            Text = text;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.PushButton;
            Size size = TextRenderer.MeasureText(text, font);
            Size = new Size(Math.Max(Px(84), size.Width + Px(36)), Px(34));
        }

        public void NotifyDefault(bool value) { }

        public void PerformClick()
        {
            if (Enabled) OnClick(EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Form form = FindForm();
            if (form != null && DialogResult != DialogResult.None) form.DialogResult = DialogResult;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) PerformClick();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            var r = new RectangleF(s, s, Width - 2 * s - 1, Height - 2 * s - 1);
            Color fill = filled ? Theme.Ink : (Hover ? Theme.Soft : Theme.Bg);
            using (var path = Theme.Round(r, r.Height / 2))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var pen = new Pen(Theme.Ink, s)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, filled ? Theme.Bg : Theme.Ink, fill,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (ShowFocus) Theme.DrawFocus(g, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height / 2f);
        }
    }

    // Rounded outline container.
    class Card : Panel
    {
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Smooth(e.Graphics);
            float s = Theme.Stroke;
            using (var pen = new Pen(Theme.Ink, s))
            using (var path = Theme.Round(new RectangleF(s / 2, s / 2, Width - s - 1, Height - s - 1), Theme.Px(20)))
                e.Graphics.DrawPath(pen, path);
        }
    }

    // A line of the options list: wrapped text, a switch on the right, hairlines between lines.
    class OptionRow : Widget
    {
        public readonly Pill Switch;
        public Control Extra;     // optional control under the text (the volume slider)
        public bool Last;
        Rectangle textRect;

        public OptionRow(string text, bool value, Font font)
        {
            Text = text;
            Font = font;
            Switch = new Pill(value);
            Controls.Add(Switch);
            Switch.AccessibleName = text;
        }

        /// <summary>Sizes the row for the given width and lays out its children.</summary>
        public void Arrange(int width)
        {
            int padY = Px(10), gap = Px(14);
            int textWidth = width - Switch.Width - gap;
            Size ts = TextRenderer.MeasureText(Text, Font, new Size(textWidth, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            textRect = new Rectangle(0, padY, textWidth, ts.Height);
            int h = padY + ts.Height;
            if (Extra != null)
            {
                Extra.Location = new Point(0, h + Px(8));
                Extra.Width = textWidth;
                if (!Controls.Contains(Extra)) Controls.Add(Extra);
                h = Extra.Bottom;
            }
            h += padY;
            Size = new Size(width, h);
            int top = Extra != null ? padY + (ts.Height - Switch.Height) / 2 : (h - Switch.Height) / 2;
            Switch.Location = new Point(width - Switch.Width, Math.Max(Px(4), top));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            TextRenderer.DrawText(g, Text, Font, textRect, Theme.Ink, Theme.Bg, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            using (var pen = new Pen(Theme.Ink, 1))
            {
                g.DrawLine(pen, 0, 0, Width, 0);
                if (Last) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            }
        }
    }

    // Records a key combination or a mouse button (middle / side) when clicked.
    class HotkeyField : Widget
    {
        public Keys Value { get; private set; }

        /// <summary>Asked before a new combination is taken; return false to reject it.</summary>
        public Func<Keys, bool> Accept;

        public event Action Changed;

        string partial;   // "Ctrl + Alt + ..." while modifiers are held

        public HotkeyField(Keys value, Font font)
        {
            Value = value;
            Font = font;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.Text;
            Height = Px(32);
        }

        public void SetValue(Keys combo)
        {
            Value = combo;
            partial = null;
            AccessibleDescription = Settings.HotkeyToString(combo);
            Invalidate();
            if (Changed != null) Changed();
        }

        Rectangle ClearBox
        {
            get { return new Rectangle(Width - Px(28), 0, Px(28), Height); }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return true; // every key, including arrows and Tab, is a candidate hotkey
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            Keys key = e.KeyCode;
            bool modifierOnly = key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu
                                || key == Keys.LWin || key == Keys.RWin;
            if (modifierOnly)
            {
                string s = Settings.HotkeyToString(e.Modifiers | Keys.A);
                partial = s.Substring(0, s.Length - 1) + "...";
                Invalidate();
                return;
            }
            Try(e.Modifiers | key);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (partial != null && e.Modifiers == Keys.None) { partial = null; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Value != Keys.None && ClearBox.Contains(e.Location))
            {
                SetValue(Keys.None);
                return;
            }
            Keys button = e.Button == MouseButtons.Middle ? Keys.MButton
                        : e.Button == MouseButtons.XButton1 ? Keys.XButton1
                        : e.Button == MouseButtons.XButton2 ? Keys.XButton2
                        : Keys.None;
            Focus();
            if (button != Keys.None) Try(Control.ModifierKeys | button);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Invalidate(ClearBox);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            partial = null;
            base.OnLostFocus(e);
        }

        void Try(Keys combo)
        {
            partial = null;
            if (Accept == null || Accept(combo)) SetValue(combo);
            else Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            var r = new RectangleF(s / 2, s / 2, Width - s - 1, Height - s - 1);
            bool recording = Focused;
            using (var path = Theme.Round(r, Px(9)))
            {
                if (recording || Hover) using (var b = new SolidBrush(Theme.Soft)) g.FillPath(b, path);
                using (var pen = new Pen(recording ? Theme.Ink : Theme.Faint, s)) g.DrawPath(pen, path);
            }
            Color back = recording || Hover ? Theme.Soft : Theme.Bg;
            string text = partial ?? (recording && Value == Keys.None ? "..." : Settings.HotkeyToString(Value));
            Color color = Value == Keys.None && partial == null && !recording ? Theme.Dim : Theme.Ink;
            var tr = new Rectangle(Px(10), 0, Width - Px(10) - (Value != Keys.None ? Px(28) : Px(8)), Height);
            TextRenderer.DrawText(g, text, Font, tr, color, back,
                                  TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (Value != Keys.None)
            {
                Point m = PointToClient(Cursor.Position);
                bool overClear = Hover && ClearBox.Contains(m);
                Rectangle cb = ClearBox;
                float c = Px(4), cx = cb.X + cb.Width / 2f - Px(3), cy = cb.Height / 2f;
                using (var pen = new Pen(overClear ? Theme.Ink : Theme.Dim, s))
                {
                    g.DrawLine(pen, cx - c, cy - c, cx + c, cy + c);
                    g.DrawLine(pen, cx - c, cy + c, cx + c, cy - c);
                }
            }
        }
    }

    // Row of options in one capsule; the chosen one is filled.
    class Segmented : Widget
    {
        readonly string[] items;
        int selected;
        public event Action<int> Changed;

        public Segmented(string[] items, int selected, Font font)
        {
            this.items = items;
            this.selected = selected;
            Font = font;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            Height = Px(28);
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (value < 0 || value >= items.Length || value == selected) return;
                selected = value;
                Invalidate();
                if (Changed != null) Changed(selected);
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left) Selected = Math.Min(items.Length - 1, e.X * items.Length / Math.Max(1, Width));
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) Selected = selected - 1;
            else if (e.KeyCode == Keys.Right) Selected = selected + 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            var r = new RectangleF(s / 2, s / 2, Width - s - 1, Height - s - 1);
            float w = r.Width / items.Length;
            using (var outline = Theme.Round(r, r.Height / 2))
            {
                if (selected >= 0)
                {
                    var clip = g.Clip;
                    g.SetClip(outline);
                    using (var b = new SolidBrush(Theme.Ink)) g.FillRectangle(b, r.X + w * selected, r.Y, w, r.Height);
                    g.Clip = clip;
                }
                using (var pen = new Pen(Theme.Ink, s))
                {
                    for (int i = 1; i < items.Length; i++)
                        if (i != selected && i != selected + 1) g.DrawLine(pen, r.X + w * i, r.Y + Px(6), r.X + w * i, r.Bottom - Px(6));
                    g.DrawPath(pen, outline);
                }
            }
            for (int i = 0; i < items.Length; i++)
            {
                var cell = new Rectangle((int)(r.X + w * i), 0, (int)w, Height);
                bool on = i == selected;
                TextRenderer.DrawText(g, items[i], Font, cell, on ? Theme.Bg : Theme.Ink, on ? Theme.Ink : Theme.Bg,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (ShowFocus) Theme.DrawFocus(g, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height / 2f);
        }
    }

    // 0..100 level as a capsule that fills with ink.
    class LevelSlider : Widget
    {
        int value;
        public event Action<int> Changed;
        public event Action Released;   // drag finished or key let go: a good moment to play a sample
        bool dragging;

        public LevelSlider(int value, Font font)
        {
            this.value = value;
            Font = font;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.Slider;
            Height = Px(26);
        }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(0, Math.Min(100, value));
                if (v == this.value) return;
                this.value = v;
                Invalidate();
                if (Changed != null) Changed(v);
            }
        }

        void SetFromX(int x)
        {
            Value = (int)Math.Round((x - Px(4)) * 100.0 / Math.Max(1, Width - Px(8)) / 5) * 5;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            dragging = true;
            Capture = true;
            SetFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false;
            Capture = false;
            if (Released != null) Released();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) Value -= 5;
            else if (e.KeyCode == Keys.Right) Value += 5;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if ((e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) && Released != null) Released();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            Color ink = Enabled ? Theme.Ink : Theme.Faint;
            var r = new RectangleF(s / 2, s / 2, Width - s - 1, Height - s - 1);
            float fillW = r.Width * value / 100f;
            using (var outline = Theme.Round(r, r.Height / 2))
            {
                var clip = g.Clip;
                g.SetClip(outline);
                using (var b = new SolidBrush(ink)) g.FillRectangle(b, r.X, r.Y, fillW, r.Height);
                g.Clip = clip;
                using (var pen = new Pen(ink, s)) g.DrawPath(pen, outline);
            }
            string text = value + "%";
            Size ts = TextRenderer.MeasureText(text, Font);
            var tr = new Rectangle(Width - ts.Width - Px(10), 0, ts.Width, Height);
            bool covered = fillW > tr.X;
            TextRenderer.DrawText(g, text, Font, tr, covered ? Theme.Bg : ink, covered ? ink : Theme.Bg,
                                  TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (ShowFocus) Theme.DrawFocus(g, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height / 2f);
        }
    }

    // Big status line: round mic button, state text, ring with "selected / all" microphones.
    class StatusPill : Widget
    {
        bool muted;
        int selected, total;
        public string StateText = "", HintText = "";
        public Font StateFont, HintFont, RingFont;
        public event Action ToggleRequested;

        public StatusPill()
        {
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.PushButton;
        }

        public bool Muted
        {
            get { return muted; }
            set { muted = value; Invalidate(); }
        }

        public void SetCount(int selected, int total)
        {
            this.selected = selected;
            this.total = total;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && ToggleRequested != null) ToggleRequested();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && ToggleRequested != null) ToggleRequested();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            var r = new RectangleF(s / 2, s / 2, Width - s - 1, Height - s - 1);
            using (var pen = new Pen(Theme.Ink, s))
            using (var path = Theme.Round(r, r.Height / 2))
            {
                if (Hover) using (var b = new SolidBrush(Theme.Soft)) g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            Color back = Hover ? Theme.Soft : Theme.Bg;

            // Mic button
            float d = Height - Px(20);
            var circle = new RectangleF(Px(10), (Height - d) / 2f, d, d);
            using (var b = new SolidBrush(muted ? Theme.Ink : back)) g.FillEllipse(b, circle);
            using (var pen = new Pen(Theme.Ink, s)) g.DrawEllipse(pen, circle);
            float ic = d * 0.5f;
            Theme.DrawMic(g, new RectangleF(circle.X + (d - ic) / 2, circle.Y + (d - ic) / 2, ic, ic),
                          muted ? Theme.Bg : Theme.Ink, muted, Math.Max(1.2f, 1.5f * Theme.K));

            // Ring
            float rd = Height - Px(16);
            var ring = new RectangleF(Width - Px(10) - rd, (Height - rd) / 2f, rd, rd);
            bool showRing = total > 0;
            if (showRing)
            {
                float w = Math.Max(2f, 3f * Theme.K);
                var rr = RectangleF.Inflate(ring, -w / 2, -w / 2);
                using (var pen = new Pen(Theme.Faint, w)) g.DrawEllipse(pen, rr);
                if (selected > 0)
                    using (var pen = new Pen(Theme.Ink, w) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                        g.DrawArc(pen, rr, -90, 360f * selected / total - (selected == total ? 0 : 0.01f));
                TextRenderer.DrawText(g, selected + "/" + total, RingFont, Rectangle.Round(ring), Theme.Ink, back,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            // Texts
            int tx = (int)circle.Right + Px(14);
            int right = showRing ? (int)ring.X - Px(10) : Width - Px(18);
            Size s1 = TextRenderer.MeasureText(StateText, StateFont);
            Size s2 = TextRenderer.MeasureText(g, HintText, HintFont, new Size(right - tx, 0), TextFormatFlags.WordBreak);
            int top = (Height - s1.Height - s2.Height) / 2;
            TextRenderer.DrawText(g, StateText, StateFont, new Rectangle(tx, top, right - tx, s1.Height), Theme.Ink, back,
                                  TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, HintText, HintFont, new Rectangle(tx, top + s1.Height, right - tx, s2.Height), Theme.Dim, back,
                                  TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            if (ShowFocus) Theme.DrawFocus(g, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height / 2f);
        }
    }

    // Monitors drawn to scale. Click a monitor to put the icon there, in the corner nearest the click.
    class ScreenPicker : Widget
    {
        readonly Settings working;
        readonly Screen[] screens;
        public event Action Changed;

        public ScreenPicker(Settings working, Font font)
        {
            this.working = working;
            screens = Screen.AllScreens;
            Font = font;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
        }

        Rectangle Union()
        {
            Rectangle u = screens[0].Bounds;
            foreach (var sc in screens) u = Rectangle.Union(u, sc.Bounds);
            return u;
        }

        // Screen rectangles in control coordinates.
        RectangleF[] ScreenRects()
        {
            Rectangle u = Union();
            float pad = Px(4);
            float scale = Math.Min((Width - 2 * pad) / u.Width, (Height - 2 * pad) / u.Height);
            float ox = (Width - u.Width * scale) / 2f, oy = (Height - u.Height * scale) / 2f;
            float gap = Px(3);
            var result = new RectangleF[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                Rectangle b = screens[i].Bounds;
                result[i] = new RectangleF(ox + (b.X - u.X) * scale + gap / 2, oy + (b.Y - u.Y) * scale + gap / 2,
                                           b.Width * scale - gap, b.Height * scale - gap);
            }
            return result;
        }

        int SelectedIndex()
        {
            string name = OverlayForm.FindScreen(working.OverlayScreen).DeviceName;
            for (int i = 0; i < screens.Length; i++) if (screens[i].DeviceName == name) return i;
            return 0;
        }

        void Choose(int index, Corner corner)
        {
            working.OverlayScreen = screens[index].Primary ? "" : screens[index].DeviceName;
            working.Corner = corner;
            Invalidate();
            if (Changed != null) Changed();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            RectangleF[] rects = ScreenRects();
            for (int i = 0; i < rects.Length; i++)
            {
                if (!rects[i].Contains(e.Location)) continue;
                bool right = e.X > rects[i].X + rects[i].Width / 2, bottom = e.Y > rects[i].Y + rects[i].Height / 2;
                Choose(i, bottom ? (right ? Corner.BottomRight : Corner.BottomLeft) : (right ? Corner.TopRight : Corner.TopLeft));
                return;
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        // Arrows move the icon between corners; past the edge they go to the next monitor.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int i = SelectedIndex();
            Corner c = working.Corner == Corner.Custom ? Corner.BottomRight : working.Corner;
            bool right = c == Corner.TopRight || c == Corner.BottomRight, bottom = c == Corner.BottomLeft || c == Corner.BottomRight;
            if (e.KeyCode == Keys.Up) bottom = false;
            else if (e.KeyCode == Keys.Down) bottom = true;
            else if (e.KeyCode == Keys.Left) { if (right) right = false; else if (screens.Length > 1) { i = (i + screens.Length - 1) % screens.Length; right = true; } }
            else if (e.KeyCode == Keys.Right) { if (!right) right = true; else if (screens.Length > 1) { i = (i + 1) % screens.Length; right = false; } }
            else return;
            Choose(i, bottom ? (right ? Corner.BottomRight : Corner.BottomLeft) : (right ? Corner.TopRight : Corner.TopLeft));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            RectangleF[] rects = ScreenRects();
            int sel = SelectedIndex();
            for (int i = 0; i < rects.Length; i++)
            {
                RectangleF r = rects[i];
                using (var path = Theme.Round(r, Px(4)))
                {
                    if (i != sel)
                    {
                        var clip = g.Clip;
                        g.SetClip(path);
                        using (var pen = new Pen(Color.FromArgb(60, Theme.Ink), 1))
                            for (float x = r.X + Px(5); x < r.Right; x += Px(6)) g.DrawLine(pen, x, r.Y, x, r.Bottom);
                        g.Clip = clip;
                    }
                    using (var pen = new Pen(Theme.Ink, i == sel ? s * 1.6f : s)) g.DrawPath(pen, path);
                }
                if (screens.Length > 1)
                    TextRenderer.DrawText(g, (i + 1).ToString(), Font, Rectangle.Round(r), i == sel ? Theme.Dim : Theme.Ink, Theme.Bg,
                                          TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            // The icon itself, sized like S / M / L.
            RectangleF sr = rects[sel];
            float dot = Px(working.OverlaySize <= 40 ? 8 : working.OverlaySize >= 96 ? 15 : 11);
            float m = Px(5), dx, dy;
            if (working.Corner == Corner.Custom)
            {
                Rectangle b = screens[sel].Bounds;
                dx = sr.X + sr.Width * Math.Max(0, Math.Min(1, (float)working.OverlayX / b.Width));
                dy = sr.Y + sr.Height * Math.Max(0, Math.Min(1, (float)working.OverlayY / b.Height));
                dx = Math.Min(dx, sr.Right - dot - Px(2));
                dy = Math.Min(dy, sr.Bottom - dot - Px(2));
            }
            else
            {
                bool right = working.Corner == Corner.TopRight || working.Corner == Corner.BottomRight;
                bool bottom = working.Corner == Corner.BottomLeft || working.Corner == Corner.BottomRight;
                dx = right ? sr.Right - m - dot : sr.X + m;
                dy = bottom ? sr.Bottom - m - dot : sr.Y + m;
            }
            using (var b = new SolidBrush(working.ShowOverlay ? Theme.Ink : Theme.Faint)) g.FillEllipse(b, dx, dy, dot, dot);
            if (ShowFocus) Theme.DrawFocus(g, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Px(6));
        }
    }

    // Plain text on the sage background, wrapped to a fixed width.
    class TextLabel : Label
    {
        public TextLabel(string text, Font font, Color color, int width)
        {
            Text = text;
            Font = font;
            ForeColor = color;
            BackColor = Theme.Bg;
            UseMnemonic = false;
            AutoSize = false;
            Size ts = TextRenderer.MeasureText(text.Length == 0 ? " " : text, font, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            Size = new Size(width, ts.Height);
            Padding = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, BackColor,
                                  TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
}
