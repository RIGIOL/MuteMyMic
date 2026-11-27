using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MuteMyMic
{
    // What every window of the app shares: the palette background, the DPI factor for Theme.Px,
    // the coloured title bar, the app icon and the fonts it made, freed when the window goes.
    class ThemedForm : Form
    {
        protected readonly List<Font> fonts = new List<Font>();
        readonly bool ownIcon;

        protected ThemedForm(bool withIcon)
        {
            BackColor = Theme.Bg;
            using (var g = CreateGraphics()) Theme.K = g.DpiX / 96f;
            if (withIcon)
            {
                Icon = IconPainter.ToIcon(IconPainter.DrawAppIcon(32));
                ownIcon = true;
            }
        }

        /// <summary>Remembers a font so it is disposed with the window.</summary>
        protected Font Keep(Font f)
        {
            fonts.Add(f);
            return f;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.StyleWindow(this);
        }

        // The window icon and the fonts are ours to free — after the window is gone.
        protected override void Dispose(bool disposing)
        {
            Icon icon = ownIcon ? Icon : null;
            base.Dispose(disposing);
            if (disposing)
            {
                if (icon != null) icon.Dispose();
                foreach (var f in fonts) f.Dispose();
                fonts.Clear();
            }
        }
    }
}
