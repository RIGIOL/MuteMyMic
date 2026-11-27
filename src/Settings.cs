using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MuteMyMic
{
    enum Corner { TopLeft, TopRight, BottomLeft, BottomRight, Custom }

    // What a hotkey or a command-line switch does. The numbers double as hotkey ids.
    enum MicAction { Toggle = 1, Mute = 2, Unmute = 3 }

    /// <summary>Everything that differs between the actions, in one place: settings.ini key,
    /// label in the settings window, command-line switch. A new action is one line here plus
    /// its field and case in Settings.HotkeyFor / SetHotkey (which refuse unknown actions loudly).</summary>
    sealed class ActionInfo
    {
        public MicAction Action;
        public string IniKey, LangKey, CliArg;

        public static readonly ActionInfo[] All =
        {
            new ActionInfo { Action = MicAction.Toggle, IniKey = "Hotkey",       LangKey = "set.hk_toggle", CliArg = "--toggle" },
            new ActionInfo { Action = MicAction.Mute,   IniKey = "HotkeyMute",   LangKey = "set.hk_mute",   CliArg = "--mute" },
            new ActionInfo { Action = MicAction.Unmute, IniKey = "HotkeyUnmute", LangKey = "set.hk_unmute", CliArg = "--unmute" },
        };
    }

    // User settings, stored as a small key=value file in %APPDATA%\MuteMyMic\settings.ini
    class Settings
    {
        public string Language = "";            // "" = not chosen yet (first run)
        // Each may also be a mouse button (Keys.XButton1 etc.), Keys.None = not set
        public Keys Hotkey = Keys.Control | Keys.Alt | Keys.F12;  // toggle
        public Keys HotkeyMute = Keys.None;
        public Keys HotkeyUnmute = Keys.None;
        public bool PlaySounds = true;
        public int SoundVolume = 55;            // 0..100
        public bool ShowOverlay = true;
        public string OverlayScreen = "";       // Screen.DeviceName, "" = primary monitor
        public Corner Corner = Corner.BottomRight;
        public int OverlayX, OverlayY;          // Corner.Custom: offset from the monitor's top-left, in pixels
        public int OverlaySize = 64;
        public bool MuteOnLock = false;
        public bool StartMuted = false;         // only for manual starts, never when started with Windows
        public bool HotkeyAnyModifiers = true;  // hotkeys also work while Shift / Ctrl / Alt are held (games)
        public ThemeMode ThemeMode = ThemeMode.System;
        public List<string> ExcludedMics = new List<string>();  // device ids the user unticked

        public Keys HotkeyFor(MicAction action)
        {
            switch (action)
            {
                case MicAction.Toggle: return Hotkey;
                case MicAction.Mute: return HotkeyMute;
                case MicAction.Unmute: return HotkeyUnmute;
                default: throw new ArgumentOutOfRangeException("action", action, "No hotkey field for this action");
            }
        }

        public void SetHotkey(MicAction action, Keys keys)
        {
            switch (action)
            {
                case MicAction.Toggle: Hotkey = keys; break;
                case MicAction.Mute: HotkeyMute = keys; break;
                case MicAction.Unmute: HotkeyUnmute = keys; break;
                default: throw new ArgumentOutOfRangeException("action", action, "No hotkey field for this action");
            }
        }

        /// <summary>Every action with its hotkey, for registering them.</summary>
        public List<KeyValuePair<MicAction, Keys>> Hotkeys()
        {
            var list = new List<KeyValuePair<MicAction, Keys>>();
            foreach (var a in ActionInfo.All) list.Add(new KeyValuePair<MicAction, Keys>(a.Action, HotkeyFor(a.Action)));
            return list;
        }

        static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MuteMyMic", "settings.ini");
            }
        }

        public Settings Clone()
        {
            var s = (Settings)MemberwiseClone();
            s.ExcludedMics = new List<string>(ExcludedMics);
            return s;
        }

        public static Settings Load()
        {
            var s = new Settings();
            if (!File.Exists(FilePath)) return s;

            // The file exists but may be held for a moment (antivirus, backup, sync at sign-in).
            // Falling back to defaults here would look like a first run and overwrite the real file.
            string[] lines = null;
            for (int attempt = 0; lines == null; attempt++)
            {
                try { lines = File.ReadAllLines(FilePath); }
                catch (Exception ex)
                {
                    if (attempt < 9 && (ex is IOException || ex is UnauthorizedAccessException))
                    {
                        System.Threading.Thread.Sleep(300);
                        continue;
                    }
                    Log.Write("Could not read settings.ini, using defaults for this run without saving them: " + ex.Message);
                    s.Language = L.SystemLanguage();   // not a first run: nothing gets written over the file
                    return s;
                }
            }

            try
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in lines)
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }

                string v;
                int n;
                if (values.TryGetValue("Language", out v) && L.IndexOf(v) >= 0) s.Language = v;
                foreach (var a in ActionInfo.All)
                    if (values.TryGetValue(a.IniKey, out v) && int.TryParse(v, out n) && IsValidHotkey((Keys)n)) s.SetHotkey(a.Action, (Keys)n);
                if (values.TryGetValue("PlaySounds", out v)) s.PlaySounds = v != "0";
                if (values.TryGetValue("SoundVolume", out v) && int.TryParse(v, out n) && n >= 0 && n <= 100) s.SoundVolume = n;
                if (values.TryGetValue("ShowOverlay", out v)) s.ShowOverlay = v != "0";
                if (values.TryGetValue("OverlayScreen", out v)) s.OverlayScreen = v;
                // Enum.TryParse also accepts any number ("17"), which would crash the settings window.
                Corner corner;
                if (values.TryGetValue("Corner", out v) && Enum.TryParse(v, out corner) && Enum.IsDefined(typeof(Corner), corner))
                    s.Corner = corner;
                if (values.TryGetValue("OverlayX", out v) && int.TryParse(v, out n)) s.OverlayX = n;
                if (values.TryGetValue("OverlayY", out v) && int.TryParse(v, out n)) s.OverlayY = n;
                if (values.TryGetValue("OverlaySize", out v) && int.TryParse(v, out n) && n >= 24 && n <= 256) s.OverlaySize = n;
                if (values.TryGetValue("MuteOnLock", out v)) s.MuteOnLock = v == "1";
                if (values.TryGetValue("StartMuted", out v)) s.StartMuted = v == "1";
                if (values.TryGetValue("HotkeyAnyModifiers", out v)) s.HotkeyAnyModifiers = v != "0";
                if (values.TryGetValue("ThemeMode", out v) && int.TryParse(v, out n) && Enum.IsDefined(typeof(ThemeMode), n))
                    s.ThemeMode = (ThemeMode)n;
                if (values.TryGetValue("ExcludedMics", out v))
                    foreach (var id in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                        s.ExcludedMics.Add(id);

                // Settings files from before the language choice existed: don't ask again.
                if (s.Language == "" && values.Count > 0) s.Language = L.SystemLanguage();
            }
            catch
            {
                // Broken settings file: fall back to defaults.
            }
            return s;
        }

        public string Serialize()
        {
            var lines = new List<string> { "Language=" + Language };
            foreach (var a in ActionInfo.All) lines.Add(a.IniKey + "=" + (int)HotkeyFor(a.Action));
            lines.AddRange(new[]
            {
                "PlaySounds=" + (PlaySounds ? "1" : "0"),
                "SoundVolume=" + SoundVolume,
                "ShowOverlay=" + (ShowOverlay ? "1" : "0"),
                "OverlayScreen=" + OverlayScreen,
                "Corner=" + Corner,
                "OverlayX=" + OverlayX,
                "OverlayY=" + OverlayY,
                "OverlaySize=" + OverlaySize,
                "MuteOnLock=" + (MuteOnLock ? "1" : "0"),
                "StartMuted=" + (StartMuted ? "1" : "0"),
                "HotkeyAnyModifiers=" + (HotkeyAnyModifiers ? "1" : "0"),
                "ThemeMode=" + (int)ThemeMode,
                "ExcludedMics=" + string.Join("|", ExcludedMics),
            });
            return string.Join("\r\n", lines);
        }

        // Written to a temporary file first and then swapped in, so a crash or power loss
        // in the middle of saving can't leave an empty file (which would mean "first run" again).
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Serialize() + "\r\n");
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }

        // Only what the settings window can produce: None, or Ctrl/Alt/Shift + one real key or mouse button.
        static bool IsValidHotkey(Keys k)
        {
            if (k == Keys.None) return true;
            if ((k & ~(Keys.KeyCode | Keys.Control | Keys.Alt | Keys.Shift)) != 0) return false;
            Keys code = k & Keys.KeyCode;
            if (code == Keys.None || code == Keys.LButton || code == Keys.RButton) return false;
            return code != Keys.ControlKey && code != Keys.ShiftKey && code != Keys.Menu;
        }

        public static bool IsMouseButton(Keys keyCode)
        {
            return keyCode == Keys.MButton || keyCode == Keys.XButton1 || keyCode == Keys.XButton2;
        }

        public static string HotkeyToString(Keys k)
        {
            if (k == Keys.None) return L.Get("key.none");
            var parts = new List<string>();
            if ((k & Keys.Control) != 0) parts.Add("Ctrl");
            if ((k & Keys.Alt) != 0) parts.Add("Alt");
            if ((k & Keys.Shift) != 0) parts.Add("Shift");
            parts.Add(KeyName(k & Keys.KeyCode));
            return string.Join(" + ", parts);
        }

        static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9) return ((int)(key - Keys.D0)).ToString();
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9) return "Num " + (int)(key - Keys.NumPad0);
            switch (key)
            {
                case Keys.MButton: return L.Get("key.mouse_middle");
                case Keys.XButton1: return L.Get("key.mouse_x1");
                case Keys.XButton2: return L.Get("key.mouse_x2");
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.OemPipe: return "\\";
                case Keys.Pause: return "Pause";
                case Keys.Scroll: return "Scroll Lock";
                case Keys.Next: return "Page Down";
                case Keys.Prior: return "Page Up";
                case Keys.Capital: return "Caps Lock";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
            }
            return key.ToString();
        }
    }

    // "Start with Windows" = a value in HKCU\...\Run (no admin rights needed).
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "MuteMyMic";

        // --autostart tells the app it was started with Windows (microphones must then be on).
        static string Command
        {
            get { return "\"" + Application.ExecutablePath + "\" " + Program.AutostartArg; }
        }

        public static bool IsEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(ValueName) != null;
        }

        public static void Set(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) key.SetValue(ValueName, Command);
                else if (key.GetValue(ValueName) != null) key.DeleteValue(ValueName);
            }
        }

        // If the exe was moved, point the autostart entry at the new location. Only when the old file
        // is really gone: a copy run once from Downloads or a USB stick must not take over the entry.
        public static void RefreshPath()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    var current = key.GetValue(ValueName) as string;
                    if (current == null || current == Command) return;
                    string oldExe = ExePart(current);
                    if (oldExe != null && File.Exists(oldExe)) return;
                    key.SetValue(ValueName, Command);
                }
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        // "\"C:\path\MuteMyMic.exe\" --autostart" -> C:\path\MuteMyMic.exe
        static string ExePart(string command)
        {
            command = command.Trim();
            if (command.StartsWith("\""))
            {
                int end = command.IndexOf('"', 1);
                return end > 1 ? command.Substring(1, end - 1) : null;
            }
            int space = command.IndexOf(' ');
            return space > 0 ? command.Substring(0, space) : command;
        }
    }
}
