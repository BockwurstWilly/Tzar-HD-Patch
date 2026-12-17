using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace TzarHD
{
    /// <summary>
    /// A simple gold crown drawn in code (own drawing, no game or web artwork). Used in the header logo, on the
    /// Start page and for the launcher's window / file icon.
    /// </summary>
    static class CrownArt
    {
        static readonly Color Edge = Color.FromArgb(0x5a, 0x3a, 0x0a);

        public static void Draw(Graphics g, RectangleF r)
        {
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var st = g.Save();
            // design space 120 x 100
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 120f, r.Height / 100f);
            float pw = Math.Max(2.5f, 1.1f * 120f / Math.Max(1f, r.Width));   // at least ~1 px on screen

            using (var gold = new LinearGradientBrush(new PointF(0, 6), new PointF(0, 94), Color.White, Color.White))
            using (var pen = new Pen(Edge, pw) { LineJoin = LineJoin.Round })
            {
                gold.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0xff, 0xf1, 0xb8), Color.FromArgb(0xe9, 0xbb, 0x4c), Color.FromArgb(0xa8, 0x70, 0x1d), Color.FromArgb(0xf0, 0xc8, 0x68) },
                    Positions = new[] { 0f, 0.45f, 0.55f, 1f },
                };
                var body = new[]
                {
                    new PointF(14, 78), new PointF(8, 30), new PointF(34, 52), new PointF(46, 14), new PointF(60, 44),
                    new PointF(74, 14), new PointF(86, 52), new PointF(112, 30), new PointF(106, 78),
                };
                g.FillPolygon(gold, body);
                g.DrawPolygon(pen, body);
                using (var band = RoundRect(new RectangleF(12, 78, 96, 14), 3))
                {
                    g.FillPath(gold, band);
                    g.DrawPath(pen, band);
                }
                foreach (var p in new[] { new PointF(8, 28), new PointF(46, 12), new PointF(74, 12), new PointF(112, 28) })
                {
                    g.FillEllipse(gold, p.X - 6, p.Y - 6, 12, 12);
                    g.DrawEllipse(pen, p.X - 6, p.Y - 6, 12, 12);
                }
            }
            Gem(g, 60, 85, 4.5f, Color.FromArgb(0xb3, 0x22, 0x1b), Color.FromArgb(0x4a, 0x0a, 0x06));
            Gem(g, 34, 85, 3.5f, Color.FromArgb(0x2c, 0x5f, 0xb0), Color.FromArgb(0x0a, 0x1f, 0x4a));
            Gem(g, 86, 85, 3.5f, Color.FromArgb(0x2c, 0x5f, 0xb0), Color.FromArgb(0x0a, 0x1f, 0x4a));
            Gem(g, 60, 58, 5f, Color.FromArgb(0xb3, 0x22, 0x1b), Color.FromArgb(0x4a, 0x0a, 0x06));
            g.Restore(st);
            g.SmoothingMode = oldMode;
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void Gem(Graphics g, float cx, float cy, float rad, Color fill, Color edge)
        {
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, cx - rad, cy - rad, rad * 2, rad * 2);
            using (var p = new Pen(edge, 1.5f)) g.DrawEllipse(p, cx - rad, cy - rad, rad * 2, rad * 2);
            using (var hi = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillEllipse(hi, cx - rad * 0.55f, cy - rad * 0.65f, rad * 0.7f, rad * 0.55f);
        }

        /// <summary>Renders the crown as a square image (for the .ico written by the build's icon tool).</summary>
        public static Bitmap Render(int size)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            bmp.SetResolution(96, 96);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                float pad = size * 0.04f;
                float w = size - 2 * pad, h = w * 100f / 120f;
                Draw(g, new RectangleF(pad, (size - h) / 2f, w, h));
            }
            return bmp;
        }
    }
}
