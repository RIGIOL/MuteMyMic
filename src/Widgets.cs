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
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); held.Clear(); Invalidate(); }

        // Keys held down right now, so a key that auto-repeats acts once, not ten times a second.
        readonly HashSet<Keys> held = new HashSet<Keys>();

        /// <summary>Inside OnKeyDown, after base.OnKeyDown: true when this is the auto-repeat of a held key.</summary>
        protected bool Repeat { get; private set; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Repeat = !held.Add(e.KeyCode);
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            held.Remove(e.KeyCode);
            base.OnKeyUp(e);
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        // Clicking any control takes the focus, so a hotkey field that was waiting for a key stops waiting.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (GetStyle(ControlStyles.Selectable) && CanFocus && !Focused) Focus();
            base.OnMouseDown(e);
        }

        /// <summary>Outline rectangle for the whole control, aligned to whole pixels.</summary>
        protected RectangleF Outline(int inset)
        {
            return Theme.Frame(new Rectangle(inset, inset, Width - 2 * inset, Height - 2 * inset));
        }

        protected void PaintFocus(Graphics g)
        {
            if (ShowFocus) Theme.DrawFocus(g, Outline(0), Height / 2f);
        }

        protected bool ShowFocus
        {
            get { return Focused && ShowFocusCues; }
        }

        protected static int Px(float v)
        {
            return Theme.Px(v);
        }

        // ---------------------------------------------------------------- screen readers
        // Owner-drawn controls tell Narrator their state through these; the defaults change nothing.

        protected virtual string AccessibleNameNow { get { return null; } }       // null = AccessibleName / Text
        protected virtual string AccessibleValueNow { get { return null; } }
        protected virtual AccessibleStates AccessibleExtraStates { get { return AccessibleStates.None; } }
        protected virtual string AccessibleActionName { get { return null; } }    // null = no default action
        protected virtual void AccessibleDoAction() { }

        /// <summary>Tells screen readers that the name, value or state just changed.</summary>
        protected void NotifyAccessible(AccessibleEvents what)
        {
            if (IsHandleCreated) AccessibilityNotifyClients(what, -1);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new WidgetAccessible(this);
        }

        sealed class WidgetAccessible : ControlAccessibleObject
        {
            readonly Widget w;

            public WidgetAccessible(Widget owner) : base(owner) { w = owner; }

            public override string Name
            {
                get { return w.AccessibleNameNow ?? base.Name; }
                set { base.Name = value; }
            }

            public override string Value
            {
                get { return w.AccessibleValueNow ?? base.Value; }
                set { base.Value = value; }
            }

            public override AccessibleStates State
            {
                get { return base.State | w.AccessibleExtraStates; }
            }

            public override string DefaultAction
            {
                get { return w.AccessibleActionName ?? base.DefaultAction; }
            }

            public override void DoDefaultAction()
            {
                if (w.AccessibleActionName != null) w.AccessibleDoAction();
                else base.DoDefaultAction();
            }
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
                NotifyAccessible(AccessibleEvents.StateChange);
                if (Changed != null) Changed(on);
            }
        }

        protected override AccessibleStates AccessibleExtraStates
        {
            get { return on ? AccessibleStates.Checked : AccessibleStates.None; }
        }

        protected override string AccessibleActionName { get { return "Toggle"; } }
        protected override void AccessibleDoAction() { if (Enabled) Checked = !Checked; }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && Enabled) Checked = !Checked;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && !Repeat) Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            RectangleF r = Outline(Px(3));
            Color ink = Enabled ? Theme.Ink : Theme.Faint;
            using (var path = Theme.Round(r, r.Height / 2))
            using (var pen = new Pen(ink, s))
            {
                if (on)
                {
                    // Filled capsule with a paper-coloured knob on the right.
                    using (var b = new SolidBrush(ink)) g.FillPath(b, path);
                    g.DrawPath(pen, path);
                    float knob = r.Height - Px(6);
                    using (var b = new SolidBrush(Theme.Bg))
                        g.FillEllipse(b, r.Right - Px(3) - knob, r.Y + Px(3), knob, knob);
                }
                else
                {
                    // Outlined capsule; the knob is the left end's own circle, so the lines never double up.
                    g.DrawPath(pen, path);
                    g.DrawEllipse(pen, r.X, r.Y, r.Height, r.Height);
                }
            }
            PaintFocus(g);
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
            if (e.KeyCode == Keys.Space && !Repeat) PerformClick();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            RectangleF r = Outline(Px(1));
            Color fill = filled ? Theme.Ink : (Hover ? Theme.Soft : Theme.Bg);
            using (var path = Theme.Round(r, r.Height / 2))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var pen = new Pen(Theme.Ink, s)) g.DrawPath(pen, path);
            }
            var tr = new Rectangle(Px(14), 0, Width - Px(28), Height);
            TextRenderer.DrawText(g, Text, Font, tr, filled ? Theme.Bg : Theme.Ink, fill,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                                  | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            PaintFocus(g);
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
            using (var path = Theme.Round(Theme.Frame(ClientRectangle), Theme.Px(20)))
                e.Graphics.DrawPath(pen, path);
        }
    }

    // A line of the options list: wrapped text, a switch (or another control) on the right,
    // hairlines between lines.
    class OptionRow : Widget
    {
        public readonly Pill Switch;   // null when the row was built around another control
        readonly Control right;
        public Control Extra;     // optional control under the text (the volume slider)
        public string Note;       // optional grey explanation under the text
        public Font NoteFont;
        public bool Last;
        Rectangle textRect, noteRect;

        public OptionRow(string text, bool value, Font font) : this(text, new Pill(value), font)
        {
            Switch = (Pill)right;
        }

        public OptionRow(string text, Control rightControl, Font font)
        {
            // Only a container: Tab goes straight to the switch inside, not to an invisible stop on the row.
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Text = text;
            Font = font;
            right = rightControl;
            Controls.Add(right);
            right.AccessibleName = text;
        }

        /// <summary>Sizes the row for the given width and lays out its children.</summary>
        public void Arrange(int width)
        {
            int padY = Px(10), gap = Px(14);
            Control Switch = right;
            int textWidth = width - Switch.Width - gap;
            Size ts = TextRenderer.MeasureText(Text, Font, new Size(textWidth, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            textRect = new Rectangle(0, padY, textWidth, ts.Height);
            int h = padY + ts.Height;
            noteRect = Rectangle.Empty;
            if (!string.IsNullOrEmpty(Note) && NoteFont != null)
            {
                Size ns = TextRenderer.MeasureText(Note, NoteFont, new Size(textWidth, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                noteRect = new Rectangle(0, h + Px(3), textWidth, ns.Height);
                h = noteRect.Bottom;
            }
            if (Extra != null)
            {
                Extra.Location = new Point(0, h + Px(8));
                Extra.Width = textWidth;
                if (!Controls.Contains(Extra)) Controls.Add(Extra);
                h = Extra.Bottom;
            }
            h += padY;
            h = Math.Max(h, Switch.Height + 2 * Px(8));   // a tall control (button) must not cover the hairlines
            Size = new Size(width, h);
            int top = Extra != null ? padY + (ts.Height - Switch.Height) / 2 : (h - Switch.Height) / 2;
            Switch.Location = new Point(width - Switch.Width, Math.Max(Px(4), top));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            TextRenderer.DrawText(g, Text, Font, textRect, Theme.Ink, Theme.Bg, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            if (!noteRect.IsEmpty)
                TextRenderer.DrawText(g, Note, NoteFont, noteRect, Theme.Dim, Theme.Bg, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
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
            AccessibleDescription = Settings.HotkeyToString(value);
            Height = Px(32);
        }

        public void SetValue(Keys combo)
        {
            Value = combo;
            partial = null;
            AccessibleDescription = Settings.HotkeyToString(combo);
            Invalidate();
            NotifyAccessible(AccessibleEvents.ValueChange);
            if (Changed != null) Changed();
        }

        Rectangle ClearBox
        {
            get { return new Rectangle(Width - Px(28), 0, Px(28), Height); }
        }

        // Focus alone does not record: Tab must be able to pass through the field.
        // A click, Enter or Space starts recording; one combination later it stops again.
        bool recording;

        protected override string AccessibleValueNow { get { return Settings.HotkeyToString(Value); } }

        protected override string AccessibleActionName { get { return "Record"; } }
        protected override void AccessibleDoAction() { Focus(); StartRecording(); }

        void StartRecording()
        {
            recording = true;
            partial = null;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Tab) return false;      // Tab / Shift+Tab always move the focus
            if (recording) return true;             // every other key, arrows and Enter included, is a candidate
            return key == Keys.Enter || key == Keys.Space || key == Keys.Delete || key == Keys.Back;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Repeat)
            {
                // The Enter that started recording, still held, must not be recorded as the hotkey.
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (!recording)
            {
                if (e.Modifiers != Keys.None) return;
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                {
                    StartRecording();
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back)
                {
                    if (Value != Keys.None) SetValue(Keys.None);   // keyboard twin of the cross
                    e.Handled = e.SuppressKeyPress = true;
                }
                return;
            }
            e.SuppressKeyPress = true;
            e.Handled = true;
            Keys key = e.KeyCode;
            if (key == Keys.Escape && e.Modifiers == Keys.None)
            {
                Release();   // Esc: stop waiting, keep the old value
                return;
            }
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
                Release();
                return;
            }
            Keys button = e.Button == MouseButtons.Middle ? Keys.MButton
                        : e.Button == MouseButtons.XButton1 ? Keys.XButton1
                        : e.Button == MouseButtons.XButton2 ? Keys.XButton2
                        : Keys.None;
            Focus();
            if (button != Keys.None) Try(Control.ModifierKeys | button);
            else if (e.Button == MouseButtons.Left) StartRecording();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Invalidate(ClearBox);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            partial = null;
            recording = false;
            base.OnLostFocus(e);
        }

        // One combination per click: after it is taken (or refused) the field stops listening,
        // so keys pressed afterwards for other things are never recorded by accident.
        void Try(Keys combo)
        {
            partial = null;
            if (Accept == null || Accept(combo)) SetValue(combo);
            Release();
        }

        // Stops listening but keeps the focus here, so Tab carries on from this field.
        void Release()
        {
            partial = null;
            recording = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            RectangleF r = Outline(0);
            using (var path = Theme.Round(r, Px(9)))
            {
                if (recording || Hover) using (var b = new SolidBrush(Theme.Soft)) g.FillPath(b, path);
                // Idle outline in Dim, not Faint: a border must stand out at least 3:1 from the page.
                using (var pen = new Pen(recording ? Theme.Ink : Theme.Dim, s)) g.DrawPath(pen, path);
            }
            Color back = recording || Hover ? Theme.Soft : Theme.Bg;
            // While recording the box says so, instead of still showing the old combination.
            string text = partial ?? (recording ? L.Get("hk.press") : Settings.HotkeyToString(Value));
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
            if (ShowFocus && !recording) Theme.DrawFocus(g, r, Px(9));   // reached with Tab, not listening yet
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
            AccessibleRole = AccessibleRole.ComboBox;   // one choice out of a few, changed with the arrows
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
                NotifyAccessible(AccessibleEvents.ValueChange);
                if (Changed != null) Changed(selected);
            }
        }

        protected override string AccessibleValueNow
        {
            get { return selected >= 0 && selected < items.Length ? items[selected] : ""; }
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
            RectangleF r = Outline(0);
            float w = r.Width / items.Length;
            using (var outline = Theme.Round(r, r.Height / 2))
            {
                if (selected >= 0)
                {
                    // A real shape for the chosen cell (a clipped rectangle has jagged, un-smoothed ends).
                    var cellRect = new RectangleF(r.X + w * selected, r.Y, w, r.Height);
                    using (var cellPath = Theme.RoundEnds(cellRect, r.Height / 2, selected == 0, selected == items.Length - 1))
                    using (var b = new SolidBrush(Theme.Ink))
                        g.FillPath(b, cellPath);
                }
                using (var pen = new Pen(Theme.Ink, s))
                {
                    for (int i = 1; i < items.Length; i++)
                    {
                        float x = (float)Math.Round(r.X + w * i) + s / 2;
                        if (i != selected && i != selected + 1) g.DrawLine(pen, x, r.Y + Px(6), x, r.Bottom - Px(6));
                    }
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
            PaintFocus(g);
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
                NotifyAccessible(AccessibleEvents.ValueChange);
                if (Changed != null) Changed(v);
            }
        }

        protected override string AccessibleValueNow { get { return value + "%"; } }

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

        static bool IsSliderKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down
                || k == Keys.Home || k == Keys.End || k == Keys.PageUp || k == Keys.PageDown;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return IsSliderKey(keyData) || base.IsInputKey(keyData);
        }

        // Arrows: 5 %, Page Up / Down: 25 %, Home / End: silent / full — like a standard slider.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value -= 5; break;
                case Keys.Right: case Keys.Up: Value += 5; break;
                case Keys.PageDown: Value -= 25; break;
                case Keys.PageUp: Value += 25; break;
                case Keys.Home: Value = 0; break;
                case Keys.End: Value = 100; break;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (IsSliderKey(e.KeyCode) && Released != null) Released();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            Color ink = Enabled ? Theme.Ink : Theme.Faint;
            RectangleF r = Outline(0);
            float fillW = r.Width * value / 100f;
            using (var outline = Theme.Round(r, r.Height / 2))
            {
                // The filled part is its own capsule, so its ends are smoothed like the outline.
                if (value > 0)
                    using (var fillPath = Theme.Round(new RectangleF(r.X, r.Y, Math.Max(fillW, r.Height), r.Height), r.Height / 2))
                    using (var b = new SolidBrush(ink))
                        g.FillPath(b, fillPath);
                using (var pen = new Pen(ink, s)) g.DrawPath(pen, outline);
            }
            string text = value + "%";
            Size ts = TextRenderer.MeasureText(text, Font);
            var tr = new Rectangle(Width - ts.Width - Px(10), 0, ts.Width, Height);
            bool covered = fillW > tr.X;
            TextRenderer.DrawText(g, text, Font, tr, covered ? Theme.Bg : ink, covered ? ink : Theme.Bg,
                                  TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            PaintFocus(g);
        }
    }

    // Big status line: round mic button and the state text; a click mutes or unmutes.
    class StatusPill : Widget
    {
        bool muted;
        string stateText = "";
        public string HintText = "";
        public Font StateFont, HintFont;
        public event Action ToggleRequested;

        /// <summary>"Microphone is off / on": drawn, and also what Narrator reads as the name.</summary>
        public string StateText
        {
            get { return stateText; }
            set
            {
                if (value == stateText) return;
                stateText = value ?? "";
                Invalidate();
                NotifyAccessible(AccessibleEvents.NameChange);
            }
        }

        protected override string AccessibleNameNow { get { return stateText; } }

        /// <summary>Icon and text for the current state, in the current language.</summary>
        public void SetMuted(bool value)
        {
            Muted = value;
            StateText = L.Get(value ? "st.muted" : "st.live");
        }

        protected override string AccessibleActionName { get { return "Toggle"; } }
        protected override void AccessibleDoAction() { if (ToggleRequested != null) ToggleRequested(); }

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

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && ToggleRequested != null) ToggleRequested();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && !Repeat && ToggleRequested != null) ToggleRequested();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            float s = Theme.Stroke;
            RectangleF r = Outline(0);
            using (var pen = new Pen(Theme.Ink, s))
            using (var path = Theme.Round(r, r.Height / 2))
            {
                if (Hover) using (var b = new SolidBrush(Theme.Soft)) g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            Color back = Hover ? Theme.Soft : Theme.Bg;

            // Mic button, on whole pixels so its outline is as clean as the capsule's
            int d = Height - Px(20);
            RectangleF circle = Theme.Frame(new Rectangle(Px(10), (Height - d) / 2, d, d));
            using (var b = new SolidBrush(muted ? Theme.Ink : back)) g.FillEllipse(b, circle);
            using (var pen = new Pen(Theme.Ink, s)) g.DrawEllipse(pen, circle);
            float ic = d * 0.5f;
            Theme.DrawMic(g, new RectangleF(circle.X + (circle.Width - ic) / 2, circle.Y + (circle.Height - ic) / 2, ic, ic),
                          muted ? Theme.Bg : Theme.Ink, muted, Math.Max(1.2f, 1.5f * Theme.K));

            // Texts
            int tx = (int)circle.Right + Px(14);
            int right = Width - Px(18);
            Size s1 = TextRenderer.MeasureText(StateText, StateFont);
            Size s2 = TextRenderer.MeasureText(g, HintText, HintFont, new Size(right - tx, 0), TextFormatFlags.WordBreak);
            int top = (Height - s1.Height - s2.Height) / 2;
            TextRenderer.DrawText(g, StateText, StateFont, new Rectangle(tx, top, right - tx, s1.Height), Theme.Ink, back,
                                  TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, HintText, HintFont, new Rectangle(tx, top + s1.Height, right - tx, s2.Height), Theme.Dim, back,
                                  TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            PaintFocus(g);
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
                RectangleF r = Theme.Frame(Rectangle.Round(rects[i]));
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
            if (ShowFocus) Theme.DrawFocus(g, Outline(0), Px(6));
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
