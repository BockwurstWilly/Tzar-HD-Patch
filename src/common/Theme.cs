using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TzarHD
{
    /// <summary>
    /// Theme C: "Koenigsblau & Messing" (Royal Navy + Hammered Brass, Year-2000 Strategy Edition look).
    /// </summary>
    public static class Theme
    {
        public static readonly Color BgWindow     = Color.FromArgb(0x11, 0x18, 0x24);
        public static readonly Color BgNav        = Color.FromArgb(0x15, 0x1E, 0x2E);
        public static readonly Color BgFooter     = Color.FromArgb(0x0D, 0x13, 0x1D);
        public static readonly Color BgRow        = Color.FromArgb(0x16, 0x20, 0x30);
        public static readonly Color BgRowFocus   = Color.FromArgb(0x26, 0x30, 0x42);
        public static readonly Color BgInput      = Color.FromArgb(0x0D, 0x13, 0x1F);
        public static readonly Color BgBtnTop     = Color.FromArgb(0x22, 0x31, 0x4A);
        public static readonly Color BgBtnBot     = Color.FromArgb(0x16, 0x20, 0x33);
        public static readonly Color BgBtnHov     = Color.FromArgb(0x2D, 0x41, 0x62);
        public static readonly Color BgPlayTop    = Color.FromArgb(0xC9, 0x9D, 0x3E);
        public static readonly Color BgPlayBot    = Color.FromArgb(0x8C, 0x66, 0x18);
        public static readonly Color BgPlayHov    = Color.FromArgb(0xDF, 0xB2, 0x52);
        public static readonly Color Brass        = Color.FromArgb(0xB5, 0x8D, 0x3D);
        public static readonly Color BrassBright  = Color.FromArgb(0xF0, 0xCD, 0x74);
        public static readonly Color BorderSubtle = Color.FromArgb(0x24, 0x33, 0x4D);
        public static readonly Color BorderInput  = Color.FromArgb(0x49, 0x60, 0x87);
        public static readonly Color TextPrimary  = Color.FromArgb(0xE8, 0xEC, 0xF4);
        public static readonly Color TextMuted    = Color.FromArgb(0x98, 0xA8, 0xC4);
        public static readonly Color TextDark     = Color.FromArgb(0x12, 0x0E, 0x05);
        public static readonly Color ToggleOnBg   = Color.FromArgb(0x21, 0x4A, 0x39);
        public static readonly Color ToggleOnEdge = Color.FromArgb(0x53, 0xB8, 0x88);

        public static Font Display(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font("Georgia", size, style, GraphicsUnit.Point);
        }

        public static Font Ui(float size = 9.5f, FontStyle style = FontStyle.Regular)
        {
            return new Font("Segoe UI", size, style, GraphicsUnit.Point);
        }

        public static Panel Rule(int x, int y, int w)
        {
            var p = new Panel { Left = x, Top = y, Width = w, Height = 2, BackColor = Color.Transparent };
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var br = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, p.Width), 2), Brass, BorderSubtle, 0f))
                    e.Graphics.FillRectangle(br, 0, 0, p.Width, 1);
            };
            return p;
        }

        public static void ScaleToDpi(Form form)
        {
            float scale;
            using (Graphics g = form.CreateGraphics()) scale = g.DpiX / 96f;
            if (Math.Abs(scale - 1f) < 0.02f) return;
            form.SuspendLayout();
            ScaleControlTree(form, scale);
            form.ClientSize = new Size((int)Math.Round(form.ClientSize.Width * scale),
                                       (int)Math.Round(form.ClientSize.Height * scale));
            form.ResumeLayout(true);
        }

        private static void ScaleControlTree(Control parent, float scale)
        {
            foreach (Control c in parent.Controls)
            {
                c.Left = (int)Math.Round(c.Left * scale);
                c.Top = (int)Math.Round(c.Top * scale);
                c.Width = (int)Math.Round(c.Width * scale);
                c.Height = (int)Math.Round(c.Height * scale);
                if (c.Controls.Count > 0) ScaleControlTree(c, scale);
            }
        }
    }

    public class RowPanel : Panel
    {
        private bool _focused;
        public bool IsHighlighted
        {
            get { return _focused; }
            set { if (_focused != value) { _focused = value; Invalidate(); } }
        }

        public RowPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.BgRow;
            Height = 38;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var bg = new SolidBrush(_focused ? Theme.BgRowFocus : Theme.BgRow))
                g.FillRectangle(bg, ClientRectangle);
            using (var pen = new Pen(_focused ? Theme.Brass : Theme.BorderSubtle))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (_focused)
            {
                using (var bar = new SolidBrush(Theme.BrassBright))
                    g.FillRectangle(bar, 0, 0, 4, Height);
            }
        }
    }

    public class RetroToggle : Control
    {
        private bool _checked;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public RetroToggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.Opaque, false);
            Size = new Size(120, 26);
            Cursor = Cursors.Hand;
            Font = Theme.Ui(9.5f, FontStyle.Bold);
            TabStop = true;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            Checked = !Checked;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Checked = !Checked; e.Handled = true; }
            else if (e.KeyCode == Keys.Left) { Checked = false; e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Checked = true; e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Parent != null)
            {
                Color bg = (Parent is RowPanel && ((RowPanel)Parent).IsHighlighted) ? Theme.BgRowFocus : Parent.BackColor;
                using (var br = new SolidBrush(bg)) g.FillRectangle(br, ClientRectangle);
            }
            int trackW = 44, trackH = 22, ty = (Height - trackH) / 2;
            var track = new Rectangle(0, ty, trackW, trackH);
            using (var bg = new SolidBrush(_checked ? Theme.ToggleOnBg : Theme.BgInput))
                g.FillRectangle(bg, track);
            using (var pen = new Pen(_checked ? Theme.ToggleOnEdge : Theme.BorderInput))
                g.DrawRectangle(pen, track.X, track.Y, track.Width - 1, track.Height - 1);

            int knobX = _checked ? (trackW - 20) : 2;
            using (var kb = new SolidBrush(_checked ? Theme.BrassBright : Theme.TextMuted))
                g.FillRectangle(kb, knobX, ty + 3, 18, trackH - 6);

            string lbl = _checked ? L.T("An", "On") : L.T("Aus", "Off");
            using (var tb = new SolidBrush(_checked ? Theme.BrassBright : Theme.TextMuted))
                g.DrawString(lbl, Font, tb, trackW + 10, (Height - Font.Height) / 2 - 1);
        }
    }

    public class RetroButton : Button
    {
        public bool IsPrimary;
        public bool IsNav;
        public bool IsActiveNav;
        private bool _hover;

        public RetroButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.Ui(9.5f, FontStyle.Bold);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var r = ClientRectangle;
            if (r.Width <= 0 || r.Height <= 0) return;

            Color cTop, cBot, border, fg;
            if (IsPrimary)
            {
                cTop = _hover ? Theme.BgPlayHov : Theme.BgPlayTop;
                cBot = Theme.BgPlayBot;
                border = Theme.BrassBright;
                fg = Theme.TextDark;
            }
            else if (IsNav)
            {
                cTop = IsActiveNav ? Color.FromArgb(0x29, 0x3E, 0x61) : (_hover ? Color.FromArgb(0x21, 0x2F, 0x47) : Color.FromArgb(0x1A, 0x25, 0x38));
                cBot = IsActiveNav ? Color.FromArgb(0x1B, 0x29, 0x42) : cTop;
                border = IsActiveNav ? Theme.Brass : Color.FromArgb(0x28, 0x38, 0x54);
                fg = IsActiveNav ? Theme.BrassBright : Theme.TextPrimary;
            }
            else
            {
                cTop = _hover ? Theme.BgBtnHov : Theme.BgBtnTop;
                cBot = Theme.BgBtnBot;
                border = _hover ? Theme.Brass : Theme.BorderInput;
                fg = Enabled ? Theme.TextPrimary : Theme.TextMuted;
            }

            using (var br = new LinearGradientBrush(r, cTop, cBot, IsNav ? 0f : 90f))
                g.FillRectangle(br, r);
            using (var pen = new Pen(border))
                g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);

            if (IsNav && IsActiveNav)
            {
                using (var bar = new SolidBrush(Theme.BrassBright))
                    g.FillRectangle(bar, 0, 0, 4, r.Height);
            }

            TextFormatFlags flags = IsNav
                ? (TextFormatFlags.VerticalCenter | TextFormatFlags.Left)
                : (TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            var tr = IsNav ? new Rectangle(14, 0, r.Width - 18, r.Height) : r;
            TextRenderer.DrawText(g, Text, Font, tr, fg, flags);
        }
    }

    public class RetroCombo : ComboBox
    {
        public RetroCombo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.BgInput;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Ui(9.5f);
            ItemHeight = 22;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(sel ? Theme.BgRowFocus : Theme.BgInput))
                e.Graphics.FillRectangle(bg, e.Bounds);
            string text = GetItemText(Items[e.Index]);
            TextRenderer.DrawText(e.Graphics, text, Font, e.Bounds, sel ? Theme.BrassBright : Theme.TextPrimary,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    public class RetroSlider : Control
    {
        private int _min = 1, _max = 5, _val = 2;
        public event EventHandler ValueChanged;

        public int Minimum { get { return _min; } set { _min = value; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = value; Invalidate(); } }
        public int Value
        {
            get { return _val; }
            set
            {
                int cl = Math.Max(_min, Math.Min(_max, value));
                if (_val != cl)
                {
                    _val = cl;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public RetroSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = new Size(220, 26);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        private void SetFromX(int x)
        {
            int pad = 8;
            double t = (double)(x - pad) / Math.Max(1, Width - pad * 2);
            t = Math.Max(0.0, Math.Min(1.0, t));
            Value = _min + (int)Math.Round(t * (_max - _min));
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); SetFromX(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) SetFromX(e.X); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) { Value--; e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Value++; e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Parent != null)
            {
                Color bg = (Parent is RowPanel && ((RowPanel)Parent).IsHighlighted) ? Theme.BgRowFocus : Parent.BackColor;
                using (var br = new SolidBrush(bg)) g.FillRectangle(br, ClientRectangle);
            }
            int pad = 8, cy = Height / 2;
            int trackW = Width - pad * 2;
            using (var bg = new SolidBrush(Theme.BgInput)) g.FillRectangle(bg, pad, cy - 3, trackW, 6);
            using (var pen = new Pen(Theme.BorderInput)) g.DrawRectangle(pen, pad, cy - 3, trackW, 6);

            double t = (_max > _min) ? (double)(_val - _min) / (_max - _min) : 0.0;
            int fillW = (int)Math.Round(t * trackW);
            using (var br = new SolidBrush(Theme.Brass)) g.FillRectangle(br, pad + 1, cy - 2, Math.Max(0, fillW - 1), 4);
            int kx = pad + fillW - 6;
            using (var kb = new SolidBrush(Theme.BrassBright)) g.FillRectangle(kb, kx, cy - 8, 12, 16);
        }
    }
}
