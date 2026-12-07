using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace TzarHD
{
    public class Banner : Panel
    {
        private Image _art;

        public Banner(string gameDir)
        {
            Height = 150;
            Dock = DockStyle.Top;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            LoadGameArt(gameDir);
        }

        private void LoadGameArt(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir)) return;
            string[] candidates = {
                Path.Combine(gameDir, @"IMAGES\SCREENS\TITLE.BMP"),
                Path.Combine(gameDir, @"IMAGES\SCREENS\S_MAIN\BACK.BMP")
            };
            foreach (string p in candidates)
            {
                if (!File.Exists(p)) continue;
                try
                {
                    using (var fs = File.OpenRead(p))
                    using (var tmp = Image.FromStream(fs))
                        _art = new Bitmap(tmp);
                    return;
                }
                catch { }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _art != null) { _art.Dispose(); _art = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(0x1B, 0x28, 0x40), Color.FromArgb(0x0E, 0x15, 0x22), 30f))
                g.FillRectangle(bg, ClientRectangle);

            // Runtime artwork from the player's installed game on the right side
            int artW = (int)(Width * 0.42);
            int artX = Width - artW - 22;
            var artRect = new Rectangle(artX, 16, artW, Height - 32);
            if (_art != null)
            {
                // Aspect-preserving crop (center-top) so 4:3 TITLE.BMP is never stretched
                float srcAspect = (float)_art.Width / _art.Height;
                float dstAspect = (float)artRect.Width / artRect.Height;
                Rectangle srcRect;
                if (srcAspect < dstAspect)
                {
                    int cropH = (int)(_art.Width / dstAspect);
                    int cropY = Math.Max(0, (_art.Height - cropH) / 2 - 18);
                    srcRect = new Rectangle(0, cropY, _art.Width, Math.Min(cropH, _art.Height - cropY));
                }
                else
                {
                    int cropW = (int)(_art.Height * dstAspect);
                    srcRect = new Rectangle((_art.Width - cropW) / 2, 0, cropW, _art.Height);
                }
                g.DrawImage(_art, artRect, srcRect, GraphicsUnit.Pixel);
                var fadeRect = new Rectangle(artRect.X, artRect.Y, 80, artRect.Height);
                using (var fade = new LinearGradientBrush(fadeRect,
                    Color.FromArgb(0x13, 0x1D, 0x30), Color.FromArgb(0, 0x13, 0x1D, 0x30), 0f))
                {
                    fade.WrapMode = WrapMode.TileFlipX;
                    g.FillRectangle(fade, artRect.X, artRect.Y, 79, artRect.Height);
                }
                using (var pen = new Pen(Theme.Brass, 1f))
                    g.DrawRectangle(pen, artRect);
            }

            // Title text on the left
            using (var fTitle = Theme.Display(28f, FontStyle.Bold))
            using (var fSub = Theme.Ui(9.5f, FontStyle.Bold))
            using (var fVer = Theme.Ui(8.5f))
            using (var brShadow = new SolidBrush(Color.Black))
            using (var brGold = new SolidBrush(Theme.BrassBright))
            using (var brBlue = new SolidBrush(Color.FromArgb(0x92, 0xB0, 0xDF)))
            using (var brMute = new SolidBrush(Theme.TextMuted))
            {
                g.DrawString("TZAR", fTitle, brShadow, 29, 25);
                g.DrawString("TZAR", fTitle, brGold, 28, 24);
                g.DrawString("THE BURDEN OF THE CROWN  ·  HD EDITION", fSub, brBlue, 30, 74);
                g.DrawString("HD LAUNCHER  ·  v" + AppInfo.Version, fVer, brMute, 30, 102);
            }

            // Bottom brass divider
            using (var pen = new Pen(Theme.Brass, 2f))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
    }
}
