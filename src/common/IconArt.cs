using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace TzarHD
{
    /// <summary>
    /// The HD icon, laid out like the game's title logo: the ornate golden "TZAR" on red velvet, a small superscript
    /// "HD", a thin gold rule and "THE BURDEN OF THE CROWN" widely spaced below (drawn here, in English, so the
    /// localised subtitle of the title picture is never used). The setup builds it at install time from the player's
    /// own IMAGES\SCREENS\TITLE.BMP (800 × 600), so no game artwork is part of this project.
    /// Below <see cref="TextFrom"/> px the icon shows the ornate "T" alone (the full logo would only be noise there).
    /// The fallback icon in the EXE (<see cref="Fallback"/>) uses drawn lettering only.
    /// </summary>
    static class IconArt
    {
        public const int TextFrom = 64;
        public const string IconFile = "tzar-hd.ico";
        const string LogoFont = "Palatino Linotype";
        static readonly int[] Sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };

        // positions in TITLE.BMP (800 × 600)
        static readonly Rectangle Letters = new Rectangle(40, 176, 690, 262);   // "TZAR" incl. the tail of the Z
        const int SubTop = 380;                                                 // localised subtitle below this line …
        const int TailLeft = 316, TailRight = 394;                              // … except the Z's tail between these
        static readonly Rectangle VelvetBand = new Rectangle(40, 440, 690, 34); // plain velvet, used to cover the subtitle
        static readonly Rectangle VelvetBg = new Rectangle(60, 0, 340, 170);    // plain velvet for the background
        static readonly Rectangle LetterT = new Rectangle(40, 182, 186, 190);   // the ornate T

        public static Bitmap LoadTitle(string gameDir)
        {
            var p = Path.Combine(gameDir, @"IMAGES\SCREENS\TITLE.BMP");
            if (!File.Exists(p)) return null;
            try
            {
                using (var fs = File.OpenRead(p))
                using (var tmp = Image.FromStream(fs))
                    return tmp.Width == 800 && tmp.Height == 600 ? new Bitmap(tmp) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Writes _HDPatch\tzar-hd.ico from the game's title picture. False if the picture is missing.</summary>
        public static bool CreateFromGame(string gameDir, string icoPath)
        {
            using (var title = LoadTitle(gameDir))
            {
                if (title == null) return false;
                const int n = 768;
                using (var logo = Compose(title, n, true))
                using (var small = Compose(title, n, false))
                    Write(icoPath, logo, small);
            }
            return true;
        }

        static void Write(string icoPath, Bitmap logo, Bitmap small)
        {
            var frames = new Bitmap[Sizes.Length];
            try
            {
                for (int i = 0; i < Sizes.Length; i++)
                    frames[i] = Scale(Sizes[i] >= TextFrom ? logo : small, Sizes[i]);
                var dir = Path.GetDirectoryName(icoPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                WriteIco(icoPath, frames);
            }
            finally
            {
                foreach (var f in frames) if (f != null) f.Dispose();
            }
        }

        /// <summary>Square n × n picture: the full logo, or the ornate T alone for small sizes.</summary>
        public static Bitmap Compose(Bitmap title, int n, bool full)
        {
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(title, new Rectangle(0, 0, n, n), VelvetBg.X, VelvetBg.Y, VelvetBg.Width, VelvetBg.Height, GraphicsUnit.Pixel, ia);
                    Vignette(g, n);
                    if (!full)
                    {
                        float k = n * 0.90f / LetterT.Height;
                        float w = LetterT.Width * k, h = LetterT.Height * k;
                        g.DrawImage(title, new Rectangle((int)((n - w) / 2), (int)((n - h) / 2), (int)w, (int)h),
                            LetterT.X, LetterT.Y, LetterT.Width, LetterT.Height, GraphicsUnit.Pixel, ia);
                        return bmp;
                    }
                    using (var letters = Wordmark(title))
                    {
                        float margin = n * 0.04f;
                        float k = (n - 2 * margin - n * 0.13f) / letters.Width;   // room for the superscript HD
                        float w = letters.Width * k, h = letters.Height * k;
                        float top = n * 0.24f;   // logo block (letters, rule, subtitle) roughly centred
                        g.DrawImage(letters, new RectangleF(margin, top, w, h));
                        DrawLettering(g, n, new RectangleF(margin, top, w, h));
                    }
                }
            }
            return bmp;
        }

        /// <summary>The golden letters with the localised subtitle covered by plain velvet.</summary>
        static Bitmap Wordmark(Bitmap title)
        {
            var b = new Bitmap(Letters.Width, Letters.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.DrawImage(title, new Rectangle(0, 0, b.Width, b.Height), Letters, GraphicsUnit.Pixel);
                int y0 = SubTop - Letters.Y, hgt = Letters.Bottom - SubTop;
                foreach (var seg in new[] { new[] { Letters.X, TailLeft }, new[] { TailRight, Letters.Right } })
                {
                    int x0 = seg[0] - Letters.X, w = seg[1] - seg[0];
                    g.DrawImage(title, new Rectangle(x0, y0, w, hgt),
                        new Rectangle(seg[0], VelvetBand.Y, w, VelvetBand.Height), GraphicsUnit.Pixel);
                }
            }
            Feather(b, 34);
            return b;
        }

        /// <summary>Fades the edges of the cut-out to transparent so it melts into the velvet behind it.</summary>
        static void Feather(Bitmap b, int f)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[d.Stride];
                for (int y = 0; y < b.Height; y++)
                {
                    var ptr = d.Scan0 + y * d.Stride;
                    System.Runtime.InteropServices.Marshal.Copy(ptr, row, 0, d.Stride);
                    float ay = Math.Min(1f, Math.Min(y, b.Height - 1 - y) / (float)f);
                    for (int x = 0; x < b.Width; x++)
                    {
                        float a = Math.Min(ay, Math.Min(1f, Math.Min(x, b.Width - 1 - x) / (float)f));
                        a = a * a * (3 - 2 * a);
                        row[x * 4 + 3] = (byte)(row[x * 4 + 3] * a);
                    }
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, ptr, d.Stride);
                }
            }
            finally { b.UnlockBits(d); }
        }

        static void Vignette(Graphics g, int n)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(-n * 0.35f, -n * 0.35f, n * 1.7f, n * 1.7f);
                using (var br = new PathGradientBrush(p) { CenterColor = Color.FromArgb(0, 0, 0, 0), SurroundColors = new[] { Color.FromArgb(200, 0, 0, 0) } })
                {
                    br.FocusScales = new PointF(0.55f, 0.55f);
                    g.FillRectangle(br, 0, 0, n, n);
                }
            }
        }

        /// <summary>Superscript "HD", a thin gold rule and the spread English subtitle under the wordmark.</summary>
        static void DrawLettering(Graphics g, int n, RectangleF word)
        {
            FontFamily fam;
            try { fam = new FontFamily(LogoFont); }
            catch (ArgumentException) { fam = new FontFamily(System.Drawing.Text.GenericFontFamilies.Serif); }
            using (fam)
            using (var hd = Line(fam, "HD", 100f, 4f, true))
            {
                // the letters' cap height is ~70 % of the crop height (the Z's tail hangs below)
                float cap = word.Height * 0.70f;
                var bh = hd.GetBounds();
                float k = cap * 0.34f / bh.Height;
                Fit(hd, k, 0, 0);
                bh = hd.GetBounds();
                Fit(hd, 1, word.Right + n * 0.012f - bh.X, word.Top + cap * 0.02f - bh.Y);

                float margin = n * 0.06f, usable = n - 2 * margin;
                float ruleY = word.Top + word.Height + n * 0.035f, ruleH = Math.Max(1.5f, n * 0.006f);
                using (var sub = Spread(fam, "THE BURDEN OF THE CROWN", n * 0.042f, margin, usable, ruleY + ruleH + n * 0.03f))
                using (var rule = new GraphicsPath())
                {
                    rule.AddRectangle(new RectangleF(margin, ruleY, usable, ruleH));
                    foreach (var p in new[] { sub, hd, rule }) Shadow(g, p, n);
                    Gold(g, rule); Gold(g, sub); Gold(g, hd);
                }
            }
        }

        /// <summary>Fallback icon for the EXE: drawn lettering only ("TZAR" + HD), no game artwork.</summary>
        public static void Fallback(string icoPath)
        {
            Func<int, bool, Bitmap> make = (n, full) =>
            {
                var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var bg = new LinearGradientBrush(new Point(0, 0), new Point(0, n), Color.FromArgb(0x7a, 0x0e, 0x0c), Color.FromArgb(0x2a, 0x03, 0x03)))
                        g.FillRectangle(bg, 0, 0, n, n);
                    Vignette(g, n);
                    using (var fam = new FontFamily(LogoFont))
                    using (var word = Line(fam, full ? "TZAR" : "T", 100f, 6f, true))
                    {
                        var b = word.GetBounds();
                        float k = Math.Min(n * (full ? 0.74f : 0.86f) / b.Width, n * (full ? 0.36f : 0.80f) / b.Height);
                        Fit(word, k, 0, 0);
                        b = word.GetBounds();
                        Fit(word, 1, (n - b.Width) / 2 - n * 0.05f - b.X, (full ? n * 0.22f : (n - b.Height) / 2) - b.Y);
                        Shadow(g, word, n);
                        Gold(g, word);
                        if (full) DrawLettering(g, n, word.GetBounds());
                    }
                }
                return bmp;
            };
            using (var logo = make(768, true))
            using (var small = make(768, false))
                Write(icoPath, logo, small);
        }

        static GraphicsPath Line(FontFamily fam, string text, float em, float tracking, bool bold)
        {
            var path = new GraphicsPath();
            float x = 0;
            using (var fmt = StringFormat.GenericTypographic)
                foreach (char ch in text)
                {
                    if (ch == ' ') { x += em * 0.30f; continue; }
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddString(ch.ToString(), fam, (int)(bold ? FontStyle.Bold : FontStyle.Regular), em, new PointF(0, 0), fmt);
                        var b = gp.GetBounds();
                        using (var m = new Matrix(1, 0, 0, 1, x - b.X, 0)) gp.Transform(m);
                        path.AddPath(gp, false);
                        x += b.Width + tracking;
                    }
                }
            return path;
        }

        static GraphicsPath Spread(FontFamily fam, string text, float capHeight, float x0, float width, float top)
        {
            var path = new GraphicsPath();
            var glyphs = new GraphicsPath[text.Length];
            float cap = 0;
            using (var fmt = StringFormat.GenericTypographic)
                for (int i = 0; i < text.Length; i++)
                {
                    glyphs[i] = new GraphicsPath();
                    if (text[i] != ' ') glyphs[i].AddString(text[i].ToString(), fam, (int)FontStyle.Regular, 100f, new PointF(0, 0), fmt);
                    if (glyphs[i].PointCount > 0) cap = Math.Max(cap, glyphs[i].GetBounds().Height);
                }
            float k = capHeight / cap, space = capHeight * 0.6f, sumW = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (glyphs[i].PointCount == 0) { sumW += space; continue; }
                Fit(glyphs[i], k, 0, 0);
                sumW += glyphs[i].GetBounds().Width;
            }
            float gap = (width - sumW) / (text.Length - 1), x = x0;
            for (int i = 0; i < text.Length; i++)
            {
                if (glyphs[i].PointCount == 0) { x += space + gap; glyphs[i].Dispose(); continue; }
                var b = glyphs[i].GetBounds();
                Fit(glyphs[i], 1, x - b.X, top - b.Y);
                path.AddPath(glyphs[i], false);
                x += b.Width + gap;
                glyphs[i].Dispose();
            }
            return path;
        }

        static void Fit(GraphicsPath p, float k, float dx, float dy)
        {
            using (var m = new Matrix(k, 0, 0, k, dx, dy)) p.Transform(m);
        }

        static void Shadow(Graphics g, GraphicsPath p, int n)
        {
            using (var sp = (GraphicsPath)p.Clone())
            {
                using (var m = new Matrix(1, 0, 0, 1, n * 0.004f, n * 0.006f)) sp.Transform(m);
                for (int i = 4; i >= 1; i--)
                    using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0), n * 0.006f * i) { LineJoin = LineJoin.Round })
                        g.DrawPath(pen, sp);
                using (var br = new SolidBrush(Color.FromArgb(140, 0, 0, 0))) g.FillPath(br, sp);
            }
        }

        static void Gold(Graphics g, GraphicsPath p)
        {
            var r = p.GetBounds();
            using (var br = new LinearGradientBrush(new PointF(0, r.Top - 1), new PointF(0, r.Bottom + 1), Color.White, Color.White))
            {
                br.InterpolationColors = new ColorBlend
                {
                    Positions = new[] { 0f, 0.45f, 0.55f, 1f },
                    Colors = new[] { Color.FromArgb(255, 241, 184), Color.FromArgb(233, 187, 76), Color.FromArgb(168, 112, 29), Color.FromArgb(240, 200, 104) },
                };
                g.FillPath(br, p);
            }
        }

        public static Bitmap Scale(Bitmap src, int size)
        {
            var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return dst;
        }

        /// <summary>ICO with 32-bit BMP entries, 256 px as PNG (as Windows expects).</summary>
        public static void WriteIco(string path, Bitmap[] imgs)
        {
            var blobs = new byte[imgs.Length][];
            for (int i = 0; i < imgs.Length; i++)
                blobs[i] = imgs[i].Width >= 256 ? Png(imgs[i]) : Dib(imgs[i]);
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, true))
                {
                    w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)imgs.Length);
                    int off = 6 + 16 * imgs.Length;
                    for (int i = 0; i < imgs.Length; i++)
                    {
                        int s = imgs[i].Width;
                        w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                        w.Write((byte)0); w.Write((byte)0);
                        w.Write((ushort)1); w.Write((ushort)32);
                        w.Write(blobs[i].Length); w.Write(off);
                        off += blobs[i].Length;
                    }
                    foreach (var b in blobs) w.Write(b);
                }
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        static byte[] Png(Bitmap b) { using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); } }

        static byte[] Dib(Bitmap b)
        {
            int s = b.Width;
            int maskRow = ((s + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(0); w.Write(s * s * 4 + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = s - 1; y >= 0; y--)
                    for (int x = 0; x < s; x++)
                    {
                        var c = b.GetPixel(x, y);
                        w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                    }
                for (int y = s - 1; y >= 0; y--)
                {
                    var row = new byte[maskRow];
                    for (int x = 0; x < s; x++)
                        if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                    w.Write(row);
                }
                return ms.ToArray();
            }
        }
    }
}
