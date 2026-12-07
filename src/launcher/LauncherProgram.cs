using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TzarHD
{
    internal static class LauncherProgram
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool play = false, apply = false, update = false;
            string snapshotDir = null, langOverride = null, dirOverride = null;

            foreach (string a in args)
            {
                if (a.Equals("/play", StringComparison.OrdinalIgnoreCase)) play = true;
                else if (a.Equals("/apply", StringComparison.OrdinalIgnoreCase)) apply = true;
                else if (a.Equals("/update", StringComparison.OrdinalIgnoreCase)) update = true;
                else if (a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase)) snapshotDir = a.Substring(10).Trim('"');
                else if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase)) langOverride = a.Substring(6).Trim('"');
                else if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)) dirOverride = a.Substring(5).Trim('"');
            }

            string gameDir = Game.FindInstallDir(dirOverride);
            if (string.IsNullOrEmpty(gameDir))
            {
                if (snapshotDir == null && !apply && !update)
                    MessageBox.Show(L.T("Tzar-Spielordner nicht gefunden.", "Tzar game folder not found."), "Tzar HD Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            var cfg = Settings.Load(gameDir);
            L.ApplyLanguage(langOverride ?? cfg.LauncherLang);

            if (apply)
            {
                var b = Screen.PrimaryScreen.Bounds;
                cfg.ApplyToGame(gameDir, b.Width, b.Height);
                return 0;
            }

            if (play)
            {
                var b = Screen.PrimaryScreen.Bounds;
                cfg.ApplyToGame(gameDir, b.Width, b.Height);
                string exe = Path.Combine(gameDir, "Tzar_.exe");
                if (!File.Exists(exe)) exe = Path.Combine(gameDir, "Tzar.exe");
                if (!File.Exists(exe)) return 1;
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = gameDir, UseShellExecute = true });
                return 0;
            }

            if (update)
            {
                var res = Updater.Check();
                if (!string.IsNullOrEmpty(res.Error)) return 1;
                if (!res.Available) return 2;
                string err = Updater.DownloadAndLaunchSetup(res, gameDir);
                return err == null ? 0 : 1;
            }

            using (var form = new LauncherForm(gameDir, cfg))
            {
                if (snapshotDir != null)
                {
                    form.ShowInTaskbar = false;
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new System.Drawing.Point(-32000, -32000);
                    form.Show();
                    form.RenderSnapshots(snapshotDir);
                    form.Close();
                    return 0;
                }
                form.Shown += delegate { form.TriggerDailyUpdateCheck(); };
                Application.Run(form);
            }
            return 0;
        }
    }
}
