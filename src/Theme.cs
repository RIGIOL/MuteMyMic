using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MuteMyMic
{
    // The look of the windows: sage paper, ink hairlines, rounded outline cards, pill toggles.
    static class Theme
    {
        // Fixed brand colours: the app icon and the on-screen icon look the same in any theme.
        public static readonly Color Sage = Color.FromArgb(0xE7, 0xEE, 0xE4);
        public static readonly Color SageInk = Color.FromArgb(0x1D, 0x20, 0x1E);

        // Window colours: light or dark, following the Windows app theme (Refresh).
        public static Color Bg = Sage;
        public static Color Ink = SageInk;
        public static Color Dim = Color.FromArgb(0x5E, 0x66, 0x60);      // secondary text
        public static Color Faint = Color.FromArgb(0xA9, 0xB2, 0xA6);    // ring track, idle outlines
        public static Color Soft = Color.FromArgb(0xD7, 0xE0, 0xD3);     // hover and "recording" fill
        public static bool Dark { get; private set; }

        /// <summary>0 = follow Windows, 1 = always light, 2 = always dark (Settings.ThemeMode).</summary>
        public static int Mode;

        /// <summary>Picks the light or dark palette: the chosen one, or the Windows setting "Choose your app mode".</summary>
        public static void Refresh()
        {
            Apply(Mode == 2 || (Mode == 0 && AppsUseDarkTheme()));
        }

        public static void Apply(bool dark)
        {
            Dark = dark;
            if (Dark)
            {
                Bg = Color.FromArgb(0x1B, 0x1F, 0x1C);
                Ink = Color.FromArgb(0xE2, 0xE9, 0xDF);
                Dim = Color.FromArgb(0x8E, 0x97, 0x8F);
                Faint = Color.FromArgb(0x4C, 0x54, 0x4E);
                Soft = Color.FromArgb(0x29, 0x2F, 0x2B);
            }
            else
            {
                Bg = Sage;
                Ink = SageInk;
                Dim = Color.FromArgb(0x5E, 0x66, 0x60);
                Faint = Color.FromArgb(0xA9, 0xB2, 0xA6);
                Soft = Color.FromArgb(0xD7, 0xE0, 0xD3);
            }
        }

        static bool AppsUseDarkTheme()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch
            {
                return false;
            }
        }
        public static readonly Color Signal = Color.FromArgb(0xD4, 0x46, 0x2C);   // keyboard focus

        /// <summary>Screen pixels per logical pixel; set by the window being built.</summary>
        public static float K = 1f;

        public static int Px(float logical)
        {
            return (int)Math.Round(logical * K);
        }

        static readonly System.Collections.Generic.Dictionary<string, bool> installed =
            new System.Collections.Generic.Dictionary<string, bool>();

        static string Pick(params string[] families)
        {
            foreach (string f in families)
            {
                bool ok;
                if (!installed.TryGetValue(f, out ok))
                {
                    try { using (new FontFamily(f)) ok = true; }
                    catch (ArgumentException) { ok = false; }
                    installed[f] = ok;
                }
                if (ok) return f;
            }
            return SystemFonts.MessageBoxFont.FontFamily.Name;
        }

        static bool IsCjk()
        {
            return L.Current == "zh" || L.Current == "ja" || L.Current == "ko";
        }

        // One typeface everywhere, like the reference: Cascadia Mono in three weights
        // (Consolas on Windows without it). CJK texts use the UI font, which has the glyphs.

        /// <summary>Labels and values; Bold gives the semibold weight used for section titles.</summary>
        public static Font Mono(float size, FontStyle style = FontStyle.Regular)
        {
            if (IsCjk()) return new Font(Pick("Segoe UI"), size, style);
            if (style == FontStyle.Bold)
            {
                if (Pick("Cascadia Mono SemiBold") == "Cascadia Mono SemiBold") return new Font("Cascadia Mono SemiBold", size);
            }
            return new Font(Pick("Cascadia Mono", "Consolas"), size, style);
        }

        /// <summary>Same face, light weight, for the title and the microphone state.</summary>
        public static Font Display(float size)
        {
            if (IsCjk()) return new Font(Pick("Segoe UI Light", "Segoe UI"), size);
            return new Font(Pick("Cascadia Mono Light", "Cascadia Mono", "Consolas"), size);
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Whole-pixel line width: fractional widths blur straight edges unevenly (one side soft,
        // the other sharp), which shows as "steps" on the rounded outlines.
        public static float Stroke
        {
            get { return Math.Max(1f, (float)Math.Round(1.25f * K)); }
        }

        /// <summary>
        /// The outline rectangle for a shape filling these pixel bounds: inset by half the stroke,
        /// so with PixelOffsetMode.HighQuality the line covers whole pixels instead of straddling two.
        /// </summary>
        public static RectangleF Frame(Rectangle bounds)
        {
            float h = Stroke / 2;
            return new RectangleF(bounds.X + h, bounds.Y + h, bounds.Width - Stroke, bounds.Height - Stroke);
        }

        /// <summary>Rectangle with only the chosen ends rounded (selected segment of a capsule).</summary>
        public static GraphicsPath RoundEnds(RectangleF r, float radius, bool left, bool right)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width * 2, r.Height));
            var p = new GraphicsPath();
            if (left) { p.AddArc(r.X, r.Y, d, d, 180, 90); }
            else p.AddLine(r.X, r.Y, r.X, r.Y);
            if (right) { p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); }
            else { p.AddLine(r.Right, r.Y, r.Right, r.Bottom); }
            if (left) p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            else p.AddLine(r.X, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }

        /// <summary>Line-art microphone on a 24-unit grid; muted adds the slash.</summary>
        public static void DrawMic(Graphics g, RectangleF box, Color color, bool muted, float stroke)
        {
            float u = box.Width / 24f;
            Func<float, float> X = v => box.X + v * u;
            Func<float, float> Y = v => box.Y + v * u;
            using (var pen = new Pen(color, stroke))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                using (var cap = Round(new RectangleF(X(9), Y(3), 6 * u, 11 * u), 3 * u))
                    g.DrawPath(pen, cap);
                g.DrawArc(pen, X(5.5f), Y(4.5f), 13 * u, 13 * u, 0, 180);
                g.DrawLine(pen, X(12), Y(17.5f), X(12), Y(21));
                g.DrawLine(pen, X(8.5f), Y(21), X(15.5f), Y(21));
                if (muted) g.DrawLine(pen, X(4), Y(4), X(20), Y(20));
            }
        }

        public static void DrawFocus(Graphics g, RectangleF r, float radius)
        {
            using (var pen = new Pen(Signal, Math.Max(1.5f, 1.5f * K)))
            using (var path = Round(r, radius))
                g.DrawPath(pen, path);
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        // Windows 11 lets an app colour its title bar; older Windows ignores this and keeps its own.
        public static void StyleWindow(Form f)
        {
            if (!f.IsHandleCreated) return;
            try
            {
                int dark = Dark ? 1 : 0;
                DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);    // DWMWA_USE_IMMERSIVE_DARK_MODE: dark caption buttons
                int caption = ColorTranslator.ToWin32(Bg), text = ColorTranslator.ToWin32(Ink), border = ColorTranslator.ToWin32(Ink);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);    // DWMWA_TEXT_COLOR
                DwmSetWindowAttribute(f.Handle, 34, ref border, 4);  // DWMWA_BORDER_COLOR
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        /// <summary>Windows 11 rounded corners (and its thin border) for a borderless window.</summary>
        public static void RoundCorners(Form f)
        {
            if (!f.IsHandleCreated) return;
            try
            {
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(f.Handle, 33, ref round, 4); // DWMWA_WINDOW_CORNER_PREFERENCE
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
