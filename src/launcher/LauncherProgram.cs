using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TzarHD
{
    internal static class LauncherProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            BladeDpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool play = false, apply = false, update = false;
            string benchFile = null;
            string snapshotDir = null, langOverride = null, dirOverride = null, soundsDir = null;
            float snapScale = 1f;

            foreach (string a in args)
            {
                if (a.Equals("/play", StringComparison.OrdinalIgnoreCase)) play = true;
                else if (a.Equals("/apply", StringComparison.OrdinalIgnoreCase)) apply = true;
                else if (a.Equals("/update", StringComparison.OrdinalIgnoreCase)) update = true;
                else if (a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase)) snapshotDir = a.Substring(10).Trim('"');
                else if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase)) langOverride = a.Substring(6).Trim('"');
                else if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)) dirOverride = a.Substring(5).Trim('"');
                else if (a.StartsWith("/sounds=", StringComparison.OrdinalIgnoreCase)) soundsDir = a.Substring(8).Trim('"');
                else if (a.StartsWith("/bench=", StringComparison.OrdinalIgnoreCase)) benchFile = a.Substring(7).Trim('"');
                else if (a.StartsWith("/scale=", StringComparison.OrdinalIgnoreCase))
                    float.TryParse(a.Substring(7), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out snapScale);
            }

            if (soundsDir != null)
            {
                // writes the synthesised menu sounds as WAV files to listen to them
                MenuSounds.Export(soundsDir);
                return 0;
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
                if (benchFile != null)
                {
                    // like Ballance: one line per scale (100 % and 200 %), or only the scale given with /scale=
                    var lines = new System.Collections.Generic.List<string>();
                    foreach (var sc in snapScale != 1f && snapScale > 0 ? new[] { snapScale } : new[] { 1f, 2f })
                        foreach (var oldWay in new[] { true, false })
                            using (var f = new LauncherForm(gameDir, cfg)) lines.Add(f.Bench(sc, oldWay));
                    File.WriteAllLines(benchFile, lines);
                    return 0;
                }
                if (snapshotDir != null)
                {
                    form.SnapshotScale = snapScale > 0 ? snapScale : 1f;
                    form.Snapshot(snapshotDir);
                    return 0;
                }
                Application.Run(form);
            }
            return 0;
        }
    }
}
