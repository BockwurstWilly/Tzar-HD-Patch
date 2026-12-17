using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TzarHD
{
    enum RowKind { Toggle, Choice, Number, Action, Info }

    /// <summary>A button hint in the footer: glyph(s), word, action on click.</summary>
    sealed class BladeHint
    {
        public string[] Glyphs;
        public string Text;
        public Action Act;
    }

    /// <summary>
    /// Shared drawing for the "blades" look (launcher and setup): curved blade edges, silver strips with a tab,
    /// the coloured blade with soft rings, header with the game logo, footer with quote / hints / credits, glass
    /// rows with value pills and the big white button. All sizes are unscaled (100 %); callers draw into a
    /// 96-dpi surface and apply one ScaleTransform (see <see cref="BladeDpi"/>).
    /// </summary>
    sealed class BladeCanvas
    {
        public int W, H, S, C, TB, TabTop, TabBot, HeadH, FootH;
        public int EdgePts = 145;
        public float TitleY = 18, Logo1Y = 12, Logo2Y = 44, LabelOffset = 80, LabelTop = 14;
        public float MottoFromBottom = 54, HintsFromBottom = 54, CreditsFromBottom = 25;
        public string Logo1 = "TZAR", Logo2a = "THE BURDEN OF THE CROWN  ·  ", Logo2b = "";
        public static string Credits = "Made by BockwurstWilly using generative AI";

        public static readonly Color BgSilver = Color.FromArgb(139, 143, 148);

        // Parchment look (Tzar, year 2000): light blades, dark ink, wine-red focus, gold accent.
        public static readonly Color Accent = Color.FromArgb(0xb8, 0x86, 0x1e);      // gold: "on" pills, version, progress
        public static readonly Color Ink = Color.FromArgb(0x3a, 0x28, 0x14);         // text on the blade
        public static readonly Color InkTitle = Color.FromArgb(0x4a, 0x24, 0x10);
        public static readonly Color InkSoft = Color.FromArgb(205, 0x3a, 0x28, 0x14); // quote, status, notes
        public static readonly Color InkFaint = Color.FromArgb(140, 0x3a, 0x28, 0x14);
        public static readonly Color Wine = Color.FromArgb(0x8c, 0x1a, 0x14);        // logo / seal red
        public static readonly Color WineDark = Color.FromArgb(0x3f, 0x0e, 0x0b);
        public static readonly Color Cream = Color.FromArgb(0xfb, 0xec, 0xcb);       // text on wine
        public static readonly Color Rule = Color.FromArgb(115, 90, 55, 20);         // lines on parchment
        public static readonly Color Highlight = Color.FromArgb(120, 255, 248, 225); // engraved text: light edge below

        // page titles: Segoe UI Semibold (ships with Windows 7+), falls back to Segoe UI Bold
        public static readonly Font TitleFont = MakeTitleFont();
        static Font MakeTitleFont()
        {
            var f = new Font("Segoe UI Semibold", 18f, FontStyle.Regular, GraphicsUnit.Point);
            if (f.Name != "Segoe UI Semibold") { f.Dispose(); f = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Point); }
            return f;
        }

        // ------------------------------------------------------------------ geometry

        static float Smooth(float y, float a, float b)
        {
            float t = Math.Min(1f, Math.Max(0f, (y - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }
        public float Bend(float y) { float u = (y - H / 2f) / (H / 2f); return 1 - u * u; }
        float TabAt(float y) { return Smooth(y, TabTop - 16, TabTop) * (1 - Smooth(y, TabBot, TabBot + 54)); }

        /// <summary>Curved edge, top at x = top; every edge bows like "(" and the tab sticks out by TB in dir.</summary>
        public PointF[] Edge(float top, int dir, float dx)
        {
            var p = new PointF[EdgePts];
            for (int k = 0; k < EdgePts; k++)
            {
                float y = k * H / (float)(EdgePts - 1);
                p[k] = new PointF(top + C - C * Bend(y) + dir * TB * TabAt(y) - C + dx, y);
            }
            return p;
        }

        public GraphicsPath RightShape(float edge)
        {
            var e = Edge(edge, -1, 0);
            var path = new GraphicsPath();
            path.AddLines(e);
            path.AddLine(e[e.Length - 1], new PointF(W + 2, H));
            path.AddLine(new PointF(W + 2, H), new PointF(W + 2, 0));
            path.CloseFigure();
            return path;
        }

        public GraphicsPath LeftShape(float edge)
        {
            var e = Edge(edge, +1, 0);
            var path = new GraphicsPath();
            path.AddLine(new PointF(-2, 0), e[0]);
            path.AddLines(e);
            path.AddLine(e[e.Length - 1], new PointF(-2, H));
            path.CloseFigure();
            return path;
        }

        // ------------------------------------------------------------------ strips and blade

        /// <summary>Silver strip with tab and vertical label. Returns its click area.</summary>
        public RectangleF DrawStrip(Graphics g, string title, bool left, float edge, int index)
        {
            // Only a band of about S around the edge is ever visible (the neighbouring strip covers the rest), but the
            // shape reaches the window border. Clipping to that band draws the same pixels and saves most of the work
            // (at 200 % six nearly full-window fills per frame made the sliding stutter).
            var outer = g.Save();
            float m = C + TB + 6;
            g.IntersectClip(left ? new RectangleF(edge - S - m, 0, S + 2 * m, H) : new RectangleF(edge - m, 0, S + 2 * m, H));
            using (var path = left ? LeftShape(edge) : RightShape(edge))
            {
                float a, b;
                Color[] cols; float[] pos;
                if (left)
                {
                    a = edge - S - 40; b = edge + TB;
                    cols = new[] { Rgb(0xa2a6aa), Rgb(0xaeb2b6), Rgb(0xbcbfc3), Rgb(0xa9adb1), Rgb(0x8a8e93) };
                    pos = new[] { a, edge - S, edge - 16, edge + TB - 5, b };
                }
                else
                {
                    a = edge - TB; b = edge + S + 40;
                    cols = new[] { Rgb(0x8a8e93), Rgb(0xa9adb1), Rgb(0xbcbfc3), Rgb(0xaeb2b6), Rgb(0xa2a6aa) };
                    pos = new[] { a, edge - TB + 5, edge + 16, edge + S, b };
                }
                using (var br = new LinearGradientBrush(new PointF(a, 0), new PointF(b, 0), cols[0], cols[4]))
                {
                    var blend = new ColorBlend { Colors = cols, Positions = pos.Select(x => Math.Max(0f, Math.Min(1f, (x - a) / (b - a)))).ToArray() };
                    blend.Positions[0] = 0; blend.Positions[4] = 1;
                    br.InterpolationColors = blend;
                    g.FillPath(br, path);
                }
                // edge: dark line on the edge, light line just inside
                int inside = left ? -1 : 1;
                using (var dark = new Pen(Color.FromArgb(230, 55, 59, 64), 1.8f))
                using (var light = new Pen(Color.FromArgb(204, 255, 255, 255), 1.1f))
                {
                    g.DrawLines(dark, Edge(edge, left ? 1 : -1, inside * 1f));
                    g.DrawLines(light, Edge(edge, left ? 1 : -1, inside * 3.2f));
                }
            }

            // label, vertical, centred in the tab
            float yL = TabTop + LabelOffset;
            float cx = left ? edge - S / 2f - C * Bend(yL) + TB : edge - C * Bend(yL) - TB + S / 2f;
            var label = title.ToLowerInvariant();
            var f = Theme.Display(12f, FontStyle.Regular);
            var st = g.Save();
            g.TranslateTransform(cx, TabTop + LabelTop);
            g.RotateTransform(90);
            var sz = g.MeasureString(label, f);
            using (var shade = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
            using (var ink = new SolidBrush(Rgb(0x4b5056)))
            {
                g.DrawString(label, f, shade, 0, -sz.Height / 2 + 1);
                g.DrawString(label, f, ink, 0, -sz.Height / 2);
            }
            g.Restore(st);
            g.Restore(outer);
            return left ? new RectangleF(index * S, 0, S + TB, H) : new RectangleF(edge - TB, 0, S + TB, H);
        }

        /// <summary>Radial blade colour (centre, middle, rim) with soft rings; the caller has clipped to the blade.</summary>
        public void FillBlade(Graphics g, float edge, Color c0, Color c1, Color c2, float centreOffset, float rx, float ry)
        {
            float cx = edge + centreOffset, cy = H * 0.46f;
            using (var rim = new SolidBrush(c2)) g.FillRectangle(rim, edge - C - TB, 0, W, H);
            using (var ell = new GraphicsPath())
            {
                ell.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                using (var pg = new PathGradientBrush(ell))
                {
                    pg.CenterPoint = new PointF(cx, cy);
                    pg.InterpolationColors = new ColorBlend { Colors = new[] { c2, c1, c0 }, Positions = new[] { 0f, 0.45f, 1f } };
                    g.FillPath(pg, ell);
                }
            }
            using (var ring = new SolidBrush(Color.FromArgb(9, 120, 80, 30)))
            {
                for (float r = 0; r < 900; r += 68)
                {
                    using (var rp = new GraphicsPath(FillMode.Alternate))
                    {
                        float k = ry / rx;
                        rp.AddEllipse(cx - r - 34, cy - (r + 34) * k, (r + 34) * 2, (r + 34) * 2 * k);
                        if (r > 0) rp.AddEllipse(cx - r, cy - r * k, r * 2, r * 2 * k);
                        g.FillPath(ring, rp);
                    }
                }
            }
        }

        /// <summary>Header band (title, game logo) and footer band (quote or status, hints, credits).</summary>
        public void DrawHeadAndFoot(Graphics g, float edge, float cl, float cw, string title, string footText, bool footIsStatus,
            IList<BladeHint> hints, PadKind k, Action<RectangleF, Action> addHit)
        {
            float x0 = edge - C - TB;
            using (var hb = new LinearGradientBrush(new PointF(0, 0), new PointF(0, HeadH), Color.FromArgb(41, 90, 50, 10), Color.FromArgb(10, 90, 50, 10)))
                g.FillRectangle(hb, x0, 0, W - x0, HeadH);
            using (var fb = new LinearGradientBrush(new PointF(0, H - FootH), new PointF(0, H), Color.FromArgb(10, 90, 50, 10), Color.FromArgb(46, 90, 50, 10)))
                g.FillRectangle(fb, x0, H - FootH, W - x0, FootH);
            using (var line = new Pen(Rule))
            {
                g.DrawLine(line, x0, HeadH, W, HeadH);
                g.DrawLine(line, x0, H - FootH, W, H - FootH);
            }

            DrawShadowText(g, title, TitleFont, InkTitle, cl, TitleY);

            // game logo: drawn crown + letter-spaced serif "TZAR" in seal red, subtitle in ink (no game artwork)
            float right = cl + cw;
            var f1 = Theme.Serif(20f, FontStyle.Bold);
            var f2 = Theme.Display(7.5f, FontStyle.Regular);
            float sp1 = 8;
            float w1 = SpacedWidth(g, Logo1, f1, sp1);
            float wa = SpacedWidth(g, Logo2a, f2, 3.5f), wb = SpacedWidth(g, Logo2b, f2, 3.5f);
            using (var hi = new SolidBrush(Color.FromArgb(170, 255, 240, 200)))
                DrawSpaced(g, Logo1, f1, hi, right - w1, Logo1Y - 4 + 1, sp1);
            using (var b1 = new LinearGradientBrush(new PointF(0, Logo1Y), new PointF(0, Logo1Y + 26), Color.FromArgb(0xa3, 0x20, 0x1b), WineDark))
                DrawSpaced(g, Logo1, f1, b1, right - w1, Logo1Y - 4, sp1);
            using (var b2 = new SolidBrush(Color.FromArgb(0x6b, 0x4a, 0x22))) DrawSpaced(g, Logo2a, f2, b2, right - wa - wb, Logo2Y, 3.5f);
            using (var b3 = new SolidBrush(Wine)) DrawSpaced(g, Logo2b, f2, b3, right - wb, Logo2Y, 3.5f);
            float crownW = 34, crownH = 29;
            CrownArt.Draw(g, new RectangleF(right - Math.Max(w1, wa + wb) - crownW - 12, Logo1Y + 2, crownW, crownH));

            // footer: quote (or a status message), button hints, credits
            float fy = H - MottoFromBottom;
            using (var q = new Font("Georgia", 10f, FontStyle.Italic, GraphicsUnit.Point))
                DrawShadowText(g, footText, footIsStatus ? Theme.Display(10f, FontStyle.Bold) : q,
                    footIsStatus ? Wine : InkSoft, cl, fy);

            var hf = Theme.Display(10.5f, FontStyle.Regular);
            float total = 0;
            var widths = new List<float>();
            foreach (var it in hints)
            {
                float w = 0;
                foreach (var gl in it.Glyphs) w += GlyphWidth(gl, k) + 4;
                w += 2 + g.MeasureString(it.Text, hf).Width;
                widths.Add(w);
                total += w;
            }
            total += 18 * (hints.Count - 1);
            float hx = right - total, hy = H - HintsFromBottom;
            for (int i = 0; i < hints.Count; i++)
            {
                var it = hints[i];
                float x = hx;
                foreach (var gl in it.Glyphs) x += GlyphIcon.Draw(g, (int)x, (int)hy, gl, k) + 4;
                DrawShadowText(g, it.Text, hf, InkSoft, x + 2, hy - 1);
                if (addHit != null) addHit(new RectangleF(hx - 3, hy - 4, widths[i] + 6, 26), it.Act);
                hx += widths[i] + 18;
            }
            var cf = Theme.Display(8.5f, FontStyle.Regular);
            var credits = Credits;
            float cwid = g.MeasureString(credits, cf).Width;
            using (var cb = new SolidBrush(InkSoft))
                g.DrawString(credits, cf, cb, right - cwid + 2, H - CreditsFromBottom);
        }

        // ------------------------------------------------------------------ rows and buttons

        /// <summary>Glass row with label and value pill (white when focused). Returns the pill rectangle.</summary>
        public static RectangleF DrawRow(Graphics g, RectangleF r, string labelText, string value, RowKind kind, bool on, bool foc)
        {
            const int RowH = 40;
            if (foc)
            {
                // wine-red seal colour with a thin gold ring
                using (var glow = new SolidBrush(Color.FromArgb(140, 190, 140, 50)))
                    FillRound(g, glow, RectangleF.Inflate(r, 2, 2), 10);
                using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Rgb(0x5a1712), WineDark))
                    FillRound(g, br, r, 8);
                using (var pen = new Pen(Color.FromArgb(255, 0x2a, 0x08, 0x06)))
                    DrawRound(g, pen, r, 8);
            }
            else
            {
                using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Color.FromArgb(140, 255, 250, 235), Color.FromArgb(77, 255, 246, 222)))
                    FillRound(g, br, r, 8);
                using (var pen = new Pen(Color.FromArgb(102, 110, 70, 25)))
                    DrawRound(g, pen, r, 8);
            }

            var lf = Theme.Display(11f, FontStyle.Regular);
            var labelColor = foc ? Cream : Ink;

            string val = value ?? "";
            if (kind == RowKind.Choice || kind == RowKind.Number) val = "‹  " + val + "  ›";
            var vf = Theme.Display(9.75f, FontStyle.Regular);
            float vw = Math.Max(34, g.MeasureString(val, vf).Width + 18);
            var pill = new RectangleF(r.Right - 12 - vw, r.Top + (RowH - 24) / 2f, vw, 24);
            bool isOn = kind == RowKind.Toggle && on;
            Color pc = isOn ? Accent : foc ? Color.FromArgb(46, 255, 240, 200) : Color.FromArgb(41, 90, 55, 20);
            if (kind == RowKind.Info) pc = foc ? Color.FromArgb(46, 255, 240, 200) : Color.FromArgb(28, 90, 55, 20);
            Color tc = isOn ? Color.FromArgb(0xff, 0xf6, 0xdc) : foc ? Cream : Ink;
            using (var pb = new SolidBrush(pc)) FillRound(g, pb, pill, 11);
            using (var tb = new SolidBrush(tc))
            {
                var vs = g.MeasureString(val, vf);
                g.DrawString(val, vf, tb, pill.Left + (pill.Width - vs.Width) / 2, pill.Top + (pill.Height - vs.Height) / 2);
            }

            // label, cut with "…" if it would run into the pill
            var lr = new RectangleF(r.Left + 14, r.Top, pill.Left - r.Left - 24, r.Height);
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (!foc)
                    using (var sh = new SolidBrush(Highlight))
                        g.DrawString(labelText, lf, sh, new RectangleF(lr.X, lr.Y + 1, lr.Width, lr.Height), fmt);
                using (var lb = new SolidBrush(labelColor)) g.DrawString(labelText, lf, lb, lr, fmt);
            }
            return pill;
        }

        /// <summary>The big white glossy button (SPIELEN / INSTALLIEREN); glyph may be null.</summary>
        public static void DrawBigButton(Graphics g, RectangleF r, string glyph, string text, PadKind k)
        {
            // seal-red button with a soft light edge on top
            using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Rgb(0x8c1d16), Rgb(0x5e100c)))
                FillRound(g, br, r, 26);
            using (var hi = new Pen(Color.FromArgb(90, 255, 200, 140), 1.2f))
                DrawRound(g, hi, RectangleF.Inflate(r, -1.5f, -1.5f), 25);
            using (var pen = new Pen(Rgb(0x3a0906))) DrawRound(g, pen, r, 26);
            var f = Theme.Display(13f, FontStyle.Regular);
            float tw = SpacedWidth(g, text, f, 2);
            int gw = glyph != null ? GlyphWidth(glyph, k) : 0;
            float total = gw + (glyph != null ? 10 : 0) + tw;
            float sx = r.Left + (r.Width - total) / 2;
            if (glyph != null) GlyphIcon.Draw(g, (int)sx, (int)(r.Top + (r.Height - 20) / 2f), glyph, k);
            using (var b = new SolidBrush(Rgb(0xfbe7b5))) DrawSpaced(g, text, f, b, sx + gw + (glyph != null ? 10 : 0), r.Top + (r.Height - 24) / 2f, 2);
        }

        /// <summary>Translucent glass panel / small button.</summary>
        public static void DrawGlass(Graphics g, RectangleF r, float radius)
        {
            using (var br = new SolidBrush(Color.FromArgb(115, 255, 248, 228))) FillRound(g, br, r, radius);
            using (var pen = new Pen(Color.FromArgb(102, 110, 70, 25))) DrawRound(g, pen, r, radius);
        }

        // ------------------------------------------------------------------ helpers

        public static Color Rgb(int v) { return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void FillRound(Graphics g, Brush b, RectangleF r, float rad) { using (var p = Round(r, rad)) g.FillPath(b, p); }
        public static void DrawRound(Graphics g, Pen pen, RectangleF r, float rad) { using (var p = Round(r, rad)) g.DrawPath(pen, p); }

        public static void DrawShadowText(Graphics g, string text, Font f, Color c, float x, float y)
        {
            using (var sh = new SolidBrush(Highlight)) g.DrawString(text, f, sh, x, y + 1);
            using (var b = new SolidBrush(c)) g.DrawString(text, f, b, x, y);
        }

        public static float SpacedWidth(Graphics g, string text, Font f, float spacing)
        {
            float w = 0;
            foreach (var ch in text) w += CharWidth(g, ch, f) + spacing;
            return w - spacing;
        }

        public static void DrawSpaced(Graphics g, string text, Font f, Brush b, float x, float y, float spacing)
        {
            foreach (var ch in text)
            {
                g.DrawString(ch.ToString(), f, b, x, y, StringFormat.GenericTypographic);
                x += CharWidth(g, ch, f) + spacing;
            }
        }

        static float CharWidth(Graphics g, char ch, Font f)
        {
            if (ch == ' ') return g.MeasureString("a a", f, 100, StringFormat.GenericTypographic).Width - g.MeasureString("aa", f, 100, StringFormat.GenericTypographic).Width;
            return g.MeasureString(ch.ToString(), f, 100, StringFormat.GenericTypographic).Width;
        }

        public static int GlyphWidth(string key, PadKind k)
        {
            using (var bmp = new Bitmap(1, 1))
            {
                bmp.SetResolution(96, 96);
                using (var g = Graphics.FromImage(bmp))
                    return GlyphIcon.Draw(g, -100, -100, key, k);
            }
        }

        public static void DrawDot(Graphics g, float x, float y, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y + 5.5f, 6, 6);
        }

        /// <summary>Soft fade at the top / bottom of a scrolled list, so rows slide in and out.</summary>
        public static void FadeEdges(Bitmap bmp, float rs, int padUnscaled, bool top, bool bottom)
        {
            if (!top && !bottom) return;
            int Z = (int)Math.Round(22 * rs);
            int pad = (int)Math.Round(padUnscaled * rs);
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new byte[data.Stride];
                for (int y = 0; y < bmp.Height; y++)
                {
                    float a = 1f;
                    int yy = y - pad;
                    if (top && yy < Z) a = Math.Max(0, yy) / (float)Z;
                    if (bottom && yy > bmp.Height - 2 * pad - Z) a = Math.Min(a, Math.Max(0, bmp.Height - 2 * pad - yy) / (float)Z);
                    if (top && y < pad) a = 0;
                    if (bottom && y >= bmp.Height - pad) a = 0;
                    if (a >= 1f) continue;
                    var ptr = data.Scan0 + y * data.Stride;
                    Marshal.Copy(ptr, row, 0, data.Stride);
                    for (int i = 0; i < bmp.Width * 4; i++) row[i] = (byte)(row[i] * a);   // premultiplied: scale all channels
                    Marshal.Copy(row, 0, ptr, data.Stride);
                }
            }
            finally { bmp.UnlockBits(data); }
        }
    }

    /// <summary>DPI handling shared by launcher and setup (sharp at 150 / 200 %, follows monitor changes).</summary>
    static class BladeDpi
    {
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        /// <summary>Call first in Main. Per-monitor v2 (Windows 10 1703+), else system aware.</summary>
        public static void Enable()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;   // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
            }
            catch (EntryPointNotFoundException) { }
            try { SetProcessDPIAware(); } catch (EntryPointNotFoundException) { }
        }

        /// <summary>Window icon: the game's own icon from the player's installation (runtime only), else the embedded crown icon.</summary>
        public static System.Drawing.Icon AppIcon(string preferredFile = null)
        {
            try
            {
                // the HD icon the setup built from the player's game, if there is one
                if (!string.IsNullOrEmpty(preferredFile) && System.IO.File.Exists(preferredFile))
                    return new System.Drawing.Icon(preferredFile);
            }
            catch (Exception) { }
            try
            {
                using (var s = System.Reflection.Assembly.GetEntryAssembly().GetManifestResourceStream("tzar-hd.ico"))
                    return s != null ? new System.Drawing.Icon(s) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>DPI of the monitor the window is on, else the system DPI.</summary>
        public static float WindowDpi(Control c)
        {
            try
            {
                uint d = GetDpiForWindow(c.Handle);
                if (d > 0) return d;
            }
            catch (EntryPointNotFoundException) { }
            using (var g = c.CreateGraphics()) return g.DpiX;
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>Handles WM_DPICHANGED: returns the new scale (DPI / 96) and moves the window to Windows' suggestion; 0 if not that message.</summary>
        public static float HandleDpiChanged(Form f, ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg != WM_DPICHANGED) return 0;
            float scale = (m.WParam.ToInt64() & 0xFFFF) / 96f;
            var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
            f.Bounds = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            m.Result = IntPtr.Zero;
            return scale;
        }

        /// <summary>
        /// Draws via a 96-dpi back buffer at the real pixel size: point-sized fonts then keep their 100 % size and only
        /// the one ScaleTransform enlarges everything (the window's own Graphics reports 144 / 192 dpi and would scale
        /// the fonts a second time).
        /// </summary>
        public static void Paint(PaintEventArgs e, Control c, float scale, ref Bitmap backBuffer, Action<Graphics> render)
        {
            int bw = Math.Max(1, c.ClientSize.Width), bh = Math.Max(1, c.ClientSize.Height);
            if (backBuffer == null || backBuffer.Width != bw || backBuffer.Height != bh)
            {
                if (backBuffer != null) backBuffer.Dispose();
                backBuffer = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                backBuffer.SetResolution(96, 96);
            }
            using (var g = Graphics.FromImage(backBuffer))
            {
                g.ScaleTransform(scale, scale);
                render(g);
            }
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(backBuffer, new Rectangle(0, 0, bw, bh), new Rectangle(0, 0, bw, bh), GraphicsUnit.Pixel);
        }
    }
}
