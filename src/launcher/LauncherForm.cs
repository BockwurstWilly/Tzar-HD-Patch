using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TzarHD
{
    /// <summary>One settings line. Values live in Settings, so the Start page and the detail pages share them.</summary>
    sealed class Row
    {
        public string Label;
        public RowKind Kind;
        public Func<string> Value;
        public Func<bool> IsOn;
        public Action<int> Change;
        public Action Activate;
    }

    sealed class Page
    {
        public string Title;
        public Color C0, C1, C2;               // blade colour: centre, middle, rim
        public readonly List<Row> Rows = new List<Row>();
        public string Side;                    // "start" | "info" | null
        public Func<string> Note;              // small text above the footer
        public int Scroll;
    }

    /// <summary>
    /// Tzar HD launcher in the "blades" style (Martian Gothic HD 1.3.1 standard): every page is a curved blade, the others are
    /// stacked as silver strips with a tab at the window edges; Q/E, LB/RB or a click slide them. Everything is drawn
    /// here (no child controls), so the curves, the sliding and the scaling stay exact.
    /// </summary>
    sealed class LauncherForm : Form
    {
        // Layout (unscaled, 16:9)
        const int W = 1024, H = 576, S = 36, C = 11, TB = 11, TabTop = 80, TabBot = 400;
        const int HeadH = 72, FootH = 74, RowsTop = 92, RowH = 40, RowGap = 6, SideGap = 20, SideRows = 420;
        readonly BladeCanvas canvas = new BladeCanvas
        {
            W = W, H = H, S = S, C = C, TB = TB, TabTop = TabTop, TabBot = TabBot, HeadH = HeadH, FootH = FootH,
            Logo2b = "HD  ·  v" + AppInfo.Version,
        };

        readonly string gameDir;
        readonly Settings settings;
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<Page> pages = new List<Page>();
        readonly string uninstSetup;
        readonly Rectangle screen = Screen.PrimaryScreen.Bounds;
        Image labsLogo;
        float scale = 1f;          // window DPI / 96
        float renderScale = 1f;    // scale of the surface currently drawn on (window or /snapshot bitmap)

        int cur, focus;
        float[] edgeX;                         // animated left-edge x of the active / right-hand blades
        PadKind activePadKind = PadKind.None;
        bool snapshotMode;
        string statusMessage;
        DateTime statusUntil = DateTime.MinValue;
        ushort prevButtons;
        int prevAxisY, prevAxisX;
        DateTime nextRepeat = DateTime.MinValue;

        UpdateResult pendingUpdate;
        string updateText;
        bool updateBusy, updateChecked;

        sealed class Hit { public RectangleF R; public Action OnClick; public Action<MouseEventArgs> OnPoint; public string Tip; public bool Hand = true; }
        readonly List<Hit> hits = new List<Hit>();
        string shownTip;

        public LauncherForm(string gameDir, Settings cfg)
        {
            this.gameDir = gameDir;
            settings = cfg;
            sounds.Enabled = settings.Sounds;
            uninstSetup = Path.Combine(gameDir, @"_HDPatch\" + AppInfo.SetupExeName);
            updateText = settings.UpdateCheck ? L.T("Suche …", "Checking …") : L.T("Jetzt suchen", "Check now");

            Text = "Tzar HD Launcher";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = BladeCanvas.BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            scale = BladeDpi.WindowDpi(this) / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));

            // window icon: the HD icon the setup built from the player's game, else the embedded fallback
            var appIcon = BladeDpi.AppIcon(Path.Combine(gameDir, @"_HDPatch\" + IconArt.IconFile));
            backdrop = Game.LoadBackdrop(gameDir);
            if (appIcon != null) Icon = appIcon;
            try
            {
                var s = typeof(LauncherForm).Assembly.GetManifestResourceStream("labs.png");
                if (s != null) labsLogo = Image.FromStream(s);
            }
            catch (Exception) { }

            BuildPages();
            edgeX = new float[pages.Count];
            for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i);

            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
            Shown += (o, e) => { MaybeAutoCheckUpdate(); BeginInvoke((Action)WarmBladeCache); };
        }

        // ------------------------------------------------------------------ DPI

        /// <summary>The handle already exists (DPI query in the constructor), so centre again at the final size.</summary>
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

        // ------------------------------------------------------------------ pages

        static string OnOff(bool v) { return v ? L.T("An", "On") : L.T("Aus", "Off"); }

        static Row Toggle(string label, Func<bool> get, Action<bool> set)
        {
            return new Row { Label = label, Kind = RowKind.Toggle, IsOn = get, Value = () => OnOff(get()), Change = d => set(!get()) };
        }

        static Row Choice(string label, string[] items, Func<int> get, Action<int> set)
        {
            return new Row
            {
                Label = label, Kind = RowKind.Choice,
                Value = () => items[Math.Max(0, Math.Min(items.Length - 1, get()))],
                Change = d => set(((get() + d) % items.Length + items.Length) % items.Length),
            };
        }

        static Row Act(string label, Func<string> value, Action act)
        {
            return new Row { Label = label, Kind = RowKind.Action, Value = value, Activate = act };
        }

        Page NewPage(string title, int c0, int c1, int c2)
        {
            var p = new Page { Title = title, C0 = BladeCanvas.Rgb(c0), C1 = BladeCanvas.Rgb(c1), C2 = BladeCanvas.Rgb(c2) };
            pages.Add(p);
            return p;
        }

        static int IndexOf(string[] values, string v)
        {
            int i = Array.IndexOf(values, v);
            return i < 0 ? 0 : i;
        }

        void BuildPages()
        {
            var s = settings;
            int autoW = Settings.ResolveWidth("auto", screen.Width, screen.Height);
            string[] resVals = { "auto", "1368x768", "1232x768", "1024x768" };
            string[] resNames = { L.T("Automatisch", "Automatic") + " (" + autoW + " × 768)", "16:9 (1368 × 768)", "16:10 (1232 × 768)", "4:3 (1024 × 768)" };
            string[] dispVals = { "borderless", "fullscreen", "windowed" };
            string[] dispNames = { L.T("Randloses Vollbild", "Borderless fullscreen"), L.T("Vollbild", "Fullscreen"), L.T("Fenster", "Windowed") };
            Func<Row> resRow = () => Choice(L.T("Auflösung", "Resolution"), resNames, () => IndexOf(resVals, s.ResolutionMode), v => s.ResolutionMode = resVals[v]);
            Func<Row> dispRow = () => Choice(L.T("Anzeigemodus", "Display mode"), dispNames, () => IndexOf(dispVals, s.DisplayMode), v => s.DisplayMode = dispVals[v]);
            Func<Row> vsyncRow = () => Toggle("VSync", () => s.VSync, v => s.VSync = v);
            Func<Row> musicRow = () => Toggle(L.T("Musik (MIDI)", "Music (MIDI)"), () => s.Music, v => s.Music = v);
            Func<Row> logosRow = () => Toggle(L.T("Logo-Videos überspringen", "Skip logo videos"), () => s.SkipLogos, v => s.SkipLogos = v);

            // parchment family (the user's choice): one shade per page, Info the calmest (greyer)
            var start = NewPage("Start", 0xf3e6c4, 0xdcc597, 0xb89a62);
            start.Side = "start";
            start.Rows.Add(resRow());
            start.Rows.Add(dispRow());
            start.Rows.Add(vsyncRow());
            start.Rows.Add(musicRow());
            start.Rows.Add(logosRow());

            var gfx = NewPage(L.T("Grafik", "Graphics"), 0xf1e2bd, 0xd8bd88, 0xb39055);
            gfx.Rows.Add(resRow());
            gfx.Rows.Add(dispRow());
            string[] rendVals = { "opengl", "direct3d9", "gdi" };
            gfx.Rows.Add(Choice("Renderer", new[] { L.T("OpenGL (empfohlen)", "OpenGL (recommended)"), "Direct3D 9", "GDI" },
                () => IndexOf(rendVals, s.Renderer), v => s.Renderer = rendVals[v]));
            gfx.Rows.Add(Toggle(L.T("Seitenverhältnis beibehalten", "Keep aspect ratio"), () => s.KeepAspect, v => s.KeepAspect = v));
            gfx.Rows.Add(vsyncRow());
            int[] fpsVals = { 60, 120, 0 };
            gfx.Rows.Add(Choice(L.T("Bildrate begrenzen", "Frame limit"), new[] { "60 FPS", "120 FPS", L.T("Aus", "Off") },
                () => Math.Max(0, Array.IndexOf(fpsVals, s.MaxFps)), v => s.MaxFps = fpsVals[v]));
            string[] hudVals = { "left", "right", "bottom" };
            gfx.Rows.Add(Choice(L.T("HUD-Position", "HUD position"), new[] { L.T("Links", "Left"), L.T("Rechts (nur 4:3)", "Right (4:3 only)"), L.T("Unten (nur 4:3)", "Bottom (4:3 only)") },
                () => IndexOf(hudVals, s.HudPosition), v => s.HudPosition = hudVals[v]));
            gfx.Rows.Add(Toggle(L.T("Hardware-Mauszeiger", "Hardware cursor"), () => s.HwCursor, v => s.HwCursor = v));

            var audio = NewPage("Audio", 0xeee3c2, 0xd2c08e, 0xab965c);
            audio.Rows.Add(Toggle(L.T("Soundeffekte", "Sound effects"), () => s.Sound, v => s.Sound = v));
            audio.Rows.Add(musicRow());
            audio.Rows.Add(Toggle("EAX 3D-Audio", () => s.Eax, v => s.Eax = v));
            audio.Rows.Add(Toggle(L.T("Naturgeräusche", "Nature sounds"), () => s.NatureSounds, v => s.NatureSounds = v));
            audio.Rows.Add(Toggle(L.T("Gebäudegeräusche", "Building sounds"), () => s.BuildingSounds, v => s.BuildingSounds = v));
            audio.Rows.Add(Toggle(L.T("Einheitenstimmen", "Unit voices"), () => s.UnitSounds, v => s.UnitSounds = v));

            var game = NewPage(L.T("Spiel", "Game"), 0xf2e0c4, 0xd9b993, 0xb48c62);
            game.Rows.Add(logosRow());
            game.Rows.Add(Toggle(L.T("Intro überspringen", "Skip intro"), () => s.SkipIntro, v => s.SkipIntro = v));
            game.Rows.Add(Toggle(L.T("Tag und Nacht", "Day and night"), () => s.DayNight, v => s.DayNight = v));
            game.Rows.Add(Toggle(L.T("Wetter", "Weather"), () => s.Weather, v => s.Weather = v));
            game.Rows.Add(new Row
            {
                Label = L.T("Scrollgeschwindigkeit", "Scroll speed"), Kind = RowKind.Number,
                Value = () => s.ScrollSpeed.ToString(),
                Change = d => s.ScrollSpeed = Math.Max(1, Math.Min(5, s.ScrollSpeed + d)),
            });
            string[] langVals = { "auto", "de", "en" };
            game.Rows.Add(Choice(L.T("Sprache des Launchers", "Launcher language"), new[] { L.T("Automatisch", "Automatic"), "Deutsch", "English" },
                () => IndexOf(langVals, s.LauncherLang), v => s.LauncherLang = langVals[v]));

            var info = NewPage("Info", 0xe6e0d0, 0xc8beaa, 0x9e937c);
            info.Side = "info";
            info.Rows.Add(Toggle(L.T("Beim Start nach Updates suchen", "Check for updates at start"), () => s.UpdateCheck, v => s.UpdateCheck = v));
            info.Rows.Add(Act("Updates", () => updateText, OnUpdateAction));
            info.Rows.Add(Toggle(L.T("Menütöne", "Menu sounds"), () => s.Sounds, v => { s.Sounds = v; sounds.Enabled = v; }));
            info.Rows.Add(Act(L.T("Spielordner öffnen", "Open game folder"), () => L.T("Öffnen", "Open"), () =>
            {
                try { Process.Start(new ProcessStartInfo(gameDir) { UseShellExecute = true }); } catch (Exception) { }
            }));
            if (File.Exists(uninstSetup))
                info.Rows.Add(Act(L.T("HD-Patch entfernen", "Remove HD patch"), () => L.T("Entfernen …", "Remove …"), LaunchUninstaller));
            info.Note = () => "Tzar HD Patch v" + AppInfo.Version + L.T(" von ", " by ") + "BockwurstWilly  ·  " + L.T("Lizenz", "Licence") +
                ": PolyForm Noncommercial 1.0.0\ncnc-ddraw (FunkyFr3sh, MIT)  ·  DSOAL & OpenAL Soft (LGPL)";
        }

        // ------------------------------------------------------------------ blade layout

        float TargetEdge(int i)
        {
            int n = pages.Count;
            return i == cur ? cur * S - 3 : i > cur ? W - (n - i) * S : (i + 1) * S;
        }

        // ------------------------------------------------------------------ painting

        Bitmap backBuffer;

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            renderScale = scale;
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BladeCanvas.BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            DrawActive(g);
            for (int i = cur - 1; i >= 0; i--) DrawStrip(g, i, true);
            for (int i = cur + 1; i < pages.Count; i++) DrawStrip(g, i, false);
        }

        void DrawStrip(Graphics g, int i, bool left)
        {
            float edge = left ? (i + 1) * S : edgeX[i];
            int idx = i;
            RectangleF r;
            if (sliding && !snapshotMode && !noCache) r = DrawStripCached(g, i, left, edge);
            else r = canvas.DrawStrip(g, pages[i].Title, left, edge, i);
            hits.Add(new Hit { R = r, OnClick = () => SelectPage(idx) });
        }

        // While sliding the strips are drawn from prepared pictures too (Guide 3.2 / Martian Gothic HD 1.3.2): a strip
        // only shifts sideways with its edge, so one picture of its visible band per strip and side is enough.
        readonly Dictionary<int, Bitmap> stripCache = new Dictionary<int, Bitmap>();
        float stripScale;

        /// <summary>Quiet time: prepare one missing strip picture (all strips, both sides), so no slide starts with a hitch.</summary>
        void PrepareOneStrip()
        {
            for (int i = 0; i < pages.Count; i++)
                foreach (var left in new[] { true, false })
                    if (!stripCache.ContainsKey(i * 2 + (left ? 1 : 0))) { StripPicture(i, left); return; }
        }

        RectangleF DrawStripCached(Graphics g, int i, bool left, float edge)
        {
            float m = C + TB + 6;
            float e0 = left ? S + m : m;   // the edge inside the picture; the band starts at 0
            var bmp = StripPicture(i, left);
            int pw = bmp.Width, ph = bmp.Height;
            float x = (float)Math.Round((edge - e0) * renderScale) / renderScale;   // whole device pixels
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(bmp, new RectangleF(x, 0, pw / renderScale, H), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
            return left ? new RectangleF(i * S, 0, S + TB, H) : new RectangleF(edge - TB, 0, S + TB, H);
        }

        Bitmap StripPicture(int i, bool left)
        {
            float m = C + TB + 6, bandW = S + 2 * m;
            float e0 = left ? S + m : m;
            int pw = (int)Math.Ceiling(bandW * renderScale), ph = (int)Math.Round(H * renderScale);
            if (stripScale != renderScale)
            {
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                stripScale = renderScale;
            }
            int key = i * 2 + (left ? 1 : 0);
            Bitmap bmp;
            if (!stripCache.TryGetValue(key, out bmp))
            {
                bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                bmp.SetResolution(96, 96);
                using (var sg = Graphics.FromImage(bmp))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    sg.ScaleTransform(renderScale, renderScale);
                    canvas.DrawStrip(sg, pages[i].Title, left, e0, i);
                }
                stripCache[key] = bmp;
            }
            return bmp;
        }

        // While a blade slides its content does not change, it only moves: it is drawn once into this bitmap (at its
        // final place, real pixel size) and then just shifted (same way as the Ballance HD launcher). The neighbours'
        // pictures are prepared after 0.4 s without input, so the first frame of a slide has no hitch either; any
        // change on the pages (value, focus, status, controller, update text) drops the prepared pictures.
        bool sliding;
        readonly Dictionary<int, Bitmap> slideCache = new Dictionary<int, Bitmap>();
        float slideScale;
        DateTime lastChange = DateTime.UtcNow;

        void DropSlideCache()
        {
            lastChange = DateTime.UtcNow;
            foreach (var b in slideCache.Values) b.Dispose();
            slideCache.Clear();
        }

        /// <summary>Draws page i (focus on its first row, as after a page change) at its final place, real pixel size.</summary>
        Bitmap BuildSlideCache(int i)
        {
            int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
            int keepCur = cur, keepFocus = focus;
            var keepHits = new List<Hit>(hits);
            var bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96, 96);
            try
            {
                cur = i;
                if (i != keepCur) focus = 0;
                using (var cg = Graphics.FromImage(bmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.ScaleTransform(renderScale, renderScale);
                    DrawActiveAt(cg, TargetEdge(i));
                }
            }
            finally
            {
                cur = keepCur;
                focus = keepFocus;
                hits.Clear();
                hits.AddRange(keepHits);
            }
            return bmp;
        }

        /// <summary>Quiet time (0.4 s without changes): prepare the pictures of the pages next to the current one.</summary>
        void PrepareNeighbours()
        {
            if (noCache || sliding || snapshotMode || IsDisposed || !Visible || Form.ActiveForm != this) return;
            if ((DateTime.UtcNow - lastChange).TotalMilliseconds < 400) return;
            if (slideScale != scale) { DropSlideCache(); slideScale = scale; }
            float keep = renderScale;
            renderScale = scale;
            foreach (var i in new[] { cur + 1, cur - 1 })
            {
                if (i < 0 || i >= pages.Count || slideCache.ContainsKey(i)) continue;
                slideCache[i] = BuildSlideCache(i);
                renderScale = keep;
                return;   // one per idle call, the window stays responsive
            }
            PrepareOneStrip();
            renderScale = keep;
        }

        void DrawActive(Graphics g)
        {
            float target = TargetEdge(cur);
            if (sliding && !noCache && !snapshotMode && edgeX[cur] >= target)
            {
                int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
                if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                Bitmap cache;
                if (!slideCache.TryGetValue(cur, out cache) || cache.Width != pw || cache.Height != ph)
                    slideCache[cur] = cache = BuildSlideCache(cur);
                // whole device pixels, so the picture stays sharp while it moves
                float dx = (float)Math.Round((edgeX[cur] - target) * renderScale) / renderScale;
                // no clip path: the picture already has the blade's shape (transparent outside); only from the blade's edge
                var st = g.Save();
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                int sx = Math.Max(0, (int)Math.Floor((target - C - TB - 2) * renderScale));
                float lx = sx / renderScale;
                g.DrawImage(cache, new RectangleF(lx + dx, 0, W - lx, H), new RectangleF(sx, 0, pw - sx, ph), GraphicsUnit.Pixel);
                g.Restore(st);
                return;
            }
            DrawActiveAt(g, edgeX[cur]);
        }

        void DrawActiveAt(Graphics g, float edge)
        {
            var p = pages[cur];
            using (var shape = canvas.RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);
                DrawBladeBackground(g, cur, edge);

                float cl = edge + 3 + TB + 28;
                float cw = (W - (pages.Count - 1 - cur) * S - TB - 26) - (cur * S + TB + 28);
                bool status = !string.IsNullOrEmpty(statusMessage);
                var hints = new List<BladeHint>
                {
                    new BladeHint { Glyphs = new[] { "lb", "rb" }, Text = L.T("Seite", "Page"), Act = () => SelectPage(cur < pages.Count - 1 ? cur + 1 : 0) },
                    new BladeHint { Glyphs = new[] { "y" }, Text = L.T("Übernehmen", "Apply"), Act = SaveAndApply },
                    new BladeHint { Glyphs = new[] { "b" }, Text = L.T("Schließen", "Close"), Act = CloseWithSound },
                    new BladeHint { Glyphs = new[] { "a" }, Text = L.T("Wählen", "Select"), Act = () => ActivateFocused() },
                };
                canvas.DrawHeadAndFoot(g, edge, cl, cw, p.Title,
                    status ? statusMessage : L.T("„Schwer wiegt die Bürde der Krone.“", "“Heavy lies the burden of the crown.”"),
                    status, hints, GlyphKind(), (r, act) => hits.Add(new Hit { R = r, OnClick = act }));
                DrawRows(g, p, cl, cw);
                if (p.Side == "start") DrawStartSide(g, cl + SideRows + SideGap, cl + cw);
                if (p.Side == "info") DrawInfoSide(g, cl + SideRows + SideGap, cl + cw);
                g.Restore(saved);
            }
        }

        Page wheelPage;

        void DrawRows(Graphics g, Page p, float cl, float cw)
        {
            float listW = p.Side != null ? SideRows : cw;
            float limit = H - FootH - 12;
            if (p.Side == "start") limit = H - 84 - 16 - 12;
            float noteTop = NoteTop(g, p, cw);
            if (noteTop > 0) limit = Math.Min(limit, noteTop - 12);
            float avail = limit - RowsTop;
            int n = p.Rows.Count;
            float total = n * (RowH + RowGap) - RowGap;
            bool scroll = total > avail;
            if (!scroll) p.Scroll = 0;
            float rowW = scroll ? listW - 12 : listW;

            wheelPage = null;
            if (!scroll)
            {
                for (int i = 0; i < n; i++)
                {
                    var r = new RectangleF(cl, RowsTop + i * (RowH + RowGap), rowW, RowH);
                    var pill = DrawRow(g, p, i, r);
                    AddRowHits(p, i, r, pill);
                }
            }
            else
            {
                const int M = 26;   // keep the focused row out of the fade zone
                float fTop = focus * (RowH + RowGap), fBot = fTop + RowH;
                if (fTop - M < p.Scroll) p.Scroll = (int)Math.Max(0, fTop - M);
                if (fBot + M > p.Scroll + avail) p.Scroll = (int)(fBot + M - avail);
                p.Scroll = (int)Math.Max(0, Math.Min(total - avail, p.Scroll));

                int pad = 4;
                var pills = new RectangleF[n];
                float rs = renderScale;
                float bw = rowW + pad * 2, bh = avail + pad * 2;
                using (var bmp = new Bitmap((int)Math.Ceiling(bw * rs), (int)Math.Ceiling(bh * rs), PixelFormat.Format32bppPArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var bg = Graphics.FromImage(bmp))
                    {
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        bg.ScaleTransform(rs, rs);
                        bg.TranslateTransform(pad, pad - p.Scroll);
                        for (int i = 0; i < n; i++)
                            pills[i] = DrawRow(bg, p, i, new RectangleF(0, i * (RowH + RowGap), rowW, RowH));
                    }
                    BladeCanvas.FadeEdges(bmp, rs, pad, p.Scroll > 1, p.Scroll + avail < total - 1);
                    g.DrawImage(bmp, new RectangleF(cl - pad, RowsTop - pad, bw, bh));
                }
                for (int i = 0; i < n; i++)
                {
                    float y = RowsTop + i * (RowH + RowGap) - p.Scroll;
                    float top = Math.Max(RowsTop, y), bot = Math.Min(y + RowH, RowsTop + avail);
                    if (bot - top < 4) continue;
                    var pill = pills[i];
                    pill.Offset(cl, RowsTop - p.Scroll);
                    AddRowHits(p, i, new RectangleF(cl, top, rowW, bot - top), pill);
                }
                float tx = cl + listW - 6;
                using (var track = new SolidBrush(Color.FromArgb(46, 90, 55, 20)))
                using (var thumb = new SolidBrush(Color.FromArgb(150, 110, 70, 25)))
                {
                    BladeCanvas.FillRound(g, track, new RectangleF(tx, RowsTop, 6, avail), 3);
                    float th = Math.Max(30, avail * avail / total);
                    float ty = RowsTop + (avail - th) * p.Scroll / (total - avail);
                    BladeCanvas.FillRound(g, thumb, new RectangleF(tx, ty, 6, th), 3);
                }
                wheelPage = p;
            }

            if (noteTop > 0)
            {
                using (var line = new Pen(Theme.Rule))
                    g.DrawLine(line, cl, noteTop, cl + cw, noteTop);
                using (var nb = new SolidBrush(Theme.InkSoft))
                    g.DrawString(p.Note(), Theme.Display(9f), nb, new RectangleF(cl, noteTop + 7, cw, H - FootH - noteTop));
            }

            if (p.Side == "start") DrawStatusLine(g, cl, cw);
        }

        float NoteTop(Graphics g, Page p, float cw)
        {
            if (p.Note == null) return 0;
            var text = p.Note();
            if (string.IsNullOrEmpty(text)) return 0;
            var sz = g.MeasureString(text, Theme.Display(9f), (int)cw);
            return H - FootH - 14 - sz.Height - 8;
        }

        RectangleF DrawRow(Graphics g, Page p, int i, RectangleF r)
        {
            var row = p.Rows[i];
            return BladeCanvas.DrawRow(g, r, row.Label, row.Value != null ? row.Value() : "", row.Kind,
                row.Kind == RowKind.Toggle && row.IsOn(), i == focus);
        }

        /// <summary>Click on a row: focus it and act; on the left half of a value pill step back instead.</summary>
        void AddRowHits(Page p, int i, RectangleF r, RectangleF pill)
        {
            int idx = i;
            var row = p.Rows[idx];
            hits.Add(new Hit
            {
                R = r,
                Hand = row.Kind != RowKind.Info,
                OnPoint = ev =>
                {
                    if (focus != idx) { focus = idx; sounds.Play("move"); }
                    float px = ev.X / scale, py = ev.Y / scale;
                    bool stepper = row.Kind == RowKind.Choice || row.Kind == RowKind.Number;
                    if (stepper && pill.Contains(px, py) && px < pill.Left + pill.Width / 2) ChangeFocused(-1);
                    else if (row.Kind != RowKind.Info) ActivateFocused();
                    Invalidate();
                },
            });
        }

        /// <summary>Quiet status line on Start: game folder (middle-shortened, tooltip) · monitor → game resolution · version.</summary>
        void DrawStatusLine(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f);
            float y = H - 84 - 16;
            var dim = Theme.InkSoft;
            var dot = Theme.Dot;

            int w = Settings.ResolveWidth(settings.ResolutionMode, screen.Width, screen.Height);
            string mon = L.T("Bildschirm ", "Monitor ") + screen.Width + " × " + screen.Height + " → " + w + " × 768";
            string ver = pendingUpdate != null ? L.T("Update ", "Update ") + pendingUpdate.LatestVersion + L.T(" verfügbar", " available")
                : updateChecked ? L.T("Version aktuell", "Up to date") : "v" + AppInfo.Version;
            string found = L.T("Spiel gefunden", "Game found");

            float wFound = g.MeasureString(found + " ", f).Width;
            float wMon = 13 + g.MeasureString(mon, f).Width;
            float wVer = 13 + g.MeasureString(ver, f).Width;
            float gap = 22;
            float pathW = cw - (13 + wFound) - wMon - wVer - gap * 2;

            float x = cl;
            BladeCanvas.DrawDot(g, x, y, dot);
            using (var b = new SolidBrush(dim)) g.DrawString(found, f, b, x + 13, y);
            x += 13 + wFound;
            var rect = new RectangleF(x, y, Math.Max(20, pathW), 18);
            using (var pb = new SolidBrush(Theme.InkFaint))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
            {
                var used = g.MeasureString(gameDir, f, new SizeF(rect.Width, 18), fmt);
                rect.Width = Math.Min(rect.Width, used.Width + 2);
                g.DrawString(gameDir, f, pb, rect, fmt);
            }
            hits.Add(new Hit { R = rect, Hand = false, Tip = L.T("Spielordner: ", "Game folder: ") + gameDir });
            x += rect.Width + gap;

            BladeCanvas.DrawDot(g, x, y, dot);
            using (var b = new SolidBrush(dim)) g.DrawString(mon, f, b, x + 13, y);
            x += wMon + gap;
            BladeCanvas.DrawDot(g, x, y, pendingUpdate != null ? BladeCanvas.Accent : dot);
            using (var b = new SolidBrush(pendingUpdate != null ? Theme.Warn : dim)) g.DrawString(ver, f, b, x + 13, y);
            if (pendingUpdate != null)
                hits.Add(new Hit { R = new RectangleF(x, y - 2, wVer, 20), OnClick = () => SelectPage(pages.Count - 1) });
        }

        void DrawStartSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 52);
            BladeCanvas.DrawBigButton(g, r, "start", L.T("SPIELEN", "PLAY"), GlyphKind());
            hits.Add(new Hit { R = r, OnClick = PlayNow });
            // the drawn crown as a calm emblem under the button
            float cwid = 132, chei = 110, cy = r.Bottom + 26;
            using (var glow = new GraphicsPath())
            {
                glow.AddEllipse(new RectangleF(x + (right - x - 240) / 2, cy - 30, 240, chei + 60));
                using (var pg = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(28, 140, 30, 20), SurroundColors = new[] { Color.FromArgb(0, 140, 30, 20) } })
                    g.FillPath(pg, glow);
            }
            CrownArt.Draw(g, new RectangleF(x + (right - x - cwid) / 2, cy, cwid, chei));
        }

        void DrawInfoSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 66);
            BladeCanvas.DrawGlass(g, r, 10);
            var logo = new RectangleF(r.Left + 9, r.Top + 9, 48, 48);
            if (labsLogo != null)
            {
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(logo);
                    var st = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(labsLogo, logo);
                    g.Restore(st);
                }
            }
            var tr = new RectangleF(logo.Right + 8, r.Top + 13, r.Right - logo.Right - 16, 20);
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                using (var b = new SolidBrush(Theme.Ink)) g.DrawString("BockwurstWilly Labs", Theme.Display(10.5f), b, tr, fmt);
                using (var b = new SolidBrush(Theme.Warn)) g.DrawString("bockwurstwilly.github.io", Theme.Display(9f), b,
                    new RectangleF(tr.X, tr.Y + 21, tr.Width, 18), fmt);
            }
            hits.Add(new Hit { R = r, OnClick = () => OpenUrl("https://bockwurstwilly.github.io/"), Tip = "https://bockwurstwilly.github.io/" });
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(pages.Count - 1, idx));
            if (idx == cur) return;
            int old = cur;
            Bitmap leaving;
            if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }   // its focus row is reset
            cur = idx;
            focus = 0;
            for (int i = 0; i < pages.Count; i++)
            {
                if (i < cur) edgeX[i] = TargetEdge(i);
                else if (i == cur && old > cur) edgeX[i] = TargetEdge(i);
            }
            sounds.Play("page");
            lastChange = DateTime.UtcNow;
            if (snapshotMode) { for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i); }
            else { sliding = true; animTimer.Start(); }
            Invalidate();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            for (int i = 0; i < pages.Count; i++)
            {
                float t = TargetEdge(i);
                float d = t - edgeX[i];
                if (Math.Abs(d) < 0.6f) edgeX[i] = t;
                else { edgeX[i] += d * 0.3f; moving = true; }
            }
            if (!moving) { animTimer.Stop(); sliding = false; }
            Invalidate();
        }

        void MoveFocus(int d)
        {
            int n = pages[cur].Rows.Count;
            if (n == 0) return;
            int nf = Math.Max(0, Math.Min(n - 1, focus + d));
            if (nf != focus) { focus = nf; sounds.Play("move"); Invalidate(); }
        }

        void ChangeFocused(int d)
        {
            DropSlideCache();
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Change == null) return;
            row.Change(d);
            sounds.Play(row.Kind == RowKind.Toggle ? "toggle" : "value");
            Invalidate();
        }

        void ActivateFocused()
        {
            DropSlideCache();
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Activate != null) { sounds.Play("select"); row.Activate(); }
            else ChangeFocused(+1);
            Invalidate();
        }

        void CloseWithSound()
        {
            sounds.Play("back");
            Thread.Sleep(120);
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            lastChange = DateTime.UtcNow;
            switch (keyData)
            {
                case Keys.Up: MoveFocus(-1); return true;
                case Keys.Down: MoveFocus(+1); return true;
                case Keys.Left: ChangeFocused(-1); return true;
                case Keys.Right: ChangeFocused(+1); return true;
                case Keys.Enter:
                case Keys.Space: ActivateFocused(); return true;
                case Keys.PageUp:
                case Keys.Q: SelectPage(cur - 1); return true;
                case Keys.PageDown:
                case Keys.E: SelectPage(cur + 1); return true;
                case Keys.F5: SaveAndApply(); return true;
                case Keys.P: PlayNow(); return true;
                case Keys.Escape: CloseWithSound(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Hit HitAt(Point pt)
        {
            var p = new PointF(pt.X / scale, pt.Y / scale);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p) && (hits[i].OnClick != null || hits[i].OnPoint != null || hits[i].Tip != null))
                    return hits[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h == null) return;
            if (h.OnPoint != null) h.OnPoint(e);
            else if (h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            Cursor = h != null && h.Hand && (h.OnClick != null || h.OnPoint != null) ? Cursors.Hand : Cursors.Default;
            string t = h != null ? h.Tip : null;
            if (t != shownTip)
            {
                shownTip = t;
                if (t == null) tip.Hide(this);
                else tip.Show(t, this, e.X + 12, e.Y + 22, 6000);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (wheelPage == null || wheelPage != pages[cur]) return;
            MoveFocus(e.Delta > 0 ? -1 : 1);
        }

        // ------------------------------------------------------------------ controller

        void OnPadTick(object sender, EventArgs e)
        {
            if (statusMessage != null && DateTime.UtcNow >= statusUntil)
            {
                statusMessage = null;
                DropSlideCache();
                Invalidate();
            }

            var s = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
                DropSlideCache();
                Invalidate();
            }
            if (Form.ActiveForm != this)
            {
                prevButtons = s.Buttons;
                return;
            }

            ushort pressed = (ushort)(s.Buttons & ~prevButtons);
            prevButtons = s.Buttons;

            int ay = s.Has(Pads.DPadUp) || s.LY > 16000 ? -1 : (s.Has(Pads.DPadDown) || s.LY < -16000 ? 1 : 0);
            int ax = s.Has(Pads.DPadLeft) || s.LX < -16000 ? -1 : (s.Has(Pads.DPadRight) || s.LX > 16000 ? 1 : 0);
            bool moveY = (ay != 0 && ay != prevAxisY) || (ay != 0 && DateTime.UtcNow >= nextRepeat);
            bool moveX = (ax != 0 && ax != prevAxisX) || (ax != 0 && DateTime.UtcNow >= nextRepeat);
            if (ay != prevAxisY || ax != prevAxisX) nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY || moveX) nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            prevAxisX = ax;

            if ((pressed & Pads.LB) != 0) SelectPage(cur - 1);
            if ((pressed & Pads.RB) != 0) SelectPage(cur + 1);
            if ((pressed & Pads.Y) != 0) SaveAndApply();
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if ((pressed & Pads.Start) != 0) { PlayNow(); return; }
            if (moveY) MoveFocus(ay);
            if (moveX) ChangeFocused(ax);
            if ((pressed & Pads.A) != 0) ActivateFocused();
            if (pressed != 0 || moveX || moveY) lastChange = DateTime.UtcNow;
            PrepareNeighbours();
        }

        /// <summary>Tzar is played with mouse and keyboard: keyboard keys unless a controller is connected.</summary>
        /// <summary>Tzar is played with mouse and keyboard: keyboard keys unless a controller is connected.</summary>
        PadKind GlyphKind() { return activePadKind; }

        // ------------------------------------------------------------------ blade background (cached)

        Bitmap backdrop;
        Bitmap[] bladeCache;
        bool noCache = Environment.GetEnvironmentVariable("TZARHD_NOCACHE") == "1";   // /bench: old way (full render per frame)
        float bladeCacheScale;

        /// <summary>
        /// Gradient, rings and the faint game picture of a page do not change while the blades slide, only their
        /// position. Drawing them every animation frame (path gradient, 13 ring paths, a colour-matrix image at
        /// 200 %) made the sliding stutter, so each page's background is rendered once per scale into a bitmap at
        /// screen resolution and only blitted at the current edge.
        /// </summary>
        /// <summary>Renders every page's background once right after the window appears, so no slide waits for it.</summary>
        void WarmBladeCache()
        {
            if (noCache) return;
            renderScale = scale;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
                for (int i = 0; i < pages.Count; i++) DrawBladeBackground(g, i, W);
        }

        void DrawBladeBackground(Graphics g, int i, float edge)
        {
            if (noCache)   // test switch for /bench: the old, uncached drawing
            {
                var p0 = pages[i];
                canvas.FillBlade(g, edge, p0.C0, p0.C1, p0.C2, 340, 620, 420);
                DrawBackdrop(g, edge);
                return;
            }
            float rs = renderScale;
            if (bladeCache == null || bladeCache.Length != pages.Count || bladeCacheScale != rs)
            {
                if (bladeCache != null) foreach (var b in bladeCache) if (b != null) b.Dispose();
                bladeCache = new Bitmap[pages.Count];
                bladeCacheScale = rs;
            }
            const float pad = C + TB + 4;
            float bw = W + pad;
            if (bladeCache[i] == null)
            {
                var bmp = new Bitmap((int)Math.Ceiling(bw * rs), (int)Math.Ceiling(H * rs), PixelFormat.Format32bppPArgb);
                bmp.SetResolution(96, 96);
                using (var bg = Graphics.FromImage(bmp))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.ScaleTransform(rs, rs);
                    bg.TranslateTransform(pad, 0);
                    var p = pages[i];
                    canvas.FillBlade(bg, 0, p.C0, p.C1, p.C2, 340, 620, 420);
                    DrawBackdrop(bg, 0);
                }
                bladeCache[i] = bmp;
            }
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            // whole device pixels, so the cached picture is copied 1:1
            float x = (float)Math.Round((edge - pad) * rs) / rs;
            g.DrawImage(bladeCache[i], new RectangleF(x, 0, bladeCache[i].Width / rs, bladeCache[i].Height / rs));
            g.Restore(st);
        }

        /// <summary>
        /// A picture from the player's own installation (the open chronicle of the credits screen), desaturated and
        /// very faint, lies behind the rows like a watermark. Nothing of the game is part of the launcher itself.
        /// </summary>
        void DrawBackdrop(Graphics g, float edge)
        {
            if (backdrop == null) return;
            // cover the whole blade (no visible picture edge); the picture keeps its aspect and is centred
            float w = Math.Max(W - edge + 2 * C, H * backdrop.Width / (float)backdrop.Height);
            float h = w * backdrop.Height / backdrop.Width;
            var r = new RectangleF(edge - C, (H - h) / 2f, w, h);
            using (var ia = new ImageAttributes())
            {
                const float a = 0.16f;   // faint
                var cm = new ColorMatrix(new[]
                {
                    new[] { 0.30f * 0.62f, 0.30f * 0.46f, 0.30f * 0.28f, 0, 0 },
                    new[] { 0.59f * 0.62f, 0.59f * 0.46f, 0.59f * 0.28f, 0, 0 },
                    new[] { 0.11f * 0.62f, 0.11f * 0.46f, 0.11f * 0.28f, 0, 0 },
                    new[] { 0f, 0, 0, a, 0 },
                    new[] { 0f, 0, 0, 0, 1 },
                });
                ia.SetColorMatrix(cm);   // grey, then a brown ink tint via the colour of the parchment below
                var st = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(backdrop, new Rectangle((int)r.X, (int)r.Y, (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height)),
                    0, 0, backdrop.Width, backdrop.Height, GraphicsUnit.Pixel, ia);
                g.Restore(st);
            }
        }

        // ------------------------------------------------------------------ actions

        void ShowStatus(string msg)
        {
            DropSlideCache();
            statusMessage = msg;
            statusUntil = DateTime.UtcNow.AddSeconds(4);
            Invalidate();
        }

        void Apply()
        {
            settings.ApplyToGame(gameDir, screen.Width, screen.Height);
        }

        void SaveAndApply()
        {
            try
            {
                Apply();
                sounds.Play("apply");
                ShowStatus(L.T("Einstellungen gespeichert.", "Settings saved."));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int dwProcessId);

        public void PlayNow()
        {
            string exe = Path.Combine(gameDir, "Tzar_.exe");
            if (!File.Exists(exe)) exe = Path.Combine(gameDir, "Tzar.exe");
            if (!File.Exists(exe))
            {
                MessageBox.Show(this, L.T("Tzar.exe nicht gefunden.", "Tzar.exe not found."), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try
            {
                Apply();
                sounds.Play("play");
                Thread.Sleep(350);
                Hide();
                var proc = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = gameDir, UseShellExecute = true });
                if (proc != null) AllowSetForegroundWindow(proc.Id);
                Close();
            }
            catch (Exception ex)
            {
                Show();
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void LaunchUninstaller()
        {
            if (!File.Exists(uninstSetup))
            {
                MessageBox.Show(this, L.T("Deinstallationsprogramm nicht gefunden.", "Uninstaller not found."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo(uninstSetup, "/uninstall /dir=\"" + gameDir + "\"") { UseShellExecute = true });
            Close();
        }

        /// <summary>Looks for updates each time the launcher starts (if enabled), never in /play or /snapshot.</summary>
        void MaybeAutoCheckUpdate()
        {
            if (!settings.UpdateCheck || snapshotMode) return;
            CheckUpdatesAsync(true);
        }

        void OnUpdateAction()
        {
            if (updateBusy) return;
            if (pendingUpdate != null)
            {
                if (Process.GetProcessesByName("Tzar").Length > 0 || Process.GetProcessesByName("Tzar_").Length > 0)
                {
                    MessageBox.Show(this, L.T("Bitte zuerst das Spiel beenden.", "Please close the game first."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (MessageBox.Show(this, L.T("Update " + pendingUpdate.LatestVersion + " jetzt herunterladen und installieren?",
                        "Download and install update " + pendingUpdate.LatestVersion + " now?"), Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var info = pendingUpdate;
                updateBusy = true;
                DropSlideCache();
                updateText = L.T("Lädt …", "Downloading …");
                Invalidate();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string err;
                    try { err = Updater.DownloadAndLaunchSetup(info, gameDir); }
                    catch (Exception ex) { err = ex.Message; }
                    RunOnUi(() =>
                    {
                        if (err == null) { Close(); return; }
                        DropSlideCache();
                        updateBusy = false;
                        updateText = L.T("Fehlgeschlagen", "Failed");
                        Invalidate();
                        MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                });
                return;
            }
            CheckUpdatesAsync(false);
        }

        void RunOnUi(Action a)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(a);
            }
            catch (InvalidOperationException) { }
        }

        void CheckUpdatesAsync(bool silent)
        {
            updateBusy = true;
            DropSlideCache();
            updateText = L.T("Suche …", "Checking …");
            Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = Updater.Check();
                RunOnUi(() =>
                {
                    DropSlideCache();
                    updateBusy = false;
                    if (!string.IsNullOrEmpty(res.Error))
                    {
                        updateText = silent ? L.T("Jetzt suchen", "Check now") : L.T("Keine Verbindung", "No connection");
                    }
                    else
                    {
                        updateChecked = true;
                        if (res.Available)
                        {
                            pendingUpdate = res;
                            updateText = L.T("v" + res.LatestVersion + " installieren", "Install v" + res.LatestVersion);
                            ShowStatus(L.T("Update " + res.LatestVersion + " verfügbar – siehe Info", "Update " + res.LatestVersion + " available – see Info"));
                        }
                        else updateText = L.T("Aktuell (v", "Up to date (v") + AppInfo.Version + ")";
                    }
                    Invalidate();
                });
            });
        }

        // ------------------------------------------------------------------ /bench (test switch)

        /// <summary>
        /// Slides through every page like LB/RB and back, renders each animation frame off screen at the given scale (as
        /// the window would) and returns the time per frame (same measurement as the Ballance HD launcher).
        /// </summary>
        public string Bench(float s, bool oldWay)
        {
            noCache = oldWay;
            renderScale = s;
            sounds.Enabled = false;
            padTimer.Stop();
            var times = new List<double>();
            var sw = new Stopwatch();
            using (var bmp = new Bitmap((int)Math.Round(W * s), (int)Math.Round(H * s), PixelFormat.Format32bppPArgb))
            {
                bmp.SetResolution(96, 96);
                var order = new List<int>();
                for (int k = 1; k < pages.Count; k++) order.Add(k);
                for (int k = pages.Count - 2; k >= 0; k--) order.Add(k);
                foreach (var target in order)
                {
                    int old = cur;
                    OnIdleForBench(old);
                    cur = target;
                    focus = 0;
                    for (int i = 0; i < pages.Count; i++)
                        if (i < cur || (i == cur && old > cur)) edgeX[i] = TargetEdge(i);
                    sliding = true;
                    for (int frame = 0; frame < 60; frame++)
                    {
                        bool moving = false;
                        for (int i = 0; i < pages.Count; i++)
                        {
                            float d = TargetEdge(i) - edgeX[i];
                            if (Math.Abs(d) < 0.6f) edgeX[i] = TargetEdge(i); else { edgeX[i] += d * 0.3f; moving = true; }
                        }
                        sw.Restart();
                        using (var g = Graphics.FromImage(bmp)) { hits.Clear(); g.ScaleTransform(s, s); Render(g); }
                        sw.Stop();
                        times.Add(sw.Elapsed.TotalMilliseconds);
                        if (!moving) { sliding = false; break; }
                    }
                }
            }
            times.Sort();
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "scale {0}, {5}: {1} frames, median {2:0.0} ms, 90 % {3:0.0} ms, max {4:0.0} ms (timer 15 ms)",
                s, times.Count, times[times.Count / 2], times[times.Count * 9 / 10], times[times.Count - 1], oldWay ? "old way (full render)" : "prepared pictures");
        }

        void OnIdleForBench(int around)
        {
            // what the idle handler does while the user looks at a page (not timed: it happens between slides)
            if (noCache) return;
            if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
            foreach (var i in new[] { around + 1, around - 1 })
                if (i >= 0 && i < pages.Count && !slideCache.ContainsKey(i)) slideCache[i] = BuildSlideCache(i);
            for (int k = 0; k < pages.Count * 2; k++) PrepareOneStrip();
        }

        // ------------------------------------------------------------------ /snapshot

        /// <summary>Scale for /snapshot (1 = 100 %, 2 = 200 %); set by /scale=.</summary>
        public float SnapshotScale = 1f;

        /// <summary>Renders every page as PNG (window content only, no Windows frame), second row focused.</summary>
        public void Snapshot(string folder)
        {
            renderScale = SnapshotScale;
            Directory.CreateDirectory(folder);
            snapshotMode = true;
            sounds.Enabled = false;
            activePadKind = PadKind.None;
            updateChecked = true;
            updateText = L.T("Aktuell (v", "Up to date (v") + AppInfo.Version + ")";
            // the uninstall row only exists when installed; show it in the pictures anyway
            if (!File.Exists(uninstSetup))
                pages[pages.Count - 1].Rows.Add(Act(L.T("HD-Patch entfernen", "Remove HD patch"), () => L.T("Entfernen …", "Remove …"), LaunchUninstaller));
            string[] names = { "start", "graphics", "audio", "game", "info" };
            for (int i = 0; i < pages.Count; i++)
            {
                cur = i;
                for (int k = 0; k < pages.Count; k++) edgeX[k] = TargetEdge(k);
                focus = pages[i].Rows.Count > 1 ? 1 : 0;
                using (var bmp = new Bitmap((int)Math.Round(W * renderScale), (int)Math.Round(H * renderScale), PixelFormat.Format32bppArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        hits.Clear();
                        g.ScaleTransform(renderScale, renderScale);
                        Render(g);
                    }
                    bmp.Save(Path.Combine(folder, (i < names.Length ? names[i] : "page" + i) + ".png"), ImageFormat.Png);
                }
            }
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
                if (labsLogo != null) labsLogo.Dispose();
                if (backdrop != null) backdrop.Dispose();
                if (bladeCache != null) foreach (var b in bladeCache) if (b != null) b.Dispose();
                DropSlideCache();
                foreach (var b in stripCache.Values) b.Dispose();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
