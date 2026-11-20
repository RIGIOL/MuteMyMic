using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace MuteMyMic
{
    // Draws the microphone icons in code, so the app needs no image files.
    static class IconPainter
    {
        public static readonly Color TrayMutedColor = Color.FromArgb(255, 235, 60, 55);

        /// <summary>App icon (exe, windows, Start menu): sage disc, ink outline, crossed-out line mic.</summary>
        public static Bitmap DrawAppIcon(int size)
        {
            var bmp = NewBitmap(size);
            using (var g = NewGraphics(bmp))
            {
                float stroke = Math.Max(1f, size / 22f);
                var disc = new RectangleF(stroke / 2 + 0.5f, stroke / 2 + 0.5f, size - stroke - 1, size - stroke - 1);
                using (var b = new SolidBrush(Theme.Sage)) g.FillEllipse(b, disc);
                using (var pen = new Pen(Theme.SageInk, stroke)) g.DrawEllipse(pen, disc);
                // Small sizes: bigger, bolder glyph and no slash, so the mic stays readable at 16 px.
                bool small = size < 48;
                float ic = size * (small ? 0.62f : 0.54f);
                float o = (size - ic) / 2;
                float glyph = size <= 24 ? size / 10f : small ? size / 14f : size / 18f;
                Theme.DrawMic(g, new RectangleF(o, o, ic, ic), Theme.SageInk, !small, Math.Max(1.3f, glyph));
            }
            return bmp;
        }

        /// <summary>On-screen indicator: sage disc with an ink outline, crossed-out line mic and a soft shadow.</summary>
        public static Bitmap DrawOverlay(int size)
        {
            var bmp = NewBitmap(size);
            using (var g = NewGraphics(bmp))
            {
                float pad = size * 0.08f, d = size - 2 * pad;
                // Shadow: a few stacked translucent discs, offset down, so the icon lifts off any background.
                for (int i = 4; i >= 1; i--)
                {
                    float grow = d * 0.025f * i;
                    using (var b = new SolidBrush(Color.FromArgb(18, 0, 0, 0)))
                        g.FillEllipse(b, pad - grow, pad - grow + d * 0.04f, d + 2 * grow, d + 2 * grow);
                }
                var disc = new RectangleF(pad, pad, d, d);
                float stroke = Math.Max(1.2f, size / 40f);
                using (var b = new SolidBrush(Theme.Sage)) g.FillEllipse(b, disc);
                using (var pen = new Pen(Theme.SageInk, stroke)) g.DrawEllipse(pen, disc);
                float ic = d * 0.5f;
                Theme.DrawMic(g, new RectangleF(pad + (d - ic) / 2, pad + (d - ic) / 2, ic, ic), Theme.SageInk, true, Math.Max(1.4f, size / 30f));
            }
            return bmp;
        }

        /// <summary>Bare mic that fills the whole square, like other tray icons.</summary>
        public static Bitmap DrawTray(int size, Color color, bool muted)
        {
            var bmp = NewBitmap(size);
            using (var g = NewGraphics(bmp))
                DrawGlyph(g, new RectangleF(0, 0, size, size), color, muted, Color.Transparent, 1.8f);
            return bmp;
        }

        // Glyph geometry is in fractions of the box, so it scales to any size.
        static void DrawGlyph(Graphics g, RectangleF box, Color color, bool muted, Color gapColor, float gapWidth)
        {
            float s = box.Width;
            Func<float, float> X = f => box.X + f * s;
            Func<float, float> Y = f => box.Y + f * s;
            float stroke = Math.Max(1.6f, s * 0.09f);

            using (var brush = new SolidBrush(color))
            using (var pen = new Pen(color, stroke))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;

                // Capsule (mic head)
                float w = s * 0.36f, h = s * 0.54f;
                using (var path = Capsule(new RectangleF(X(0.5f) - w / 2f, Y(0.03f), w, h)))
                    g.FillPath(brush, path);

                // Holder arc, stem and base
                g.DrawArc(pen, X(0.17f), Y(0.24f), s * 0.66f, s * 0.48f, 0, 180);
                g.DrawLine(pen, X(0.5f), Y(0.72f), X(0.5f), Y(0.90f));
                g.DrawLine(pen, X(0.30f), Y(0.92f), X(0.70f), Y(0.92f));

                if (muted)
                {
                    PointF a = new PointF(X(0.10f), Y(0.06f)), b = new PointF(X(0.90f), Y(0.94f));
                    // Cut a gap around the slash (transparent in the tray, background colour in the badge)
                    var oldMode = g.CompositingMode;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var gap = new Pen(gapColor, stroke * gapWidth))
                    {
                        gap.StartCap = gap.EndCap = LineCap.Round;
                        g.DrawLine(gap, a, b);
                    }
                    g.CompositingMode = oldMode;
                    g.DrawLine(pen, a, b);
                }
            }
        }

        /// <summary>
        /// Turns a bitmap into an Icon that owns its own handle, and frees everything else.
        /// (Icon.FromHandle(bmp.GetHicon()) alone leaks a GDI icon every time.)
        /// </summary>
        public static Icon ToIcon(Bitmap bmp)
        {
            using (bmp)
            {
                IntPtr h = bmp.GetHicon();
                try
                {
                    using (var borrowed = Icon.FromHandle(h))
                        return (Icon)borrowed.Clone(); // Clone copies the handle (CopyImage) and owns the copy
                }
                finally
                {
                    DestroyIcon(h);
                }
            }
        }

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        static Bitmap NewBitmap(int size)
        {
            return new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }

        static Graphics NewGraphics(Bitmap bmp)
        {
            var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            return g;
        }

        static GraphicsPath Capsule(RectangleF r)
        {
            var p = new GraphicsPath();
            float d = r.Width;
            p.AddArc(r.X, r.Y, d, d, 180, 180);
            p.AddArc(r.X, r.Bottom - d, d, d, 0, 180);
            p.CloseFigure();
            return p;
        }
    }
}
