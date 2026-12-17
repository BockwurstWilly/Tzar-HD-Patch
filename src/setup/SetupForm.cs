using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TzarHD
{
    /// <summary>
    /// Setup in the launcher's "blades" look (Martian Gothic HD 1.3.1 standard, Tzar colours): one setup blade (install / update / done) and a quiet "log"
    /// blade. The work itself is the unchanged Installer; it runs on its own STA thread (shortcuts use COM).
    /// </summary>
    sealed class SetupForm : Form
    {
        const int W = 768, H = 432, S = 36, C = 9, TB = 10, TabTop = 62, TabBot = 300, HeadH = 64, FootH = 62;
        const int RowsTop = 82, RowH = 40, RowGap = 6, RowsW = 380, SideX = 400;

        enum Mode { Ready, Busy, Done, Removed, Failed }

        readonly BladeCanvas canvas = new BladeCanvas
        {
            W = W, H = H, S = S, C = C, TB = TB, TabTop = TabTop, TabBot = TabBot, HeadH = HeadH, FootH = FootH,
            TitleY = 14, Logo1Y = 9, Logo2Y = 38, LabelOffset = 70, LabelTop = 12,
            MottoFromBottom = 45, HintsFromBottom = 45, CreditsFromBottom = 21,
            Logo2b = "HD PATCH  ·  v" + AppInfo.Version,
        };
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<string> logLines = new List<string>();
        static readonly Color[] Main = { BladeCanvas.Rgb(0xf3e6c4), BladeCanvas.Rgb(0xdcc597), BladeCanvas.Rgb(0xb89a62) };
        static readonly Color[] Quiet = { BladeCanvas.Rgb(0xe6e0d0), BladeCanvas.Rgb(0xc8beaa), BladeCanvas.Rgb(0x9e937c) };

        string dir;
        bool desktop = true, startMenu = true;
        Mode mode = Mode.Ready;
        bool lastWasUpdate, removing;
        string stepText, errorText;
        float progress;
        int cur, focus;
        readonly float[] edgeX = new float[2];
        float scale = 1f;
        Bitmap backBuffer;
        PadKind activePadKind = PadKind.None;
        ushort prevButtons;
        int prevAxisY;
        DateTime nextRepeat = DateTime.MinValue;

        sealed class Hit { public RectangleF R; public Action OnClick; public string Tip; }
        sealed class RowSpec { public string Label, Value; public RowKind Kind; public bool On; }
        readonly List<Hit> hits = new List<Hit>();
        string shownTip;

        public SetupForm(string initialDir)
        {
            dir = initialDir ?? "";
            Text = "Tzar HD Patch – Setup v" + AppInfo.Version;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = BladeCanvas.BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            scale = BladeDpi.WindowDpi(this) / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
            var appIcon = BladeDpi.AppIcon();   // embedded tzar-hd.ico
            if (appIcon != null) Icon = appIcon;
            stepText = L.T("Prüfe …", "Checking …");
            for (int i = 0; i < 2; i++) edgeX[i] = TargetEdge(i);
            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
        }

        // ------------------------------------------------------------------ state

        bool Valid { get { return !string.IsNullOrEmpty(dir) && Game.Check(dir) == null; } }
        bool Installed { get { return Valid && File.Exists(Path.Combine(dir, @"_HDPatch\install.ini")); } }

        string InstalledVersion()
        {
            try
            {
                var ini = new IniFile(Path.Combine(dir, @"_HDPatch\install.ini"));
                var v = ini.Get("Install", "Version", "");
                return string.IsNullOrEmpty(v) ? null : v;
            }
            catch (Exception) { return null; }
        }

        List<Action> RowActions()
        {
            return new List<Action>
            {
                Browse,
                () => { desktop = !desktop; sounds.Play("toggle"); },
                () => { startMenu = !startMenu; sounds.Play("toggle"); },
            };
        }

        int BigIndex { get { return RowActions().Count; } }

        string Title()
        {
            switch (mode)
            {
                case Mode.Done: return L.T("Fertig", "Done");
                case Mode.Removed: return L.T("Entfernt", "Removed");
                case Mode.Failed: return L.T("Fehler", "Error");
                case Mode.Busy: return removing ? L.T("Entfernen", "Remove") : lastWasUpdate ? L.T("Aktualisieren", "Update") : L.T("Installieren", "Install");
                default: return Installed ? L.T("Aktualisieren", "Update") : L.T("Installieren", "Install");
            }
        }

        /// <summary>Focusable things on the setup blade, in order: rows, big button, small button.</summary>
        List<Action> Targets()
        {
            var t = new List<Action>();
            if (mode == Mode.Ready)
            {
                t.AddRange(RowActions());
                t.Add(RunInstall);
                if (Installed) t.Add(RunUninstall);
            }
            else if (mode == Mode.Done) { t.Add(OpenLauncher); t.Add(CloseWithSound); }
            else if (mode == Mode.Removed) t.Add(CloseWithSound);
            else if (mode == Mode.Failed) t.Add(() => { mode = Mode.Ready; focus = BigIndex; Invalidate(); });
            return t;
        }

        // ------------------------------------------------------------------ painting

        float TargetEdge(int i) { return i == cur ? cur * S - 3 : i > cur ? W - (2 - i) * S : (i + 1) * S; }

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BladeCanvas.BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            float edge = edgeX[cur];
            using (var shape = canvas.RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);
                var col = cur == 0 ? Main : Quiet;
                canvas.FillBlade(g, edge, col[0], col[1], col[2], 300, 520, 330);
                float cl = edge + 3 + TB + 24;
                float cw = (W - (1 - cur) * S - TB - 22) - (cur * S + TB + 24);
                var hints = new List<BladeHint>
                {
                    new BladeHint { Glyphs = new[] { "lb", "rb" }, Text = L.T("Seite", "Page"), Act = () => SelectPage(1 - cur) },
                    new BladeHint { Glyphs = new[] { "b" }, Text = L.T("Schließen", "Close"), Act = CloseWithSound },
                    new BladeHint { Glyphs = new[] { "a" }, Text = L.T("Wählen", "Select"), Act = ActivateFocus },
                };
                canvas.DrawHeadAndFoot(g, edge, cl, cw, cur == 0 ? Title() : L.T("Protokoll", "Log"),
                    L.T("„Schwer wiegt die Bürde der Krone.“", "“Heavy lies the burden of the crown.”"), false, hints, GlyphKind(),
                    (r, act) => hits.Add(new Hit { R = r, OnClick = act }));
                if (cur == 0) DrawSetup(g, cl, cw); else DrawLog(g, cl, cw);
                g.Restore(saved);
            }
            if (cur == 0) Strip(g, 1, false, edgeX[1]); else Strip(g, 0, true, S);
        }

        void Strip(Graphics g, int i, bool left, float edge)
        {
            var r = canvas.DrawStrip(g, i == 0 ? "setup" : L.T("protokoll", "log"), left, edge, i);
            int idx = i;
            hits.Add(new Hit { R = r, OnClick = () => SelectPage(idx) });
        }

        void DrawSetup(Graphics g, float cl, float cw)
        {
            var side = new RectangleF(cl + SideX, RowsTop, cw - SideX, 52);
            var small = new RectangleF(side.X, side.Bottom + 10, side.Width, 34);
            var k = GlyphKind();
            var targets = Targets();
            if (focus >= targets.Count) focus = Math.Max(0, targets.Count - 1);

            if (mode == Mode.Ready || mode == Mode.Busy)
            {
                bool busy = mode == Mode.Busy;
                var rows = new List<RowSpec>
                {
                    new RowSpec { Label = L.T("Spielordner", "Game folder"), Value = L.T("Ändern …", "Change …"), Kind = RowKind.Action },
                    new RowSpec { Label = L.T("Desktop-Verknüpfung", "Desktop shortcut"), Value = desktop ? L.T("An", "On") : L.T("Aus", "Off"), Kind = RowKind.Toggle, On = desktop },
                    new RowSpec { Label = L.T("Startmenü-Eintrag", "Start menu entry"), Value = startMenu ? L.T("An", "On") : L.T("Aus", "Off"), Kind = RowKind.Toggle, On = startMenu },
                };
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = new RectangleF(cl, RowsTop + i * (RowH + RowGap), RowsW, RowH);
                    BladeCanvas.DrawRow(g, r, rows[i].Label, rows[i].Value, rows[i].Kind, rows[i].On, !busy && focus == i);
                    if (!busy)
                    {
                        int idx = i;
                        hits.Add(new Hit { R = r, OnClick = () => { SetFocus(idx); targets[idx](); Invalidate(); } });
                    }
                }

                if (busy)
                {
                    BladeCanvas.DrawGlass(g, side, 26);
                    string pct = (int)Math.Round(progress * 100) + " %";
                    DrawCentered(g, side, pct, Theme.Display(13f), Theme.Ink);
                    DrawProgress(g, cl, cw);
                }
                else
                {
                    string big = (Installed ? L.T("Aktualisieren", "Update") : L.T("Installieren", "Install")).ToUpperInvariant();
                    if (Valid) DrawBig(g, side, "a", big, k, BigIndex);
                    else
                    {
                        BladeCanvas.DrawGlass(g, side, 26);
                        DrawCentered(g, side, big, Theme.Display(13f), Theme.InkFaint);
                    }
                    if (Installed) DrawSmall(g, small, L.T("HD-Patch entfernen …", "Remove HD patch …"), BigIndex + 1);
                    DrawStatus(g, cl, cw);
                }
            }
            else
            {
                string text;
                if (mode == Mode.Done)
                    text = (lastWasUpdate ? L.T("HD-Patch auf v{0} aktualisiert.", "HD patch updated to v{0}.") : L.T("HD-Patch v{0} installiert.", "HD patch v{0} installed."))
                        .Replace("{0}", AppInfo.Version) + "\n" + L.T("Gespielt wird über den HD Launcher.", "Play via the HD Launcher.");
                else if (mode == Mode.Removed) text = L.T("Der Spielordner ist wieder im Originalzustand.", "The game folder is back to its original state.");
                else text = errorText ?? "";
                using (var b = new SolidBrush(mode == Mode.Failed ? Theme.Warn : Theme.Ink))
                using (var sh = new SolidBrush(BladeCanvas.Highlight))
                {
                    var f = Theme.Display(11f);
                    var tr = new RectangleF(cl, RowsTop + 6, RowsW, H - FootH - RowsTop - 20);
                    g.DrawString(text, f, sh, new RectangleF(tr.X, tr.Y + 1, tr.Width, tr.Height));
                    g.DrawString(text, f, b, tr);
                }
                if (mode == Mode.Done)
                {
                    DrawBig(g, side, "a", L.T("LAUNCHER ÖFFNEN", "OPEN LAUNCHER"), k, 0);
                    DrawSmall(g, small, L.T("Schließen", "Close"), 1);
                }
                else if (mode == Mode.Removed) DrawSmall(g, new RectangleF(side.X, side.Y, side.Width, 40), L.T("Schließen", "Close"), 0);
                else DrawBig(g, side, "a", L.T("ZURÜCK", "BACK"), k, 0);
            }
        }

        void DrawBig(Graphics g, RectangleF r, string glyph, string text, PadKind k, int target)
        {
            if (focus == target) using (var ring = new Pen(Color.FromArgb(170, 190, 140, 50), 2.5f)) BladeCanvas.DrawRound(g, ring, RectangleF.Inflate(r, 3, 3), 29);
            BladeCanvas.DrawBigButton(g, r, glyph, text, k);
            hits.Add(new Hit { R = r, OnClick = () => { SetFocus(target); ActivateFocus(); } });
        }

        void DrawSmall(Graphics g, RectangleF r, string text, int target)
        {
            BladeCanvas.DrawGlass(g, r, r.Height / 2);
            if (focus == target) using (var ring = new Pen(Theme.Warn, 2f)) BladeCanvas.DrawRound(g, ring, r, r.Height / 2);
            DrawCentered(g, r, text, Theme.Display(10f), Theme.Ink);
            hits.Add(new Hit { R = r, OnClick = () => { SetFocus(target); ActivateFocus(); } });
        }

        static void DrawCentered(Graphics g, RectangleF r, string text, Font f, Color c)
        {
            var sz = g.MeasureString(text, f);
            BladeCanvas.DrawShadowText(g, text, f, c, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
        }

        /// <summary>Quiet status line above the footer: folder (middle-shortened, tooltip) and what will happen.</summary>
        void DrawStatus(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f);
            float y = H - 72 - 16;
            var ok = Theme.Dot;
            var bad = Theme.DotBad;
            string second = null;
            if (Valid)
            {
                var iv = InstalledVersion();
                if (Installed)
                    second = iv == null ? L.T("HD-Patch installiert", "HD patch installed")
                        : iv == AppInfo.Version ? L.T("HD-Patch " + iv + " installiert", "HD patch " + iv + " installed")
                        : L.T("HD-Patch " + iv + " → Update auf " + AppInfo.Version, "HD patch " + iv + " → update to " + AppInfo.Version);
            }
            string first = string.IsNullOrEmpty(dir) ? L.T("Kein Tzar-Ordner gefunden – bitte wählen", "No Tzar folder found – please choose one")
                : Valid ? L.T("Spiel gefunden", "Game found") : L.T("Kein Tzar-Ordner:", "Not a Tzar folder:");
            float x = cl;
            BladeCanvas.DrawDot(g, x, y, Valid ? ok : bad);
            using (var b = new SolidBrush(Theme.InkSoft)) g.DrawString(first, f, b, x + 13, y);
            x += 13 + g.MeasureString(first + " ", f).Width;
            float wSecond = second != null ? 13 + g.MeasureString(second, f).Width + 20 : 0;
            if (!string.IsNullOrEmpty(dir))
            {
                var rect = new RectangleF(x, y, Math.Max(20, cl + cw - wSecond - x), 18);
                using (var pb = new SolidBrush(Theme.InkFaint))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
                {
                    var used = g.MeasureString(dir, f, new SizeF(rect.Width, 18), fmt);
                    rect.Width = Math.Min(rect.Width, used.Width + 2);
                    g.DrawString(dir, f, pb, rect, fmt);
                }
                hits.Add(new Hit { R = rect, Tip = L.T("Spielordner: ", "Game folder: ") + dir });
                x = rect.Right + 20;
            }
            if (second != null)
            {
                BladeCanvas.DrawDot(g, x, y, BladeCanvas.Accent);
                var sr = new RectangleF(x + 13, y, Math.Max(20, cl + cw - x - 13), 18);
                using (var b = new SolidBrush(Theme.InkSoft))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(second, f, b, sr, fmt);
            }
        }

        void DrawProgress(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f);
            float y = H - 72 - 22;
            using (var b = new SolidBrush(Theme.InkSoft)) g.DrawString(stepText, f, b, cl, y);
            var track = new RectangleF(cl, y + 19, cw, 6);
            using (var tb = new SolidBrush(Color.FromArgb(46, 90, 55, 20))) BladeCanvas.FillRound(g, tb, track, 3);
            if (progress > 0)
            {
                var fill = new RectangleF(track.X, track.Y, Math.Max(6, track.Width * progress), track.Height);
                using (var fb = new SolidBrush(BladeCanvas.Accent)) BladeCanvas.FillRound(g, fb, fill, 3);
            }
        }

        void DrawLog(Graphics g, float cl, float cw)
        {
            var r = new RectangleF(cl, RowsTop, cw, H - FootH - RowsTop - 12);
            using (var bg = new SolidBrush(Color.FromArgb(90, 255, 250, 235))) BladeCanvas.FillRound(g, bg, r, 8);
            using (var pen = new Pen(Theme.Rule)) BladeCanvas.DrawRound(g, pen, r, 8);
            var f = Theme.Mono(8.5f);
            float lh = g.MeasureString("Ag", f).Height;
            int fit = Math.Max(1, (int)((r.Height - 16) / lh));
            List<string> lines;
            lock (logLines) lines = logLines.Count == 0 ? new List<string> { L.T("Noch nichts zu sehen.", "Nothing yet.") } : new List<string>(logLines);
            int start = Math.Max(0, lines.Count - fit);   // newest lines stay visible
            using (var b = new SolidBrush(Theme.Ink))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                for (int i = start; i < lines.Count; i++)
                    g.DrawString(lines[i], f, b, new RectangleF(r.X + 12, r.Y + 8 + (i - start) * lh, r.Width - 24, lh), fmt);
        }

        // ------------------------------------------------------------------ actions

        void SetFocus(int i) { if (focus != i) { focus = i; sounds.Play("move"); } }

        void ActivateFocus()
        {
            if (cur != 0 || mode == Mode.Busy) return;
            var t = Targets();
            if (focus < t.Count) t[focus]();
            Invalidate();
        }

        void Browse()
        {
            sounds.Play("select");
            using (var dlg = new FolderBrowserDialog { SelectedPath = dir, Description = L.T("Tzar-Spielordner wählen", "Choose the Tzar game folder") })
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    dir = dlg.SelectedPath;
            Invalidate();
        }

        void RunInstall()
        {
            if (!Valid) { sounds.Play("back"); return; }
            lastWasUpdate = Installed;
            removing = false;
            string target = dir;
            bool d = desktop, sm = startMenu;
            Run(() => Installer.Install(target, d, sm), Mode.Done);
        }

        void RunUninstall()
        {
            sounds.Play("select");
            if (MessageBox.Show(this, L.T("Tzar HD Patch entfernen und Originalzustand wiederherstellen?", "Remove the Tzar HD Patch and restore the original files?"),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            removing = true;
            string target = dir;
            Run(() => Installer.Uninstall(target), Mode.Removed);
        }

        /// <summary>Runs the installer on an STA thread and reports its steps to the blade (display only).</summary>
        void Run(Func<string> work, Mode whenDone)
        {
            mode = Mode.Busy;
            progress = 0;
            stepText = L.T("Prüfe …", "Checking …");
            lock (logLines) logLines.Clear();
            Invalidate();
            Installer.Progress = (text, f) =>
            {
                lock (logLines) logLines.Add(text);
                RunOnUi(() => { stepText = text; progress = f; Invalidate(); });
            };
            var th = new Thread(() =>
            {
                string err;
                try { err = work(); }
                catch (Exception ex) { err = ex.Message; }
                Installer.Progress = null;
                if (err == null)
                    RunOnUi(() => { mode = whenDone; focus = 0; sounds.Play("apply"); Invalidate(); });
                else
                {
                    lock (logLines) logLines.Add("!! " + err);
                    RunOnUi(() => { mode = Mode.Failed; errorText = err; focus = 0; sounds.Play("back"); Invalidate(); });
                }
            });
            th.SetApartmentState(ApartmentState.STA);
            th.IsBackground = true;
            th.Start();
        }

        void RunOnUi(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        void OpenLauncher()
        {
            var launcher = Path.Combine(dir, AppInfo.LauncherExeName);
            if (File.Exists(launcher))
            {
                sounds.Play("play");
                Thread.Sleep(300);
                Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = dir, UseShellExecute = true });
            }
            Close();
        }

        void CloseWithSound()
        {
            if (mode == Mode.Busy) return;   // never close in the middle of an install
            sounds.Play("back");
            Thread.Sleep(120);
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (mode == Mode.Busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(1, idx));
            if (idx == cur) return;
            int old = cur;
            cur = idx;
            for (int i = 0; i < 2; i++)
                if (i < cur || (i == cur && old > cur)) edgeX[i] = TargetEdge(i);
            sounds.Play("page");
            animTimer.Start();
            Invalidate();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            for (int i = 0; i < 2; i++)
            {
                float d = TargetEdge(i) - edgeX[i];
                if (Math.Abs(d) < 0.6f) edgeX[i] = TargetEdge(i);
                else { edgeX[i] += d * 0.3f; moving = true; }
            }
            if (!moving) animTimer.Stop();
            Invalidate();
        }

        void MoveFocus(int d)
        {
            if (cur != 0 || mode == Mode.Busy) return;
            int n = Targets().Count;
            int nf = Math.Max(0, Math.Min(n - 1, focus + d));
            if (nf != focus) { focus = nf; sounds.Play("move"); Invalidate(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up: MoveFocus(-1); return true;
                case Keys.Down: MoveFocus(+1); return true;
                case Keys.Left:
                case Keys.Right:
                    if (mode == Mode.Ready && focus >= 1 && focus < BigIndex) ActivateFocus();   // toggles only
                    return true;
                case Keys.Enter:
                case Keys.Space: ActivateFocus(); return true;
                case Keys.PageUp:
                case Keys.Q: SelectPage(0); return true;
                case Keys.PageDown:
                case Keys.E: SelectPage(1); return true;
                case Keys.Escape: CloseWithSound(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Hit HitAt(Point pt)
        {
            var p = new PointF(pt.X / scale, pt.Y / scale);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p)) return hits[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h != null && h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            Cursor = h != null && h.OnClick != null ? Cursors.Hand : Cursors.Default;
            string t = h != null ? h.Tip : null;
            if (t != shownTip)
            {
                shownTip = t;
                if (t == null) tip.Hide(this); else tip.Show(t, this, e.X + 12, e.Y + 22, 6000);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterToScreen();
        }

        protected override void WndProc(ref Message m)
        {
            float s = BladeDpi.HandleDpiChanged(this, ref m);
            if (s > 0)
            {
                scale = s;
                ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
                Invalidate();
                return;
            }
            base.WndProc(ref m);
        }

        void OnPadTick(object sender, EventArgs e)
        {
            var s = pads.Poll();
            if (pads.Kind != activePadKind) { activePadKind = pads.Kind; Invalidate(); }
            if (Form.ActiveForm != this) { prevButtons = s.Buttons; return; }
            ushort pressed = (ushort)(s.Buttons & ~prevButtons);
            prevButtons = s.Buttons;
            int ay = s.Has(Pads.DPadUp) || s.LY > 16000 ? -1 : (s.Has(Pads.DPadDown) || s.LY < -16000 ? 1 : 0);
            bool moveY = (ay != 0 && ay != prevAxisY) || (ay != 0 && DateTime.UtcNow >= nextRepeat);
            if (ay != prevAxisY) nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY) nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            if ((pressed & Pads.LB) != 0) SelectPage(0);
            if ((pressed & Pads.RB) != 0) SelectPage(1);
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if (moveY) MoveFocus(ay);
            if ((pressed & Pads.A) != 0) ActivateFocus();
        }

        PadKind GlyphKind() { return activePadKind; }

        // ------------------------------------------------------------------ /snapshot

        /// <summary>Test switch: renders every state (both pages) as PNG at the given scale without showing the window.</summary>
        public void SaveSnapshots(string folder, float s)
        {
            Directory.CreateDirectory(folder);
            sounds.Enabled = false;
            activePadKind = PadKind.None;
            Action<string> shot = name =>
            {
                for (int i = 0; i < 2; i++) edgeX[i] = TargetEdge(i);
                using (var bmp = new Bitmap((int)Math.Round(W * s), (int)Math.Round(H * s), PixelFormat.Format32bppArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(bmp)) { hits.Clear(); g.ScaleTransform(s, s); Render(g); }
                    bmp.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
                }
            };
            mode = Mode.Ready; focus = 0; shot("ready");
            focus = BigIndex; shot("ready-button");
            mode = Mode.Busy; lastWasUpdate = Installed; progress = 0.45f; stepText = L.T("Dateien kopieren …", "Copying files …"); shot("busy");
            mode = Mode.Done; focus = 0; shot("done");
            mode = Mode.Removed; shot("removed");
            mode = Mode.Failed; errorText = L.T("Bitte zuerst Tzar beenden.", "Please close Tzar first."); shot("failed");
            lock (logLines) { logLines.Clear(); logLines.AddRange(new[] { "Backing up original files …", "Extracting patch files …", "Creating Tzar_.exe …", "Applying settings …", "Creating shortcuts …", "Done." }); }
            cur = 1; mode = Mode.Done; shot("log");
            cur = 0;
            var keep = dir;
            dir = @"C:\Program Files (x86)\Some Other Game"; mode = Mode.Ready; focus = 0; shot("ready-invalid");
            dir = keep;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                padTimer.Stop(); padTimer.Dispose();
                animTimer.Stop(); animTimer.Dispose();
                pads.Dispose();
                sounds.Dispose();
                tip.Dispose();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
