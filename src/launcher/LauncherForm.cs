using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TzarHD
{
    public class LauncherForm : Form
    {
        private readonly string _gameDir;
        private readonly Settings _cfg;
        private readonly List<Panel> _pages = new List<Panel>();
        private readonly List<RetroButton> _navBtns = new List<RetroButton>();
        private readonly List<List<RowPanel>> _pageRows = new List<List<RowPanel>>();
        private int _activePage = 0;

        // Graphics controls
        private RetroCombo _cmbRes, _cmbDisp, _cmbRend, _cmbFps, _cmbHud;
        private RetroToggle _togAspect, _togVsync, _togHwCursor;
        private Label _lblMonitor;

        // Audio controls
        private RetroToggle _togSound, _togEax, _togMusic, _togNature, _togBuilding, _togUnit;

        // Game controls
        private RetroToggle _togSkipLogos, _togSkipIntro, _togDayNight, _togWeather;
        private RetroSlider _sldScroll;
        private Label _lblScrollVal;
        private RetroCombo _cmbLang;

        // Info / Update controls
        private RetroToggle _togUpdAuto;
        private Label _lblUpdStatus;
        private RetroButton _btnUpdInstall;
        private UpdateResult _pendingUpdate;

        // Footer
        private Label _lblStatus;
        private System.Windows.Forms.Timer _statusTimer;

        public LauncherForm(string gameDir, Settings cfg)
        {
            _gameDir = gameDir;
            _cfg = cfg;

            Text = "Tzar HD Launcher";
            ClientSize = new Size(880, 680);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Ui(9.5f);
            KeyPreview = true;

            try
            {
                string gogIco = Path.Combine(gameDir, "goggame-1207659252.ico");
                string exe = Path.Combine(gameDir, "Tzar.exe");
                if (File.Exists(gogIco)) Icon = new Icon(gogIco);
                else if (File.Exists(exe)) Icon = Icon.ExtractAssociatedIcon(exe);
            }
            catch { }

            BuildUi();
            LoadIntoUi();
            SwitchPage(0);
            Theme.ScaleToDpi(this);

            _statusTimer = new System.Windows.Forms.Timer { Interval = 4000 };
            _statusTimer.Tick += delegate { _statusTimer.Stop(); _lblStatus.Text = ""; };
        }

        private void BuildUi()
        {
            // 1. Top Banner (150 px)
            var banner = new Banner(_gameDir);
            Controls.Add(banner);

            // 2. Bottom Footer (58 px)
            var footer = new Panel { Left = 0, Top = 622, Width = 880, Height = 58, BackColor = Theme.BgFooter };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new Pen(Color.FromArgb(0x75, 0x5B, 0x26), 2f))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            var lblCred = new Label
            {
                Left = 18, Top = 30, Width = 360, Height = 20,
                ForeColor = Theme.TextMuted, Font = Theme.Ui(8.5f),
                Text = "Made by BockwurstWilly"
            };
            footer.Controls.Add(lblCred);

            _lblStatus = new Label
            {
                Left = 18, Top = 8, Width = 470, Height = 20,
                ForeColor = Theme.BrassBright, Font = Theme.Ui(8.5f, FontStyle.Bold),
                Text = ""
            };
            _lblStatus.Click += delegate
            {
                if (_pendingUpdate != null) SwitchPage(3);
            };
            footer.Controls.Add(_lblStatus);

            var btnClose = new RetroButton { Left = 508, Top = 12, Width = 104, Height = 34, Text = L.T("Schließen", "Close") };
            btnClose.Click += delegate { Close(); };
            footer.Controls.Add(btnClose);

            var btnApply = new RetroButton { Left = 622, Top = 12, Width = 114, Height = 34, Text = L.T("Übernehmen", "Apply") };
            btnApply.Click += delegate
            {
                SaveAndApply();
                ShowStatus(L.T("Einstellungen gespeichert.", "Settings saved."));
            };
            footer.Controls.Add(btnApply);

            var btnPlay = new RetroButton { Left = 746, Top = 12, Width = 116, Height = 34, Text = L.T("SPIELEN", "PLAY"), IsPrimary = true };
            btnPlay.Click += delegate
            {
                SaveAndApply();
                LaunchGame();
            };
            footer.Controls.Add(btnPlay);

            // 3. Left Navigation (180 px, y=150..622)
            var nav = new Panel { Left = 0, Top = 150, Width = 180, Height = 472, BackColor = Theme.BgNav };
            nav.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new Pen(Color.FromArgb(0x2B, 0x3C, 0x59)))
                    e.Graphics.DrawLine(p, nav.Width - 1, 0, nav.Width - 1, nav.Height);
            };
            Controls.Add(nav);

            string[] navNames = {
                L.T("Grafik", "Graphics"),
                "Audio",
                L.T("Spiel", "Game"),
                "Info"
            };
            for (int i = 0; i < navNames.Length; i++)
            {
                int idx = i;
                var b = new RetroButton
                {
                    Left = 12, Top = 16 + i * 44, Width = 156, Height = 38,
                    Text = navNames[i], IsNav = true
                };
                b.Click += delegate { SwitchPage(idx); };
                nav.Controls.Add(b);
                _navBtns.Add(b);
            }

            var lblMotto = new Label
            {
                Left = 14, Top = 398, Width = 152, Height = 64,
                ForeColor = Theme.TextMuted,
                Font = Theme.Display(8.5f, FontStyle.Italic),
                Text = L.T("„Die Bürde der Krone liegt schwer auf dem Haupt.“", "“Heavy lies the burden of the crown.”")
            };
            nav.Controls.Add(lblMotto);

            // 4. Content Area (x=180..880, y=150..622)
            BuildGraphicsPage();
            BuildAudioPage();
            BuildGamePage();
            BuildInfoPage();
        }

        private Panel CreatePage(string title, out int y)
        {
            var p = new Panel { Left = 180, Top = 150, Width = 700, Height = 472, BackColor = Theme.BgWindow, Visible = false };
            Controls.Add(p);
            _pages.Add(p);
            _pageRows.Add(new List<RowPanel>());

            var hdr = new Label
            {
                Left = 18, Top = 14, Width = 660, Height = 30,
                Font = Theme.Display(16f, FontStyle.Regular),
                ForeColor = Theme.BrassBright,
                Text = title
            };
            p.Controls.Add(hdr);
            p.Controls.Add(Theme.Rule(18, 48, 664));
            y = 60;
            return p;
        }

        private RowPanel AddRow(Panel page, int pageIdx, ref int y, string label, Control ctrl)
        {
            var row = new RowPanel { Left = 14, Top = y, Width = 672, Height = 38 };
            var lbl = new Label
            {
                Left = 14, Top = 9, Width = 280, Height = 20,
                ForeColor = Theme.TextPrimary, BackColor = Color.Transparent,
                Font = Theme.Ui(9.5f), Text = label, UseMnemonic = false
            };
            row.Controls.Add(lbl);

            ctrl.Left = 300;
            ctrl.Top = (38 - ctrl.Height) / 2;
            row.Controls.Add(ctrl);

            EventHandler onEnter = delegate { HighlightRow(pageIdx, row); };
            row.MouseEnter += onEnter;
            lbl.MouseEnter += onEnter;
            ctrl.MouseEnter += onEnter;
            ctrl.GotFocus += onEnter;

            page.Controls.Add(row);
            _pageRows[pageIdx].Add(row);
            y += 40;
            return row;
        }

        private void HighlightRow(int pageIdx, RowPanel target)
        {
            foreach (var r in _pageRows[pageIdx])
                r.IsHighlighted = (r == target);
        }

        private void BuildGraphicsPage()
        {
            int y;
            var p = CreatePage(L.T("Grafik", "Graphics"), out y);

            _cmbRes = new RetroCombo { Width = 310 };
            _cmbRes.Items.Add(L.T("Automatisch (Monitor)", "Automatic (Monitor)"));
            _cmbRes.Items.Add(L.T("16:9 Breitbild (1368 × 768)", "16:9 Widescreen (1368 × 768)"));
            _cmbRes.Items.Add(L.T("16:10 Breitbild (1232 × 768)", "16:10 Widescreen (1232 × 768)"));
            _cmbRes.Items.Add(L.T("4:3 Klassisch (1024 × 768)", "4:3 Classic (1024 × 768)"));
            _cmbRes.SelectedIndexChanged += delegate { UpdateMonitorLabel(); };
            AddRow(p, 0, ref y, L.T("Auflösung & Format", "Resolution & Aspect"), _cmbRes);

            _cmbDisp = new RetroCombo { Width = 310 };
            _cmbDisp.Items.Add(L.T("Randloses Vollbild", "Borderless Fullscreen"));
            _cmbDisp.Items.Add(L.T("Vollbild", "Fullscreen"));
            _cmbDisp.Items.Add(L.T("Fenster", "Windowed"));
            AddRow(p, 0, ref y, L.T("Anzeigemodus", "Display Mode"), _cmbDisp);

            _cmbRend = new RetroCombo { Width = 310 };
            _cmbRend.Items.Add(L.T("OpenGL (empfohlen)", "OpenGL (recommended)"));
            _cmbRend.Items.Add("Direct3D 9");
            _cmbRend.Items.Add("GDI");
            AddRow(p, 0, ref y, "Renderer (cnc-ddraw)", _cmbRend);

            _togAspect = new RetroToggle();
            AddRow(p, 0, ref y, L.T("Seitenverhältnis beibehalten", "Maintain Aspect Ratio"), _togAspect);

            _togVsync = new RetroToggle();
            AddRow(p, 0, ref y, "VSync", _togVsync);

            _cmbFps = new RetroCombo { Width = 220 };
            _cmbFps.Items.Add("60 FPS");
            _cmbFps.Items.Add("120 FPS");
            _cmbFps.Items.Add(L.T("Unbegrenzt", "Unlimited"));
            AddRow(p, 0, ref y, "FPS-Limit", _cmbFps);

            _cmbHud = new RetroCombo { Width = 260 };
            _cmbHud.Items.Add(L.T("Links (Standard)", "Left (Default)"));
            _cmbHud.Items.Add(L.T("Rechts (nur 4:3)", "Right (4:3 only)"));
            _cmbHud.Items.Add(L.T("Unten (nur 4:3)", "Bottom (4:3 only)"));
            AddRow(p, 0, ref y, L.T("HUD-Position", "HUD Position"), _cmbHud);

            _togHwCursor = new RetroToggle();
            AddRow(p, 0, ref y, L.T("Hardware-Mauszeiger", "Hardware Cursor"), _togHwCursor);

            _lblMonitor = new Label
            {
                Left = 28, Top = y + 8, Width = 640, Height = 22,
                ForeColor = Theme.TextMuted, Font = Theme.Ui(8.5f)
            };
            p.Controls.Add(_lblMonitor);
        }

        private void BuildAudioPage()
        {
            int y;
            var p = CreatePage("Audio", out y);

            _togSound = new RetroToggle();
            AddRow(p, 1, ref y, L.T("Soundeffekte", "Sound Effects"), _togSound);

            _togEax = new RetroToggle();
            AddRow(p, 1, ref y, "EAX 3D-Audio (DSOAL)", _togEax);

            _togMusic = new RetroToggle();
            AddRow(p, 1, ref y, L.T("Musik (MIDI)", "Music (MIDI)"), _togMusic);

            _togNature = new RetroToggle();
            AddRow(p, 1, ref y, L.T("Naturgeräusche", "Nature Sounds"), _togNature);

            _togBuilding = new RetroToggle();
            AddRow(p, 1, ref y, L.T("Gebäudegeräusche", "Building Sounds"), _togBuilding);

            _togUnit = new RetroToggle();
            AddRow(p, 1, ref y, L.T("Einheitengeräusche", "Unit Voices"), _togUnit);
        }

        private void BuildGamePage()
        {
            int y;
            var p = CreatePage(L.T("Spiel", "Game"), out y);

            _togSkipLogos = new RetroToggle();
            AddRow(p, 2, ref y, L.T("Logo-Videos überspringen", "Skip Logo Videos"), _togSkipLogos);

            _togSkipIntro = new RetroToggle();
            AddRow(p, 2, ref y, L.T("Intro-Video überspringen", "Skip Intro Video"), _togSkipIntro);

            _togDayNight = new RetroToggle();
            AddRow(p, 2, ref y, L.T("Tag-/Nachtwechsel", "Day / Night Cycle"), _togDayNight);

            _togWeather = new RetroToggle();
            AddRow(p, 2, ref y, L.T("Wetter", "Weather Effects"), _togWeather);

            var scrollWrap = new Panel { Width = 300, Height = 28, BackColor = Color.Transparent };
            _sldScroll = new RetroSlider { Left = 0, Top = 1, Width = 220, Height = 26, Minimum = 1, Maximum = 5 };
            _lblScrollVal = new Label { Left = 230, Top = 4, Width = 50, Height = 20, ForeColor = Theme.BrassBright, Font = Theme.Ui(9.5f, FontStyle.Bold) };
            _sldScroll.ValueChanged += delegate { _lblScrollVal.Text = _sldScroll.Value.ToString(); };
            scrollWrap.Controls.Add(_sldScroll);
            scrollWrap.Controls.Add(_lblScrollVal);
            AddRow(p, 2, ref y, L.T("Scrollgeschwindigkeit", "Scroll Speed"), scrollWrap);

            _cmbLang = new RetroCombo { Width = 240 };
            _cmbLang.Items.Add(L.T("Automatisch", "Automatic"));
            _cmbLang.Items.Add("Deutsch");
            _cmbLang.Items.Add("English");
            AddRow(p, 2, ref y, L.T("Sprache des Launchers", "Launcher Language"), _cmbLang);
        }

        private void BuildInfoPage()
        {
            int y;
            var p = CreatePage("Info", out y);

            var lblAbout = new Label
            {
                Left = 20, Top = y, Width = 660, Height = 24,
                ForeColor = Theme.TextPrimary, Font = Theme.Ui(9.5f, FontStyle.Bold),
                Text = L.T(
                    "Tzar HD von BockwurstWilly – Breitbild, DirectDraw-Wrapper, EAX und Konfig-Fix.",
                    "Tzar HD by BockwurstWilly – Widescreen, DirectDraw wrapper, EAX and config fix.")
            };
            p.Controls.Add(lblAbout);
            y += 30;

            var lblThird = new Label
            {
                Left = 20, Top = y, Width = 660, Height = 44,
                ForeColor = Theme.TextMuted, Font = Theme.Ui(9f), UseMnemonic = false,
                Text = "cnc-ddraw (FunkyFr3sh, BSD-2-Clause)\r\nDSOAL & OpenAL Soft (LGPL-2.0)"
            };
            p.Controls.Add(lblThird);
            y += 56;

            _togUpdAuto = new RetroToggle();
            AddRow(p, 3, ref y, L.T("Einmal am Tag nach Updates suchen", "Check for updates once a day"), _togUpdAuto);

            var updBar = new Panel { Left = 14, Top = y + 6, Width = 672, Height = 40, BackColor = Color.Transparent };
            var btnCheck = new RetroButton { Left = 0, Top = 2, Width = 140, Height = 34, Text = L.T("Jetzt suchen", "Check now") };
            btnCheck.Click += delegate { RunUpdateCheckAsync(true); };
            updBar.Controls.Add(btnCheck);

            _btnUpdInstall = new RetroButton { Left = 150, Top = 2, Width = 180, Height = 34, Text = L.T("Update installieren", "Install Update"), IsPrimary = true, Visible = false };
            _btnUpdInstall.Click += delegate { InstallPendingUpdate(); };
            updBar.Controls.Add(_btnUpdInstall);

            _lblUpdStatus = new Label { Left = 156, Top = 10, Width = 500, Height = 20, ForeColor = Theme.TextMuted, Font = Theme.Ui(9f) };
            updBar.Controls.Add(_lblUpdStatus);
            p.Controls.Add(updBar);
            y += 62;

            var btnFolder = new RetroButton { Left = 14, Top = y, Width = 175, Height = 34, Text = L.T("Spielordner öffnen", "Open Game Folder") };
            btnFolder.Click += delegate { try { Process.Start("explorer.exe", _gameDir); } catch { } };
            p.Controls.Add(btnFolder);

            var btnUninst = new RetroButton { Left = 202, Top = y, Width = 210, Height = 34, Text = L.T("HD-Patch entfernen …", "Uninstall HD Patch …") };
            btnUninst.Click += delegate { LaunchUninstaller(); };
            p.Controls.Add(btnUninst);

            var lblMeta = new Label
            {
                Left = 16, Top = 432, Width = 660, Height = 22,
                ForeColor = Theme.TextMuted, Font = Theme.Ui(8.5f),
                Text = "v" + AppInfo.Version + "  ·  " + _gameDir
            };
            p.Controls.Add(lblMeta);
        }

        private void SwitchPage(int idx)
        {
            _activePage = idx;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = (i == idx);
                _navBtns[i].IsActiveNav = (i == idx);
                _navBtns[i].Invalidate();
            }
            if (_pageRows[idx].Count > 0)
            {
                int hl = _pageRows[idx].Count > 1 ? 1 : 0;
                HighlightRow(idx, _pageRows[idx][hl]);
            }
        }

        private void LoadIntoUi()
        {
            _cmbRes.SelectedIndex = _cfg.ResolutionMode == "1368x768" ? 1 : (_cfg.ResolutionMode == "1232x768" ? 2 : (_cfg.ResolutionMode == "1024x768" ? 3 : 0));
            _cmbDisp.SelectedIndex = _cfg.DisplayMode == "fullscreen" ? 1 : (_cfg.DisplayMode == "windowed" ? 2 : 0);
            _cmbRend.SelectedIndex = _cfg.Renderer == "direct3d9" ? 1 : (_cfg.Renderer == "gdi" ? 2 : 0);
            _togAspect.Checked = _cfg.KeepAspect;
            _togVsync.Checked = _cfg.VSync;
            _cmbFps.SelectedIndex = _cfg.MaxFps == 120 ? 1 : (_cfg.MaxFps == 0 ? 2 : 0);
            _cmbHud.SelectedIndex = _cfg.HudPosition == "right" ? 1 : (_cfg.HudPosition == "bottom" ? 2 : 0);
            _togHwCursor.Checked = _cfg.HwCursor;

            _togSound.Checked = _cfg.Sound;
            _togEax.Checked = _cfg.Eax;
            _togMusic.Checked = _cfg.Music;
            _togNature.Checked = _cfg.NatureSounds;
            _togBuilding.Checked = _cfg.BuildingSounds;
            _togUnit.Checked = _cfg.UnitSounds;

            _togSkipLogos.Checked = _cfg.SkipLogos;
            _togSkipIntro.Checked = _cfg.SkipIntro;
            _togDayNight.Checked = _cfg.DayNight;
            _togWeather.Checked = _cfg.Weather;
            _sldScroll.Value = _cfg.ScrollSpeed;
            _lblScrollVal.Text = _cfg.ScrollSpeed.ToString();
            _cmbLang.SelectedIndex = _cfg.LauncherLang == "de" ? 1 : (_cfg.LauncherLang == "en" ? 2 : 0);
            _togUpdAuto.Checked = _cfg.UpdateCheck;

            UpdateMonitorLabel();
        }

        private void ReadFromUi()
        {
            string[] resModes = { "auto", "1368x768", "1232x768", "1024x768" };
            string[] dispModes = { "borderless", "fullscreen", "windowed" };
            string[] rendModes = { "opengl", "direct3d9", "gdi" };
            int[] fpsVals = { 60, 120, 0 };
            string[] hudVals = { "left", "right", "bottom" };
            string[] langVals = { "auto", "de", "en" };

            _cfg.ResolutionMode = resModes[Math.Max(0, _cmbRes.SelectedIndex)];
            _cfg.DisplayMode = dispModes[Math.Max(0, _cmbDisp.SelectedIndex)];
            _cfg.Renderer = rendModes[Math.Max(0, _cmbRend.SelectedIndex)];
            _cfg.KeepAspect = _togAspect.Checked;
            _cfg.VSync = _togVsync.Checked;
            _cfg.MaxFps = fpsVals[Math.Max(0, _cmbFps.SelectedIndex)];
            _cfg.HudPosition = hudVals[Math.Max(0, _cmbHud.SelectedIndex)];
            _cfg.HwCursor = _togHwCursor.Checked;

            _cfg.Sound = _togSound.Checked;
            _cfg.Eax = _togEax.Checked;
            _cfg.Music = _togMusic.Checked;
            _cfg.NatureSounds = _togNature.Checked;
            _cfg.BuildingSounds = _togBuilding.Checked;
            _cfg.UnitSounds = _togUnit.Checked;

            _cfg.SkipLogos = _togSkipLogos.Checked;
            _cfg.SkipIntro = _togSkipIntro.Checked;
            _cfg.DayNight = _togDayNight.Checked;
            _cfg.Weather = _togWeather.Checked;
            _cfg.ScrollSpeed = _sldScroll.Value;
            _cfg.LauncherLang = langVals[Math.Max(0, _cmbLang.SelectedIndex)];
            _cfg.UpdateCheck = _togUpdAuto.Checked;
        }

        private void UpdateMonitorLabel()
        {
            var b = Screen.PrimaryScreen.Bounds;
            string[] resModes = { "auto", "1368x768", "1232x768", "1024x768" };
            string mode = resModes[Math.Max(0, _cmbRes.SelectedIndex)];
            int w = Settings.ResolveWidth(mode, b.Width, b.Height);
            _lblMonitor.Text = L.T(
                "Erkannte Monitorauflösung: " + b.Width + " × " + b.Height + " – " + w + " × 768 gesetzt",
                "Detected monitor: " + b.Width + " × " + b.Height + " – using " + w + " × 768");
        }

        private void SaveAndApply()
        {
            ReadFromUi();
            var b = Screen.PrimaryScreen.Bounds;
            _cfg.ApplyToGame(_gameDir, b.Width, b.Height);
        }

        private void LaunchGame()
        {
            string exe = Path.Combine(_gameDir, "Tzar_.exe");
            if (!File.Exists(exe)) exe = Path.Combine(_gameDir, "Tzar.exe");
            if (!File.Exists(exe))
            {
                MessageBox.Show(L.T("Tzar.exe nicht gefunden.", "Tzar.exe not found."), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = _gameDir, UseShellExecute = true });
            Close();
        }

        private void LaunchUninstaller()
        {
            string setup = Path.Combine(_gameDir, @"_HDPatch\" + AppInfo.SetupExeName);
            if (!File.Exists(setup))
            {
                MessageBox.Show(L.T("Uninstaller nicht gefunden.", "Uninstaller not found."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo(setup, "/uninstall /dir=\"" + _gameDir + "\"") { UseShellExecute = true });
            Close();
        }

        private void ShowStatus(string msg, bool persistent = false)
        {
            _lblStatus.Text = msg;
            _lblStatus.Cursor = persistent ? Cursors.Hand : Cursors.Default;
            _statusTimer.Stop();
            if (!persistent) _statusTimer.Start();
        }

        public void TriggerDailyUpdateCheck()
        {
            if (!_cfg.UpdateCheck) return;
            string today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            if (_cfg.UpdateLast == today) return;
            _cfg.UpdateLast = today;
            RunUpdateCheckAsync(false);
        }

        private void RunUpdateCheckAsync(bool manual)
        {
            if (manual) _lblUpdStatus.Text = L.T("Suche nach Updates …", "Checking for updates …");
            ThreadPool.QueueUserWorkItem(delegate
            {
                var res = Updater.Check();
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (!string.IsNullOrEmpty(res.Error))
                        {
                            if (manual) _lblUpdStatus.Text = L.T("Prüfung fehlgeschlagen: ", "Check failed: ") + res.Error;
                            return;
                        }
                        if (res.Available)
                        {
                            _pendingUpdate = res;
                            _btnUpdInstall.Text = L.T("Update " + res.LatestVersion + " installieren", "Install Update " + res.LatestVersion);
                            _btnUpdInstall.Visible = true;
                            _lblUpdStatus.Left = 340;
                            _lblUpdStatus.Text = L.T("Neue Version verfügbar.", "New version available.");
                            ShowStatus(L.T("Update " + res.LatestVersion + " verfügbar – klicken für Info", "Update " + res.LatestVersion + " available – click for Info"), true);
                        }
                        else if (manual)
                        {
                            _lblUpdStatus.Text = L.T("Bereits aktuell (v" + AppInfo.Version + ").", "Already up to date (v" + AppInfo.Version + ").");
                        }
                    });
                }
                catch { }
            });
        }

        private void InstallPendingUpdate()
        {
            if (_pendingUpdate == null) return;
            if (Process.GetProcessesByName("Tzar").Length > 0)
            {
                MessageBox.Show(L.T("Bitte zuerst das Spiel beenden.", "Please close the game first."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string err = Updater.DownloadAndLaunchSetup(_pendingUpdate, _gameDir);
            if (err != null) MessageBox.Show(err, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Close();
        }

        /// <summary>
        /// Renders every page cleanly (client area only, no Windows title bar/frame) to PNGs for automated visual checks.
        /// </summary>
        public void RenderSnapshots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string[] names = { "page_0_graphics.png", "page_1_audio.png", "page_2_game.png", "page_3_info.png" };
            CreateControl();
            for (int i = 0; i < _pages.Count; i++)
            {
                SwitchPage(i);
                PerformLayout();
                using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
                    // DrawToBitmap includes non-client frame on Forms; crop exact client area
                    Point cli = PointToScreen(Point.Empty);
                    int dx = cli.X - Left;
                    int dy = cli.Y - Top;
                    if (dx > 0 || dy > 0)
                    {
                        using (var full = new Bitmap(Width, Height))
                        {
                            DrawToBitmap(full, new Rectangle(0, 0, Width, Height));
                            using (var g = Graphics.FromImage(bmp))
                                g.DrawImage(full, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height),
                                    new Rectangle(dx, dy, ClientSize.Width, ClientSize.Height), GraphicsUnit.Pixel);
                        }
                    }
                    bmp.Save(Path.Combine(outDir, names[i]), ImageFormat.Png);
                }
            }
        }
    }
}
