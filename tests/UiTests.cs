using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MuteMyMic
{
    // The real windows, settings file and tray app, with simulated microphones. run.ps1 starts this on an
    // invisible desktop, so no window covers the user's screen or takes the keyboard.
    static class UiTests
    {
        const BindingFlags All = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_HOTKEY = 0x312;
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int kind);

        static object Get(object o, string field) { return o.GetType().GetField(field, All).GetValue(o); }
        static object Call(object o, string method, params object[] args) { return o.GetType().GetMethod(method, All).Invoke(o, args); }

        static void Pump(int ms)
        {
            var w = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(5); } while (w.ElapsedMilliseconds < ms);
        }

        static void Press(Control c, Keys k)
        {
            PostMessage(c.Handle, WM_KEYDOWN, (IntPtr)(int)k, IntPtr.Zero);
            PostMessage(c.Handle, WM_KEYUP, (IntPtr)(int)k, (IntPtr)unchecked((int)0xC0000001));
            Pump(20);
        }

        static IEnumerable<Control> Walk(Control c)
        {
            foreach (Control k in c.Controls) { yield return k; foreach (var x in Walk(k)) yield return x; }
        }

        static string Ini { get { return Path.Combine(TestPaths.Data, "MuteMyMic", "settings.ini"); } }

        // Pictures of the windows, to look at after a change: tests\_out\shots
        static void Shot(Form f, string name)
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shots");
            Directory.CreateDirectory(dir);
            using (var b = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                b.Save(Path.Combine(dir, name + ".png"));
            }
        }

        public static void RunWindows() { SettingsFile(); Helpers(); Layout(); Keyboard(); Leaks(); Overlay(); }
        public static void RunApp() { TheApp(); }

        // ------------------------------------------------------------ settings.ini

        static void SettingsFile()
        {
            T.Head("settings.ini");
            T.Check("no file means first run", Settings.Load().Language == "");
            var s = new Settings
            {
                Language = "ru", Hotkey = Keys.End, HotkeyMute = Keys.Control | Keys.XButton1, HotkeyUnmute = Keys.Alt | Keys.F5,
                PlaySounds = false, SoundVolume = 35, ShowOverlay = false, OverlayScreen = @"\\.\DISPLAY2", Corner = Corner.Custom,
                OverlayX = -20, OverlayY = 40, OverlaySize = 96, MuteOnLock = true, StartMuted = true, HotkeyAnyModifiers = false,
                ThemeMode = ThemeMode.Dark,
            };
            s.ExcludedMics.AddRange(new[] { "{0.0.1.00000000}.{a}", "{0.0.1.00000000}.{b}" });
            s.Save();
            T.Check("every setting survives saving and loading", Settings.Load().Serialize() == s.Serialize(), Settings.Load().Serialize());

            File.WriteAllText(Ini, "Language=xx\r\nHotkey=999999999\r\nHotkeyMute=1\r\nSoundVolume=500\r\nCorner=17\r\n"
                                   + "OverlaySize=5000\r\nThemeMode=9\r\nOverlayX=abc\r\n=\r\ngarbage\r\n");
            Settings d = new Settings(), g = Settings.Load();
            T.Check("nonsense values fall back to defaults", g.Hotkey == d.Hotkey && g.HotkeyMute == Keys.None && g.SoundVolume == d.SoundVolume
                    && g.Corner == d.Corner && g.OverlaySize == d.OverlaySize && g.ThemeMode == d.ThemeMode && g.Language != "");
            File.WriteAllText(Ini, ""); T.Check("empty file does not crash", Settings.Load() != null);
            File.WriteAllBytes(Ini, new byte[] { 0, 255, 254, 1, 2, 3, 10, 61, 61, 0 }); T.Check("binary garbage does not crash", Settings.Load() != null);

            s.Save();
            string before = File.ReadAllText(Ini);
            using (File.Open(Ini, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                T.Check("a locked file is not taken for a first run", Settings.Load().Language != "");
            T.Check("a locked file is not overwritten", File.ReadAllText(Ini) == before);
            File.Delete(Ini);
        }

        static void Helpers()
        {
            T.Head("small functions");
            Func<string, string> exe = c => (string)typeof(Autostart).GetMethod("ExePart", All).Invoke(null, new object[] { c });
            T.Check("autostart path, quoted", exe("\"C:\\a b\\M.exe\" --autostart") == "C:\\a b\\M.exe");
            T.Check("autostart path, plain", exe("C:\\ab\\M.exe --autostart") == "C:\\ab\\M.exe");

            int longest = 0;
            foreach (string code in L.Codes)
            {
                L.Set(code);
                foreach (string state in new[] { "tip.muted", "tip.live" })
                    foreach (Keys k in new[] { Keys.End, Keys.XButton2, Keys.Control | Keys.Alt | Keys.Shift | Keys.MButton })
                    {
                        string tip = "Mute my Mic — " + L.Get(state) + " (" + Settings.HotkeyToString(k) + ")";
                        longest = Math.Max(longest, ((string)typeof(TrayApp).GetMethod("FitTooltip", All).Invoke(null, new object[] { tip })).Length);
                    }
            }
            T.Check("tray tooltip fits 63 characters in every language", longest <= 63, longest.ToString());

            var bindings = new Dictionary<Keys, MicAction> { { Keys.XButton1, MicAction.Toggle }, { Keys.Shift | Keys.XButton1, MicAction.Mute } };
            foreach (bool any in new[] { true, false })
            {
                var a = new object[] { Keys.XButton1, Keys.Control | Keys.Shift, null };
                bool hit = (bool)typeof(MouseHookThread).GetMethod("Find", All).Invoke(new MouseHookThread(IntPtr.Zero, bindings, any), a);
                T.Check("mouse button with extra modifiers, 'any modifiers' = " + any, any ? hit && (MicAction)a[2] == MicAction.Mute : !hit);
            }
        }

        // ------------------------------------------------------------ layout in every language and theme

        static List<MicInfo> Mics()
        {
            return new List<MicInfo>
            {
                new MicInfo { Id = "A", Name = "Microphone (Realtek(R) Audio)" },
                new MicInfo { Id = "B", Name = "Headset (A very long wireless headset name Pro Max 2)" },
            };
        }

        static int TextHeight(string text, Font font, int width) { return TextRenderer.MeasureText(text, font, new Size(width, 0), Wrap).Height; }
        static int TextWidth(string text, Font font) { return TextRenderer.MeasureText(text, font).Width; }

        // Controls outside their parent, controls on top of each other, texts that do not fit.
        static string Problems(Form f)
        {
            var bad = new List<string>();
            foreach (var c in new List<Control>(Walk(f)))
            {
                Size room = c.Parent.ClientSize;
                if (!(c.Parent is Form) && (c.Left < -1 || c.Top < -1 || c.Right > room.Width + 1 || c.Bottom > room.Height + 1))
                    bad.Add("outside its parent: " + c.GetType().Name + " '" + c.Text + "'");
                var siblings = c.Parent.Controls;
                for (int i = siblings.IndexOf(c) + 1; i < siblings.Count; i++)
                {
                    Rectangle common = Rectangle.Intersect(siblings[i].Bounds, c.Bounds);
                    if (common.Width > 1 && common.Height > 1) bad.Add("overlap: '" + c.Text + "' and '" + siblings[i].Text + "'");
                }
                if (c is TextLabel && c.Text != "" && TextHeight(c.Text, c.Font, c.Width) > c.Height + 1) bad.Add("text cut: '" + c.Text + "'");
                // The exceptions button (with the arrow) cuts long lists on purpose and has a tooltip.
                if (c is PillButton && !c.Text.Contains("▾") && TextWidth(c.Text, c.Font) > c.Width - Theme.Px(28) + 8) bad.Add("button text cut: '" + c.Text + "'");
                var choice = c as Segmented;
                if (choice != null)
                    foreach (string item in (string[])Get(choice, "items"))
                        if (TextWidth(item, choice.Font) - 6 > choice.Width / 3) bad.Add("choice cut: '" + item + "'");
                var state = c as StatusPill;
                if (state != null)
                {
                    int w = state.Width - Theme.Px(18) - (Theme.Px(10) + state.Height - Theme.Px(20) + Theme.Px(14));
                    if (TextWidth(state.StateText, state.StateFont) - 6 > w) bad.Add("state cut: '" + state.StateText + "'");
                    if (TextRenderer.MeasureText(state.StateText, state.StateFont).Height + TextHeight(state.HintText, state.HintFont, w) > state.Height)
                        bad.Add("state line too tall: '" + state.HintText + "'");
                }
            }
            return string.Join(" | ", bad);
        }

        // The corner text changes while the window is open: every choice must fit into the label.
        static string CornerProblems(SettingsForm f)
        {
            string bad = "";
            var label = (TextLabel)Get(f, "cornerLabel");
            foreach (Corner c in Enum.GetValues(typeof(Corner)))
            {
                ((Settings)Get(f, "working")).Corner = c;
                Call(f, "UpdateCornerLabel");
                if (TestScreen.Monitor > 0 && !label.Text.Contains(" 2 · ")) bad += " | no monitor number: '" + label.Text + "'";
                if (TextHeight(label.Text, label.Font, label.Width) > label.Height) bad += " | corner text cut: '" + label.Text + "'";
            }
            return bad;
        }

        static void Layout()
        {
            T.Head("layout in 13 languages");
            foreach (string code in L.Codes)
                foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
                {
                    TestScreen.Monitor = mode == ThemeMode.Dark ? 2 : 0;   // light: one monitor, dark: two
                    L.Set(code); Theme.Mode = mode; Theme.Refresh();
                    var s = new Settings { Language = code, ThemeMode = mode };
                    s.ExcludedMics.Add("B");
                    using (var f = new SettingsForm(s, Mics(), mode == ThemeMode.Dark))
                    {
                        f.Show(); Pump(5);
                        string p = Problems(f) + CornerProblems(f);
                        T.Check("settings, " + code + ", " + mode, p == "", p);
                        if (code == "ru" || code == "de" || code == "ja") Shot(f, "settings-" + code + "-" + mode);
                    }
                    using (var f = new TrayPanel(true))
                    {
                        f.Show();
                        string p = Problems(f);
                        T.Check("panel, " + code + ", " + mode, p == "", p);
                        if (code == "ru") Shot(f, "panel-ru-" + mode);
                    }
                }
            TestScreen.Monitor = 0;
            Theme.Mode = ThemeMode.Light; Theme.Refresh();
            using (var f = new FirstRunForm())
            {
                f.Show();
                var list = (ListBox)Get(f, "langList");
                string p = "";
                for (int i = 0; i < L.Codes.Length; i++)
                {
                    list.SelectedIndex = i; Pump(5);
                    p += Problems(f);
                    if (f.Language != L.Codes[i]) p += " | language not taken: " + L.Codes[i];
                }
                T.Check("first-run window in every language", p == "", p);
            }
        }

        // ------------------------------------------------------------ keyboard

        static void Keyboard()
        {
            T.Head("keyboard");
            L.Set("en");
            using (var f = new SettingsForm(new Settings { Language = "en" }, Mics(), false))
            {
                f.Show(); f.Activate(); Pump(50);
                var fields = (List<HotkeyField>)Get(f, "hotkeyFields");
                T.Check("Tab stops only at real controls", ((List<Control>)Call(f, "TabStops")).TrueForAll(c => c is Widget && !(c is OptionRow)));
                fields[0].Focus(); Pump(20);
                T.Check("the test window can take the keyboard", fields[0].Focused);
                Press(fields[0], Keys.Tab); T.Check("Tab leaves the hotkey box", fields[1].Focused);
                Press(fields[1], Keys.F8); T.Check("a key without Enter first is not recorded", fields[1].Value == Keys.None);
                Press(fields[1], Keys.Enter); Press(fields[1], Keys.F8); T.Check("Enter, then F8 is recorded", fields[1].Value == Keys.F8, fields[1].Value.ToString());
                Press(fields[1], Keys.Enter); Press(fields[1], Keys.Escape); T.Check("Esc stops recording, the window stays", fields[1].Value == Keys.F8 && f.Visible);
                Press(fields[1], Keys.Delete); T.Check("Delete clears", fields[1].Value == Keys.None);

                Pill pill = null; LevelSlider slider = null;
                foreach (var c in Walk(f)) { pill = c as Pill ?? pill; slider = c as LevelSlider ?? slider; }
                pill.Focus();
                bool was = pill.Checked;
                for (int i = 0; i < 5; i++) PostMessage(pill.Handle, WM_KEYDOWN, (IntPtr)(int)Keys.Space, IntPtr.Zero);
                PostMessage(pill.Handle, WM_KEYUP, (IntPtr)(int)Keys.Space, IntPtr.Zero); Pump(30);
                T.Check("held Space switches once", pill.Checked != was);

                // Silent: the slider plays a sample when a key is let go, so only its value changes here.
                slider.Focus();
                PostMessage(slider.Handle, WM_KEYDOWN, (IntPtr)(int)Keys.Home, IntPtr.Zero); Pump(20); int lowest = slider.Value;
                PostMessage(slider.Handle, WM_KEYDOWN, (IntPtr)(int)Keys.PageUp, IntPtr.Zero); Pump(20); int middle = slider.Value;
                PostMessage(slider.Handle, WM_KEYDOWN, (IntPtr)(int)Keys.End, IntPtr.Zero); Pump(20);
                T.Check("slider: Home, Page Up, End", lowest == 0 && middle == 25 && slider.Value == 100);
            }
        }

        // ------------------------------------------------------------ leaks

        static void Leaks()
        {
            T.Head("leaks");
            IntPtr me = new IntPtr(-1);   // this process
            Action round = () =>
            {
                using (var f = new SettingsForm(new Settings { Language = "en" }, Mics(), false))
                {
                    f.Show();
                    Theme.Mode = Theme.Dark ? ThemeMode.Light : ThemeMode.Dark; Theme.Refresh();
                    f.RebuildForTheme(); Pump(1);
                }
                using (var p = new TrayPanel(true)) { p.Show(); Pump(1); }
                IconPainter.ToIcon(IconPainter.DrawTray(16, Color.White, true)).Dispose();
            };
            Action collect = () => { Pump(50); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Pump(50); };

            for (int i = 0; i < 8; i++) round();
            collect(); int gdi = GetGuiResources(me, 0), user = GetGuiResources(me, 1);
            for (int i = 0; i < 40; i++) round();
            collect(); int gdi2 = GetGuiResources(me, 0), user2 = GetGuiResources(me, 1);
            T.Check("the counters work", gdi > 0 && user > 0);
            T.Check("open, change theme, close, 40 times: nothing leaks", gdi2 - gdi < 20 && user2 - user < 20,
                    "GDI " + gdi + " -> " + gdi2 + ", USER " + user + " -> " + user2);
            Theme.Mode = ThemeMode.Light; Theme.Refresh();
        }

        // ------------------------------------------------------------ on-screen icon

        static void Overlay()
        {
            T.Head("on-screen icon");
            using (var o = new OverlayForm())
            {
                string bad = "";
                foreach (var screen in Screen.AllScreens)
                    foreach (int size in new[] { 40, 64, 96 })
                        foreach (Corner c in Enum.GetValues(typeof(Corner)))
                        {
                            o.ShowAt(new Settings { OverlayScreen = screen.DeviceName, OverlaySize = size, Corner = c, OverlayX = 99999, OverlayY = -99999 });
                            if (!screen.Bounds.Contains(o.Bounds)) bad += screen.DeviceName + " " + c + " " + size + "; ";
                        }
                T.Check("stays inside the monitor in every corner and size", bad == "", bad);
                o.ShowAt(new Settings { OverlayScreen = "GONE" });
                T.Check("its monitor was unplugged: goes to the main one", Screen.PrimaryScreen.Bounds.Contains(o.Bounds));
            }
        }

        // ------------------------------------------------------------ the whole app

        static void TheApp()
        {
            T.Head("the whole app");
            if (!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            L.Set("en"); Theme.Mode = ThemeMode.Light; Theme.Refresh();
            FakeMic a = World.Mic("A"), b = World.Mic("B"); World.Reset(a, b);
            // A combination nobody uses, so the test cannot take a key away from anyone.
            const Keys rare = Keys.Control | Keys.Alt | Keys.Shift | Keys.F22;
            var app = new TrayApp(new Settings { Language = "en", Hotkey = rare, HotkeyAnyModifiers = false, PlaySounds = false, MuteOnLock = true },
                                  false, false, null);
            Pump(200);
            var keys = (HotkeyManager)Get(app, "hotkeys");
            var overlay = (OverlayForm)Get(app, "overlay");
            var wakeTimer = (System.Windows.Forms.Timer)Get(app, "wakeTimer");
            Func<int> registered = () => ((Dictionary<int, MicAction>)Get(keys, "keyIds")).Count;
            Action<int, int, IntPtr> send = (m, w, l) => { SendMessage(keys.Handle, m, (IntPtr)w, l); Pump(80); };
            Action mute = () => send(HotkeyManager.WM_COMMAND_ACTION, (int)MicAction.Mute, IntPtr.Zero);
            Action unmute = () => send(HotkeyManager.WM_COMMAND_ACTION, (int)MicAction.Unmute, IntPtr.Zero);
            Action<SessionSwitchReason> session = r => { Call(app, "OnSessionSwitch", null, new SessionSwitchEventArgs(r)); Pump(80); };

            T.Check("the hotkey is registered", registered() == 1);
            send(WM_HOTKEY, 1, IntPtr.Zero); T.Check("hotkey mutes, the icon appears on screen", a.Muted && b.Muted && overlay.Visible);
            send(WM_HOTKEY, 77, IntPtr.Zero); T.Check("an unknown hotkey is ignored", a.Muted);
            unmute(); T.Check("--unmute from a second copy", !a.Muted && !overlay.Visible);
            send(HotkeyManager.WM_COMMAND_ACTION, 55, IntPtr.Zero); T.Check("an unknown command is ignored", !a.Muted);
            send(HotkeyManager.WM_MOUSE_HOTKEY, 2, (IntPtr)12345); T.Check("a forged mouse press is ignored", !a.Muted);
            send(HotkeyManager.WM_MOUSE_HOTKEY, 2, HotkeyManager.MouseToken); T.Check("a real mouse press mutes", a.Muted);
            unmute();

            session(SessionSwitchReason.SessionLock); T.Check("Win+L mutes", a.Muted && overlay.Visible);
            session(SessionSwitchReason.SessionUnlock); T.Check("signing back in switches on", !a.Muted && !overlay.Visible);
            mute(); session(SessionSwitchReason.SessionLock); a.LiveBlips = b.LiveBlips = 0;
            session(SessionSwitchReason.SessionUnlock); Pump(600);
            T.Check("muted by hand, locked, unlocked: never live for a moment", a.Muted && overlay.Visible && a.LiveBlips + b.LiveBlips == 0 && !wakeTimer.Enabled);
            a.HwMuted = false;
            Call(app, "OnPowerModeChanged", null, new PowerModeChangedEventArgs(PowerModes.Resume)); Pump(80);
            T.Check("after sleep the mute is pushed to the hardware again, twice", a.HwMuted && wakeTimer.Enabled);
            T.Check("hotkeys still registered after waking", registered() == 1);
            wakeTimer.Stop(); unmute();
            Call(app, "OnUserPreferenceChanged", null, new UserPreferenceChangedEventArgs(UserPreferenceCategory.General));

            // The settings window is modal: a timer acts in it while OpenSettings waits.
            Action<Action<SettingsForm>> inSettings = act =>
            {
                var t = new System.Windows.Forms.Timer { Interval = 300 };
                t.Tick += (s, e) => { t.Dispose(); act((SettingsForm)Get(app, "settingsForm")); };
                t.Start();
                Call(app, "OpenSettings"); Pump(100);
            };
            Action<SettingsForm> ok = f => ((IButtonControl)f.AcceptButton).PerformClick();
            Func<SettingsForm, HashSet<string>> exceptions = f => (HashSet<string>)Get(f, "exceptions");

            inSettings(f =>
            {
                T.Check("hotkeys are released while Settings is open", registered() == 0);
                T.Check("the preview icon is shown", overlay.Visible);
                ((Settings)Get(f, "working")).ThemeMode = ThemeMode.Dark; Theme.Mode = ThemeMode.Dark; Theme.Refresh(); L.Set("de");
                ((IButtonControl)f.CancelButton).PerformClick();
            });
            T.Check("Cancel restores language and theme", L.Current == "en" && Theme.Mode == ThemeMode.Light);
            T.Check("Cancel: hotkeys back, preview gone", registered() == 1 && !overlay.Visible);
            mute();
            inSettings(f => { exceptions(f).Add("B"); ok(f); });
            T.Check("OK saves and applies the exceptions", File.ReadAllText(Ini).Contains("ExcludedMics=B") && a.Muted && !b.Muted && AutostartLog.Last == false);
            inSettings(f => { exceptions(f).Add("A"); ok(f); }); Pump(500);
            T.Check("everything excluded: mics on, no 'muted' icon", !a.Muted && !b.Muted && !overlay.Visible);
            inSettings(f => { exceptions(f).Clear(); ok(f); });
            mute();

            object old = Get(app, "audio");
            var gate = new ManualResetEvent(false);
            World.Hang = gate;
            mute(); Pump(4000); T.Check("hung driver: warned after 3 s", (bool)Get(app, "busyShown"));
            Pump(21000); World.Hang = null; Pump(300);
            T.Check("hung driver: replaced after 20 s, state kept", !ReferenceEquals(old, Get(app, "audio")) && a.Muted && overlay.Visible);
            T.Check("a second hang would warn again", !(bool)Get(app, "busyShown"));
            gate.Set(); unmute(); T.Check("works again after the hang", !a.Muted);

            mute(); Call(app, "ExitApp"); T.Check("Exit switches the mics back on", !a.Muted && !b.Muted);
        }
    }
}
