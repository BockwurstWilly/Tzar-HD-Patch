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
    internal static class SetupProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            BladeDpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool doInstall = false, doUninstall = false, silent = false, fromTemp = false, restart = false;
            bool noDesktop = false, noStartMenu = false;
            string dirArg = null, langArg = null, snapshotDir = null;
            float snapScale = 1f;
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
                else if (a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase)) snapshotDir = a.Substring(10).Trim('"');
                else if (a.StartsWith("/scale=", StringComparison.OrdinalIgnoreCase))
                    float.TryParse(a.Substring(7), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out snapScale);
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

            using (var form = new SetupForm(gameDir))
            {
                if (snapshotDir != null)
                {
                    form.SaveSnapshots(snapshotDir, snapScale > 0 ? snapScale : 1f);
                    return 0;
                }
                Application.Run(form);
            }
            return 0;
        }
    }
}
