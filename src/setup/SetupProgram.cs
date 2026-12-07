using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TzarHD
{
    public class SetupForm : Form
    {
        private TextBox _txtDir;
        private Label _lblStatus;
        private RetroToggle _togDesktop, _togStartMenu;
        private RetroButton _btnInstall, _btnUninstall;

        public SetupForm(string initialDir)
        {
            Text = "Tzar HD Patch – Setup v" + AppInfo.Version;
            ClientSize = new Size(620, 420);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Ui(9.5f);

            var hdr = new Panel { Left = 0, Top = 0, Width = 620, Height = 86, BackColor = Theme.BgNav };
            hdr.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var f1 = Theme.Display(20f, FontStyle.Bold))
                using (var f2 = Theme.Ui(9f))
                using (var b1 = new SolidBrush(Theme.BrassBright))
                using (var b2 = new SolidBrush(Theme.TextMuted))
                {
                    e.Graphics.DrawString("TZAR HD PATCH", f1, b1, 20, 14);
                    e.Graphics.DrawString("The Burden of the Crown  ·  Setup v" + AppInfo.Version, f2, b2, 22, 52);
                }
                using (var p = new Pen(Theme.Brass, 2f))
                    e.Graphics.DrawLine(p, 0, hdr.Height - 1, hdr.Width, hdr.Height - 1);
            };
            Controls.Add(hdr);

            int y = 104;
            var lblDir = new Label { Left = 20, Top = y, Width = 580, Height = 20, ForeColor = Theme.TextPrimary, Text = L.T("Spielordner:", "Game folder:") };
            Controls.Add(lblDir);
            y += 24;

            _txtDir = new TextBox
            {
                Left = 20, Top = y, Width = 470, Height = 26,
                BackColor = Theme.BgInput, ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle, Text = initialDir ?? ""
            };
            _txtDir.TextChanged += delegate { RefreshState(); };
            Controls.Add(_txtDir);

            var btnBrowse = new RetroButton { Left = 498, Top = y - 2, Width = 102, Height = 28, Text = L.T("Wählen …", "Browse …") };
            btnBrowse.Click += delegate
            {
                using (var d = new FolderBrowserDialog { SelectedPath = _txtDir.Text })
                {
                    if (d.ShowDialog() == DialogResult.OK) _txtDir.Text = d.SelectedPath;
                }
            };
            Controls.Add(btnBrowse);
            y += 42;

            var r1 = new RowPanel { Left = 20, Top = y, Width = 580, Height = 38 };
            r1.Controls.Add(new Label { Left = 14, Top = 9, Width = 320, Height = 20, BackColor = Color.Transparent, ForeColor = Theme.TextPrimary, Text = L.T("Desktop-Verknüpfung erstellen", "Create Desktop shortcut") });
            _togDesktop = new RetroToggle { Left = 440, Top = 6, Checked = true };
            r1.Controls.Add(_togDesktop);
            Controls.Add(r1);
            y += 42;

            var r2 = new RowPanel { Left = 20, Top = y, Width = 580, Height = 38 };
            r2.Controls.Add(new Label { Left = 14, Top = 9, Width = 320, Height = 20, BackColor = Color.Transparent, ForeColor = Theme.TextPrimary, Text = L.T("Startmenü-Eintrag erstellen", "Create Start Menu entry") });
            _togStartMenu = new RetroToggle { Left = 440, Top = 6, Checked = true };
            r2.Controls.Add(_togStartMenu);
            Controls.Add(r2);
            y += 50;

            _lblStatus = new Label { Left = 20, Top = y, Width = 580, Height = 44, ForeColor = Theme.BrassBright, Font = Theme.Ui(9f) };
            Controls.Add(_lblStatus);

            var footer = new Panel { Left = 0, Top = 362, Width = 620, Height = 58, BackColor = Theme.BgFooter };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new Pen(Color.FromArgb(0x75, 0x5B, 0x26), 2f))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            footer.Controls.Add(new Label { Left = 18, Top = 20, Width = 210, Height = 20, ForeColor = Theme.TextMuted, Font = Theme.Ui(8.5f), Text = "Made by BockwurstWilly" });

            _btnUninstall = new RetroButton { Left = 240, Top = 12, Width = 126, Height = 34, Text = L.T("Entfernen", "Uninstall") };
            _btnUninstall.Click += delegate { RunUninstall(); };
            footer.Controls.Add(_btnUninstall);

            var btnClose = new RetroButton { Left = 376, Top = 12, Width = 96, Height = 34, Text = L.T("Schließen", "Close") };
            btnClose.Click += delegate { Close(); };
            footer.Controls.Add(btnClose);

            _btnInstall = new RetroButton { Left = 482, Top = 12, Width = 120, Height = 34, Text = L.T("Installieren", "Install"), IsPrimary = true };
            _btnInstall.Click += delegate { RunInstall(); };
            footer.Controls.Add(_btnInstall);

            RefreshState();
            Theme.ScaleToDpi(this);
        }

        private void RefreshState()
        {
            string dir = _txtDir.Text.Trim();
            string chk = Game.Check(dir);
            if (chk != null)
            {
                _lblStatus.ForeColor = Color.FromArgb(0xE8, 0x7A, 0x7A);
                _lblStatus.Text = chk;
                _btnInstall.Enabled = false;
                _btnUninstall.Enabled = false;
                return;
            }
            bool installed = File.Exists(Path.Combine(dir, @"_HDPatch\install.ini"));
            _lblStatus.ForeColor = Theme.BrassBright;
            _lblStatus.Text = installed
                ? L.T("Tzar HD Patch ist bereits installiert (Aktualisieren oder Entfernen möglich).", "Tzar HD Patch is already installed (Update or Uninstall available).")
                : L.T("Tzar-Installation erkannt. Bereit zur Installation.", "Tzar installation detected. Ready to install.");
            _btnInstall.Text = installed ? L.T("Aktualisieren", "Update") : L.T("Installieren", "Install");
            _btnInstall.Enabled = true;
            _btnUninstall.Enabled = installed;
        }

        private void RunInstall()
        {
            string dir = _txtDir.Text.Trim();
            string err = Installer.Install(dir, _togDesktop.Checked, _togStartMenu.Checked);
            if (err != null)
            {
                MessageBox.Show(err, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            RefreshState();
            if (MessageBox.Show(
                L.T("Installation abgeschlossen. HD-Launcher jetzt starten?", "Installation complete. Launch HD Launcher now?"),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo(Path.Combine(dir, AppInfo.LauncherExeName)) { WorkingDirectory = dir, UseShellExecute = true });
                Close();
            }
        }

        private void RunUninstall()
        {
            string dir = _txtDir.Text.Trim();
            if (MessageBox.Show(
                L.T("Tzar HD Patch entfernen und Originalzustand wiederherstellen?", "Uninstall Tzar HD Patch and restore original files?"),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string err = Installer.Uninstall(dir);
            if (err != null) MessageBox.Show(err, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else
            {
                MessageBox.Show(L.T("Tzar HD Patch wurde vollständig entfernt.", "Tzar HD Patch was completely removed."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                RefreshState();
            }
        }
    }

    internal static class SetupProgram
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool doInstall = false, doUninstall = false, silent = false, fromTemp = false, restart = false;
            bool noDesktop = false, noStartMenu = false;
            string dirArg = null, langArg = null;
            int waitPid = 0;

            foreach (string a in args)
            {
                if (a.Equals("/install", StringComparison.OrdinalIgnoreCase)) doInstall = true;
                else if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) doUninstall = true;
                else if (a.Equals("/silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                else if (a.Equals("/fromtemp", StringComparison.OrdinalIgnoreCase)) fromTemp = true;
                else if (a.Equals("/restart", StringComparison.OrdinalIgnoreCase)) restart = true;
                else if (a.Equals("/nodesktop", StringComparison.OrdinalIgnoreCase)) noDesktop = true;
                else if (a.Equals("/nostartmenu", StringComparison.OrdinalIgnoreCase)) noStartMenu = true;
                else if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)) dirArg = a.Substring(5).Trim('"');
                else if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase)) langArg = a.Substring(6).Trim('"');
                else if (a.StartsWith("/waitpid=", StringComparison.OrdinalIgnoreCase)) int.TryParse(a.Substring(9), out waitPid);
            }

            if (langArg != null) L.ApplyLanguage(langArg);

            if (waitPid > 0)
            {
                try
                {
                    var p = Process.GetProcessById(waitPid);
                    p.WaitForExit(60000);
                }
                catch { }
            }

            string gameDir = !string.IsNullOrEmpty(dirArg) ? dirArg : Game.FindInstallDir(null);

            // Self-relocate to temp when uninstalling from inside _HDPatch
            if (doUninstall && !fromTemp && !string.IsNullOrEmpty(gameDir))
            {
                string self = Assembly.GetExecutingAssembly().Location;
                string hdDir = Path.Combine(gameDir, "_HDPatch");
                if (self.StartsWith(hdDir, StringComparison.OrdinalIgnoreCase))
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "TzarHD_Uninst_" + Process.GetCurrentProcess().Id + ".exe");
                    File.Copy(self, tmp, true);
                    string pass = "/uninstall /fromtemp /dir=\"" + gameDir + "\"" + (silent ? " /silent" : "");
                    Process.Start(new ProcessStartInfo(tmp, pass) { UseShellExecute = true });
                    return 0;
                }
            }

            if (doInstall)
            {
                if (string.IsNullOrEmpty(gameDir)) return 1;
                string err = Installer.Install(gameDir, !noDesktop, !noStartMenu);
                if (err != null)
                {
                    if (!silent) MessageBox.Show(err, "Tzar HD Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                if (restart)
                {
                    string lExe = Path.Combine(gameDir, AppInfo.LauncherExeName);
                    if (File.Exists(lExe)) Process.Start(new ProcessStartInfo(lExe) { WorkingDirectory = gameDir, UseShellExecute = true });
                }
                return 0;
            }

            if (doUninstall)
            {
                if (string.IsNullOrEmpty(gameDir)) return 1;
                if (!silent)
                {
                    if (MessageBox.Show(
                        L.T("Tzar HD Patch entfernen und Originalzustand wiederherstellen?", "Uninstall Tzar HD Patch and restore original files?"),
                        "Tzar HD Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        return 0;
                }
                string err = Installer.Uninstall(gameDir);
                if (err != null)
                {
                    if (!silent) MessageBox.Show(err, "Tzar HD Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                if (!silent)
                    MessageBox.Show(L.T("Tzar HD Patch wurde vollständig entfernt.", "Tzar HD Patch was completely removed."), "Tzar HD Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (fromTemp)
                {
                    string self = Assembly.GetExecutingAssembly().Location;
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 2 >nul & del /f /q \"" + self + "\"")
                    { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
                }
                return 0;
            }

            Application.Run(new SetupForm(gameDir));
            return 0;
        }
    }
}
