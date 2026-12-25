using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MuteMyMic
{
    // Settings window: state line on top, "Hotkeys" and "On-screen icon" cards, then the options
    // and microphones as rows with switches. All controls are owner-drawn (Widgets.cs).
    class SettingsForm : ThemedForm
    {
        // Filled in when the user confirms (OK, or "Yes" to "Save the changes?")
        public Settings Result;
        public bool AutostartResult;

        /// <summary>Raised while the user changes overlay options, so the app can show a live preview.</summary>
        public event Action<Settings> PreviewChanged;

        /// <summary>The user clicked the state line: mute or unmute right now.</summary>
        public event Action ToggleRequested;

        static readonly int[] Sizes = { 40, 64, 96 };

        readonly Settings working;
        readonly string originalLanguage;
        readonly ThemeMode originalThemeMode;
        readonly string originalState;
        readonly List<MicInfo> mics;
        readonly List<string> absentExcluded = new List<string>(); // unticked mics that aren't plugged in now
        bool autostart;
        bool muted;
        bool closingViaButton;
        bool built;

        Font fTitle, fState, fBody, fSmall, fCaption, fHead, fValue;

        Panel page;
        ToolTip tips;
        StatusPill status;
        ScreenPicker picker;
        TextLabel cornerLabel;
        readonly List<HotkeyField> hotkeyFields = new List<HotkeyField>();
        readonly HashSet<string> exceptions = new HashSet<string>();  // plugged-in mics the app leaves alone
        PillButton exceptButton;

        // mics: from AudioService (read on the audio thread, so a hung driver can't freeze this window)
        public SettingsForm(Settings current, List<MicInfo> mics, bool muted) : base(true)
        {
            working = current.Clone();
            originalLanguage = L.Current;
            originalThemeMode = Theme.Mode;
            autostart = Autostart.IsEnabled();
            this.muted = muted;

            this.mics = mics ?? new List<MicInfo>();
            foreach (var id in working.ExcludedMics)
                if (!this.mics.Exists(m => m.Id == id)) absentExcluded.Add(id);
                else exceptions.Add(id);

            originalState = State();

            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScroll = true;

            BuildUi();
        }

        static int Px(float logical)
        {
            return Theme.Px(logical);
        }

        /// <summary>The palette changed (chosen here, or the Windows theme changed): rebuild in the new colours,
        /// keeping what was ticked and where the keyboard focus was.</summary>
        public void RebuildForTheme()
        {
            SyncMics();
            BackColor = Theme.Bg;
            Theme.StyleWindow(this);
            BuildUi();
        }

        /// <summary>The app reports the current microphone state.</summary>
        public void SetMuted(bool value)
        {
            muted = value;
            if (status != null) status.SetMuted(value);
        }

        // ---------------------------------------------------------------- UI

        Font F(Font f)
        {
            return Keep(f);
        }

        void MakeFonts()
        {
            fTitle = F(Theme.Display(24f));
            fState = F(Theme.Display(15f));
            fBody = F(Theme.Mono(9f));
            fSmall = F(Theme.Mono(8f));
            fCaption = F(Theme.Mono(7.5f));
            fHead = F(Theme.Mono(8f, FontStyle.Bold));
            fValue = F(Theme.Mono(10.5f));
        }

        static string Caption(string label)
        {
            return label.TrimEnd(':', '：', ' ');
        }

        static string Upper(string s)
        {
            return s.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
        }

        void BuildUi()
        {
            int focusIndex = built ? FocusIndex() : -1;
            SuspendLayout();
            AutoScrollPosition = Point.Empty;
            var oldFonts = new List<Font>(fonts);
            fonts.Clear();
            var old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (var c in old) c.Dispose();
            foreach (var f in oldFonts) f.Dispose();
            hotkeyFields.Clear();
            if (tips != null) tips.Dispose();
            tips = new ToolTip();

            MakeFonts();
            Text = "Mute my Mic — " + L.Get("set.title");

            int pad = Px(22), width = Px(500), inner = width - 2 * pad;
            page = new Panel { BackColor = Theme.Bg, Location = Point.Empty };
            int y = Px(14);

            // Title + language
            var title = new TextLabel("Mute my Mic", fTitle, Theme.Ink, inner - Px(150));
            title.Location = new Point(pad - Px(2), y);
            var lang = new PillButton(L.NativeNames[Math.Max(0, L.IndexOf(working.Language == "" ? L.Current : working.Language))] + "  ▾", false, fSmall);
            lang.Height = Px(30);
            lang.Location = new Point(width - pad - lang.Width, y + (title.Height - lang.Height) / 2);
            lang.AccessibleName = Caption(L.Get("set.language"));
            lang.Click += (s, e) => ShowLanguageMenu(lang);
            page.Controls.Add(title);
            page.Controls.Add(lang);
            y += title.Height + Px(10);

            // State line
            status = new StatusPill
            {
                StateFont = fState,
                HintFont = fSmall,
                StateText = L.Get(muted ? "st.muted" : "st.live"),
                HintText = L.Get("st.hint"),
                Muted = muted,
                Bounds = new Rectangle(pad, y, inner, Px(70)),
            };
            status.AccessibleDescription = L.Get("st.hint");
            status.ToggleRequested += () => { if (ToggleRequested != null) ToggleRequested(); };
            page.Controls.Add(status);
            y += status.Height + Px(12);

            // Cards
            int gap = Px(12), cw = (inner - gap) / 2;
            var hk = new Card();
            var ov = new Card();
            int hkH = BuildHotkeyCard(hk, cw), ovH = BuildOverlayCard(ov, cw);
            int ch = Math.Max(hkH, ovH);
            hk.Bounds = new Rectangle(pad, y, cw, ch);
            ov.Bounds = new Rectangle(pad + cw + gap, y, inner - cw - gap, ch);
            page.Controls.Add(hk);
            page.Controls.Add(ov);
            y += ch + Px(18);

            // Options
            y = SectionHead(L.Get("set.grp_other"), y, pad, inner);
            var rows = new List<OptionRow>();

            var volume = new LevelSlider(working.SoundVolume, fSmall) { Enabled = working.PlaySounds };
            volume.AccessibleName = Caption(L.Get("set.volume"));
            volume.Changed += v => working.SoundVolume = v;
            volume.Released += () => Sounds.Play(true, volume.Value);   // let the user hear the level
            var sound = new OptionRow(L.Get("set.sound"), working.PlaySounds, fBody) { Extra = volume };
            sound.Switch.Changed += v => { working.PlaySounds = v; volume.Enabled = v; };
            rows.Add(sound);

            var anyMods = new OptionRow(L.Get("set.any_mods"), working.HotkeyAnyModifiers, fBody);
            anyMods.Switch.Changed += v => working.HotkeyAnyModifiers = v;
            rows.Add(anyMods);

            var lockRow = new OptionRow(L.Get("set.lock"), working.MuteOnLock, fBody);
            lockRow.Switch.Changed += v => working.MuteOnLock = v;
            rows.Add(lockRow);
            var mutedStart = new OptionRow(L.Get("set.start_muted"), working.StartMuted, fBody)
            {
                Note = L.Get("set.start_muted_note"),
                NoteFont = fCaption,
            };
            mutedStart.Switch.Changed += v => working.StartMuted = v;
            rows.Add(mutedStart);
            var auto = new OptionRow(L.Get("set.autostart"), autostart, fBody);
            auto.Switch.Changed += v => autostart = v;
            rows.Add(auto);

            // Appearance: the window is rebuilt at once in the chosen colours.
            var theme = new Segmented(new[] { L.Get("theme.system"), L.Get("theme.light"), L.Get("theme.dark") }, (int)working.ThemeMode, fCaption)
            {
                Width = inner * 2 / 3,
            };
            theme.Changed += i =>
            {
                working.ThemeMode = (ThemeMode)i;
                Theme.Mode = (ThemeMode)i;
                Theme.Refresh();
                BeginInvoke(new Action(RebuildForTheme));
            };
            rows.Add(new OptionRow(L.Get("set.theme"), theme, fBody));
            y = PlaceRows(rows, y, pad, inner);
            y += Px(18);

            // Microphones
            y = SectionHead(L.Get("set.grp_mics"), y, pad, inner);
            if (mics.Count == 0)
            {
                var none = new TextLabel(L.Get("err.no_mics"), fSmall, Theme.Dim, inner) { Location = new Point(pad, y) };
                page.Controls.Add(none);
                y += none.Height;
            }
            else
            {
                // "All microphones, except:" + a button with the exceptions; no full list on the page.
                exceptButton = new PillButton("", false, fSmall) { Width = inner / 2 };
                exceptButton.Click += (s, e) => ShowExceptionsMenu(exceptButton);
                UpdateExceptButton();
                var row = new OptionRow(L.Get("set.mics_all_except"), exceptButton, fBody) { Last = true };
                y = PlaceRows(new List<OptionRow> { row }, y, pad, inner);
                var hint = new TextLabel(L.Get("set.mics_except_hint"), fCaption, Theme.Dim, inner) { Location = new Point(pad, y + Px(6)) };
                page.Controls.Add(hint);
                y = hint.Bottom;
            }
            y += Px(20);

            // Version + buttons
            var cancel = new PillButton(Upper(L.Get("btn.cancel")), false, fSmall) { DialogResult = DialogResult.Cancel };
            var ok = new PillButton("OK", true, fSmall);
            ok.Click += (s, e) => { Commit(); closingViaButton = true; DialogResult = DialogResult.OK; };
            cancel.Click += (s, e) => closingViaButton = true;
            ok.Location = new Point(width - pad - ok.Width, y);
            cancel.Location = new Point(ok.Left - Px(8) - cancel.Width, y);
            var version = new TextLabel(L.F("set.version", AppInfo.Version), fSmall, Theme.Dim, Math.Max(Px(60), cancel.Left - pad - Px(8)));
            version.Location = new Point(pad, y + (ok.Height - version.Height) / 2);
            page.Controls.Add(version);
            page.Controls.Add(cancel);
            page.Controls.Add(ok);
            y += ok.Height + pad;

            AcceptButton = ok;
            CancelButton = cancel;
            page.Size = new Size(width, y);
            Controls.Add(page);
            ReleaseFocusOnClick(page);
            FitToScreen();
            ResumeLayout(true);
            built = true;
            // Same layout in the new theme / language: put the focus back where the keyboard left it.
            var stops = TabStops();
            if (focusIndex >= 0 && focusIndex < stops.Count) stops[focusIndex].Focus();
        }

        // Position of the focused control in Tab order, kept across a rebuild of the window.
        int FocusIndex()
        {
            return ActiveControl == null ? -1 : TabStops().IndexOf(ActiveControl);
        }

        List<Control> TabStops()
        {
            var list = new List<Control>();
            for (Control c = GetNextControl(this, true); c != null; c = GetNextControl(c, true))
                if (c.CanSelect && c.TabStop) list.Add(c);
            return list;
        }

        // A click on empty space, a card or a label ends a hotkey recording: focus goes back to the window.
        void ReleaseFocusOnClick(Control root)
        {
            if (root is Widget) return;   // widgets take the focus themselves when clicked
            root.MouseDown += (s, e) => ActiveControl = null;
            foreach (Control c in root.Controls) ReleaseFocusOnClick(c);
        }

        int SectionHead(string text, int y, int pad, int inner)
        {
            var head = new TextLabel(Upper(text), fHead, Theme.Ink, inner) { Location = new Point(pad, y) };
            page.Controls.Add(head);
            return head.Bottom + Px(4);
        }

        int PlaceRows(List<OptionRow> rows, int y, int pad, int inner)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Last = i == rows.Count - 1;
                rows[i].Arrange(inner);
                rows[i].Location = new Point(pad, y);
                page.Controls.Add(rows[i]);
                y += rows[i].Height;
            }
            return y;
        }

        int BuildHotkeyCard(Card card, int cw)
        {
            int x = Px(14), w = cw - 2 * x, y = Px(14);
            var head = new TextLabel(Upper(L.Get("set.grp_hotkeys")), fHead, Theme.Ink, w) { Location = new Point(x, y) };
            card.Controls.Add(head);
            y = head.Bottom + Px(8);
            foreach (var info in ActionInfo.All)
            {
                MicAction action = info.Action;
                var cap = new TextLabel(Upper(Caption(L.Get(info.LangKey))), fCaption, Theme.Ink, w) { Location = new Point(x, y) };
                card.Controls.Add(cap);
                y = cap.Bottom + Px(3);
                var field = new HotkeyField(working.HotkeyFor(action), fValue) { Location = new Point(x - Px(2), y), Width = w + Px(4) };
                field.AccessibleName = Caption(L.Get(info.LangKey));
                field.Accept = combo => AcceptHotkey(field, combo);
                tips.SetToolTip(field, Settings.HotkeyToString(field.Value));
                field.Changed += () =>
                {
                    tips.SetToolTip(field, Settings.HotkeyToString(field.Value));
                    working.SetHotkey(action, field.Value);
                };
                hotkeyFields.Add(field);
                card.Controls.Add(field);
                y = field.Bottom + Px(8);
            }
            var hint = new TextLabel(L.Get("set.hotkey_hint"), fCaption, Theme.Dim, w) { Location = new Point(x, y) };
            card.Controls.Add(hint);
            return hint.Bottom + Px(14);
        }

        int BuildOverlayCard(Card card, int cw)
        {
            int x = Px(14), w = cw - 2 * x, y = Px(10);
            var show = new Pill(working.ShowOverlay);
            show.AccessibleName = L.Get("set.show_overlay");
            var head = new TextLabel(Upper(L.Get("set.grp_overlay")), fHead, Theme.Ink, w - show.Width - Px(6));
            show.Location = new Point(cw - x - show.Width + Px(3), y);
            head.Location = new Point(x, y + Math.Max(0, (show.Height - head.Height) / 2));
            card.Controls.Add(head);
            card.Controls.Add(show);
            y = Math.Max(show.Bottom, head.Bottom) + Px(4);

            var showText = new TextLabel(L.Get("set.show_overlay"), fCaption, Theme.Dim, w) { Location = new Point(x, y) };
            card.Controls.Add(showText);
            y = showText.Bottom + Px(8);

            picker = new ScreenPicker(working, fCaption) { Bounds = new Rectangle(x, y, w, Px(74)) };
            picker.AccessibleName = Caption(L.Get("set.corner"));
            picker.Changed += () => { UpdateCornerLabel(); RaisePreview(); };
            card.Controls.Add(picker);
            y = picker.Bottom + Px(6);

            cornerLabel = new TextLabel("", fCaption, Theme.Ink, w) { Location = new Point(x, y) };
            cornerLabel.Height = CornerTextHeight(w, MonitorNumber());
            UpdateCornerLabel();
            card.Controls.Add(cornerLabel);
            y = cornerLabel.Bottom + Px(8);

            int sizeIndex = Array.IndexOf(Sizes, working.OverlaySize);
            var size = new Segmented(new[] { L.Get("size.s"), L.Get("size.m"), L.Get("size.l") }, sizeIndex >= 0 ? sizeIndex : 1, fCaption)
            {
                Bounds = new Rectangle(x, y, w, Px(28)),
            };
            size.AccessibleName = Caption(L.Get("set.size"));
            size.Changed += i => { working.OverlaySize = Sizes[i]; picker.Invalidate(); RaisePreview(); };
            card.Controls.Add(size);
            y = size.Bottom + Px(8);

            show.Changed += v => { working.ShowOverlay = v; picker.Invalidate(); RaisePreview(); };

            var drag = new TextLabel(L.Get("set.drag_hint"), fCaption, Theme.Dim, w) { Location = new Point(x, y) };
            card.Controls.Add(drag);
            return drag.Bottom + Px(14);
        }

        void UpdateCornerLabel()
        {
            if (cornerLabel == null) return;
            cornerLabel.Text = CornerText(working.Corner, MonitorNumber());
            cornerLabel.Invalidate();
        }

        // The chosen monitor's number as shown to the user, 0 when there is only one.
        int MonitorNumber()
        {
            Screen[] all = Screen.AllScreens;
            if (all.Length < 2) return 0;
            string name = OverlayForm.FindScreen(working.OverlayScreen).DeviceName;
            return Array.FindIndex(all, sc => sc.DeviceName == name) + 1;
        }

        static string CornerText(Corner corner, int monitor)
        {
            string text = corner == Corner.Custom ? L.Get("corner.custom")
                        : L.Get(new[] { "corner.tl", "corner.tr", "corner.bl", "corner.br" }[(int)corner]);
            return monitor > 0 ? Caption(L.Get("set.monitor")) + " " + monitor + " · " + text : text;
        }

        // Room for the longest choice, which takes two lines in some languages: the text changes while the window is open.
        int CornerTextHeight(int width, int monitor)
        {
            int height = 0;
            foreach (Corner c in Enum.GetValues(typeof(Corner)))
                height = Math.Max(height, TextRenderer.MeasureText(CornerText(c, monitor), fCaption, new Size(width, 0),
                                                                   TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height);
            return height;
        }

        void UpdateExceptButton()
        {
            var names = new List<string>();
            foreach (var m in mics) if (exceptions.Contains(m.Id)) names.Add(ShortName(m.Name));
            string list = names.Count == 0 ? L.Get("set.mics_no_except") : string.Join(", ", names);
            exceptButton.Text = list + "  ▾";
            // The button has a fixed width and cuts long lists: the full list in a tooltip and for Narrator.
            exceptButton.AccessibleDescription = list;
            if (tips != null) tips.SetToolTip(exceptButton, list);
            exceptButton.Invalidate();
        }

        // "Microphone (Realtek(R) Audio)" -> "Realtek(R) Audio": the device part is what tells them apart.
        static string ShortName(string name)
        {
            int open = name.IndexOf('(');
            if (open > 0 && name.EndsWith(")")) return name.Substring(open + 1, name.Length - open - 2);
            return name;
        }

        // Ticked = left alone. The menu stays open while ticking, so several can be chosen at once.
        void ShowExceptionsMenu(Control anchor)
        {
            var menu = new ContextMenuStrip { Font = fBody, ShowImageMargin = false, ShowCheckMargin = true, Renderer = new ThemeMenuRenderer() };
            foreach (var m in mics)
            {
                MicInfo mic = m;
                var item = new ToolStripMenuItem(m.Name) { Checked = exceptions.Contains(m.Id), CheckOnClick = true };
                item.CheckedChanged += (s, e) =>
                {
                    if (item.Checked) exceptions.Add(mic.Id); else exceptions.Remove(mic.Id);
                    UpdateExceptButton();
                };
                menu.Items.Add(item);
            }
            menu.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        void ShowLanguageMenu(Control anchor)
        {
            var menu = new ContextMenuStrip { Font = fBody, ShowImageMargin = false, ShowCheckMargin = true, Renderer = new ThemeMenuRenderer() };
            string currentCode = working.Language == "" ? L.Current : working.Language;
            for (int i = 0; i < L.Codes.Length; i++)
            {
                string code = L.Codes[i];
                var item = new ToolStripMenuItem(L.NativeNames[i]) { Checked = code == currentCode };
                item.Click += (s, e) =>
                {
                    if (code == currentCode) return;
                    SyncMics();
                    working.Language = code;
                    L.Set(code);
                    BeginInvoke(new Action(BuildUi)); // rebuild in the new language
                };
                menu.Items.Add(item);
            }
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        // ---------------------------------------------------------------- overlay dragging

        /// <summary>The user dropped the on-screen icon at a new place (top-left corner, screen pixels).</summary>
        public void OverlayMoved(Point topLeft)
        {
            Screen screen = Screen.FromPoint(new Point(topLeft.X + Px(8), topLeft.Y + Px(8)));
            if (OverlayForm.FindScreen(working.OverlayScreen).DeviceName != screen.DeviceName)
                working.OverlayScreen = screen.Primary ? "" : screen.DeviceName;
            working.OverlayX = topLeft.X - screen.Bounds.X;
            working.OverlayY = topLeft.Y - screen.Bounds.Y;
            working.Corner = Corner.Custom;
            if (picker != null) picker.Invalidate();
            UpdateCornerLabel();
        }

        // ---------------------------------------------------------------- state

        void SyncMics()
        {
            var excluded = new List<string>(absentExcluded);
            foreach (var m in mics) if (exceptions.Contains(m.Id)) excluded.Add(m.Id);
            working.ExcludedMics = excluded;
        }

        string State()
        {
            return working.Serialize() + autostart;
        }

        void Commit()
        {
            SyncMics();
            if (working.Language == "") working.Language = L.Current;
            Result = working;
            AutostartResult = autostart;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && tips != null) tips.Dispose();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RaisePreview();
            Activate();
        }

        // On small or heavily scaled screens the window would run past the bottom edge:
        // cap its height and let the content scroll instead.
        void FitToScreen()
        {
            Rectangle wa = Screen.FromPoint(built ? Location : Cursor.Position).WorkingArea;
            int max = wa.Height - Px(40);
            int h = Math.Min(page.Height, max);
            int w = page.Width + (page.Height > max ? SystemInformation.VerticalScrollBarWidth : 0);
            ClientSize = new Size(w, h);
            if (built && Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closingViaButton && DialogResult != DialogResult.OK)
            {
                SyncMics();
                if (State() != originalState)
                {
                    var answer = MessageBox.Show(this, L.Get("ask.save"), "Mute my Mic",
                                                 MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (answer == DialogResult.Cancel)
                    {
                        e.Cancel = true;
                        return;
                    }
                    if (answer == DialogResult.Yes)
                    {
                        Commit();
                        DialogResult = DialogResult.OK;
                    }
                }
            }
            if (DialogResult != DialogResult.OK)
            {
                L.Set(originalLanguage);
                Theme.Mode = originalThemeMode;   // cancelled: back to the colours from before
                Theme.Refresh();
            }
            base.OnFormClosing(e);
        }

        void RaisePreview()
        {
            if (PreviewChanged != null) PreviewChanged(working);
        }

        // ---------------------------------------------------------------- hotkey checks

        bool AcceptHotkey(HotkeyField field, Keys combo)
        {
            if (combo == Keys.None) return true;
            Keys key = combo & Keys.KeyCode;
            bool hasModifier = (combo & Keys.Modifiers) != Keys.None;

            bool isTypingKey = (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9)
                               || key == Keys.Space || key == Keys.Back || key == Keys.Tab;
            if (!hasModifier && isTypingKey)
            {
                MessageBox.Show(this, L.Get("warn.typing_key"), "Mute my Mic", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            foreach (var other in hotkeyFields)
            {
                if (other != field && other.Value == combo)
                {
                    MessageBox.Show(this, L.F("warn.dup_key", Settings.HotkeyToString(combo)), "Mute my Mic",
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return false;
                }
            }

            // Keys and buttons that do something useful on their own in other programs
            bool hasOwnJob = key == Keys.End || key == Keys.Home || key == Keys.Delete || key == Keys.Escape || key == Keys.Return
                             || key == Keys.PageUp || key == Keys.PageDown
                             || key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right
                             || Settings.IsMouseButton(key);
            if (!hasModifier && hasOwnJob && combo != field.Value)
            {
                var answer = MessageBox.Show(this, L.F("warn.steals_key", Settings.HotkeyToString(combo)), "Mute my Mic",
                                             MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer != DialogResult.Yes) return false;
            }
            return true;
        }
    }
}
