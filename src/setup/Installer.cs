using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TzarHD
{
    public static class Installer
    {
        private static readonly string[] ModifiedOriginals = {
            "tzar.ini",
            @"DATA\LAYOUT.INI",
            @"IMAGES\SCREENS\S_VIEW\SCREEN 1024 LEFT.BMP"
        };

        private static readonly string[] RuntimeFiles = {
            "TzarHD.ini",
            "ddraw.ini",
            "TzarHD.log",
            "cnc-ddraw.log"
        };

        /// <summary>Optional progress report for the setup window (step text, 0..1). Display only.</summary>
        public static Action<string, float> Progress;

        static void Report(string step, float f)
        {
            var p = Progress;
            if (p != null) p(step, f);
        }

        /// <summary>
        /// True while a launcher from this game folder is still running (waits up to 8 s, because the launcher closes
        /// itself when it starts an update or the uninstall). Replacing a running EXE would leave a "~RF*.TMP" file.
        /// </summary>
        static bool LauncherRunning(string gameDir)
        {
            string want = Path.Combine(gameDir, AppInfo.LauncherExeName);
            int self = Process.GetCurrentProcess().Id;
            for (int t = 0; t < 32; t++)
            {
                bool found = false;
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppInfo.LauncherExeName)))
                {
                    try
                    {
                        if (p.Id != self && string.Equals(p.MainModule.FileName, want, StringComparison.OrdinalIgnoreCase)) found = true;
                    }
                    catch (Exception) { }
                    finally { p.Dispose(); }
                }
                if (!found) return false;
                Thread.Sleep(250);
            }
            return true;
        }

        public static string Install(string gameDir, bool createDesktop, bool createStartMenu)
        {
            if (Process.GetProcessesByName("Tzar").Length > 0 || Process.GetProcessesByName("Tzar_").Length > 0)
                return L.T("Bitte zuerst Tzar beenden.", "Please close Tzar first.");
            if (LauncherRunning(gameDir))
                return L.T("Bitte schließe zuerst den HD Launcher.", "Please close the HD Launcher first.");

            string chk = Game.Check(gameDir);
            if (chk != null) return chk;

            string hdDir = Path.Combine(gameDir, "_HDPatch");
            string bakDir = Path.Combine(hdDir, "backup");
            string docDir = Path.Combine(hdDir, "doc");
            string filesTxt = Path.Combine(hdDir, "files.txt");
            string instIniPath = Path.Combine(hdDir, "install.ini");
            bool isUpdate = File.Exists(instIniPath);

            Report("Reading settings …", 0.00f);
            // 1. Load existing settings BEFORE touching any files on update
            Settings cfg = isUpdate ? Settings.Load(gameDir) : new Settings();

            Directory.CreateDirectory(hdDir);
            Directory.CreateDirectory(bakDir);
            Directory.CreateDirectory(docDir);

            Report("Checking previous installation …", 0.09f);
            // 2. Track previous files for clean update
            var oldFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(filesTxt))
            {
                foreach (string line in File.ReadAllLines(filesTxt, Encoding.UTF8))
                {
                    string rel = line.Trim();
                    if (rel.Length > 0) oldFiles.Add(rel);
                }
            }

            Report("Backing up original files …", 0.18f);
            // 3. Back up modified originals ONCE (never overwrite existing backup)
            foreach (string rel in ModifiedOriginals)
            {
                string src = Path.Combine(gameDir, rel);
                string dst = Path.Combine(bakDir, rel);
                if (File.Exists(src) && !File.Exists(dst))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, false);
                }
            }

            Report("Extracting patch files …", 0.27f);
            // 4. Extract embedded payload.zip
            var newFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0;

            using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (res == null) return "Embedded payload.zip missing.";
                using (var zip = new ZipArchive(res, ZipArchiveMode.Read))
                {
                    foreach (var entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string rel = entry.FullName.Replace('/', '\\').TrimStart('\\');
                        string targetRel = rel.StartsWith(@"doc\", StringComparison.OrdinalIgnoreCase)
                            ? Path.Combine("_HDPatch", rel)
                            : rel;
                        string dstPath = Path.Combine(gameDir, targetRel);

                        // If an original file already exists and wasn't installed by us, back it up first
                        if (File.Exists(dstPath) && !oldFiles.Contains(targetRel))
                        {
                            string bakPath = Path.Combine(bakDir, targetRel);
                            if (!File.Exists(bakPath))
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(bakPath));
                                File.Copy(dstPath, bakPath, false);
                            }
                        }

                        using (var es = entry.Open())
                        using (var ms = new MemoryStream())
                        {
                            es.CopyTo(ms);
                            byte[] data = ms.ToArray();
                            FileUtil.WriteAtomic(dstPath, data);
                            totalBytes += data.Length;
                        }
                        if (!targetRel.StartsWith(@"_HDPatch\", StringComparison.OrdinalIgnoreCase))
                            newFiles.Add(targetRel);
                    }
                }
            }

            Report("Removing obsolete files …", 0.36f);
            // 5. Remove obsolete files from previous version on update
            if (isUpdate)
            {
                foreach (string oldRel in oldFiles)
                {
                    if (newFiles.Contains(oldRel)) continue;
                    bool isRuntime = false;
                    foreach (string rf in RuntimeFiles)
                        if (oldRel.Equals(rf, StringComparison.OrdinalIgnoreCase)) isRuntime = true;
                    if (isRuntime) continue;

                    string p = Path.Combine(gameDir, oldRel);
                    string b = Path.Combine(bakDir, oldRel);
                    if (File.Exists(b))
                        FileUtil.WriteAtomic(p, File.ReadAllBytes(b));
                    else if (File.Exists(p))
                        try { File.Delete(p); } catch { }
                }
            }

            Report("Creating Tzar_.exe …", 0.45f);
            // 6. Create Tzar_.exe copy on GOG installs to bypass GOG's EmulateHeap SDB shim
            //    (which breaks Win11 MIDI device enumeration in winmmbase.dll). Tracked in files.txt.
            string tzarExe = Path.Combine(gameDir, "Tzar.exe");
            string tzarAlt = Path.Combine(gameDir, "Tzar_.exe");
            if (File.Exists(tzarExe) && (!File.Exists(tzarAlt) || oldFiles.Contains("Tzar_.exe")))
            {
                FileUtil.WriteAtomic(tzarAlt, File.ReadAllBytes(tzarExe));
                newFiles.Add("Tzar_.exe");
            }

            // Record runtime-created files so uninstall deletes them cleanly
            foreach (string rf in RuntimeFiles) newFiles.Add(rf);

            Report("Applying settings …", 0.55f);
            // 7. Apply settings (writes TzarHD.ini, ddraw.ini, tzar.ini, widens HUD BMP + LAYOUT.INI)
            var scr = Screen.PrimaryScreen.Bounds;
            cfg.ApplyToGame(gameDir, scr.Width, scr.Height);

            Report("Copying setup for uninstall …", 0.64f);
            // 8. Copy self to _HDPatch\TzarHD_Setup.exe
            string selfExe = Assembly.GetExecutingAssembly().Location;
            string uninstExe = Path.Combine(hdDir, AppInfo.SetupExeName);
            if (!selfExe.Equals(uninstExe, StringComparison.OrdinalIgnoreCase))
                FileUtil.WriteAtomic(uninstExe, File.ReadAllBytes(selfExe));

            Report("Creating shortcuts …", 0.73f);
            // 9. Shortcuts (use high-res icon from installed game folder, never ship game art)
            string launcherExe = Path.Combine(gameDir, AppInfo.LauncherExeName);
            // HD icon built from the player's own title picture (IconArt); else the launcher's embedded icon
            string hdIco = Path.Combine(hdDir, IconArt.IconFile);
            bool haveIco = false;
            try { haveIco = IconArt.CreateFromGame(gameDir, hdIco); } catch (Exception) { }
            string iconLoc = haveIco ? (hdIco + ",0") : (launcherExe + ",0");
            string gameLnk = Path.Combine(gameDir, "Tzar - HD Launcher.lnk");
            CreateShortcut(gameLnk, launcherExe, "", gameDir, iconLoc);
            newFiles.Add("Tzar - HD Launcher.lnk");

            var instIni = new IniFile(instIniPath, Encoding.UTF8);
            instIni.Set("Install", "Version", AppInfo.Version);
            instIni.Set("Install", "DesktopShortcut", createDesktop ? "1" : "0");
            instIni.Set("Install", "StartMenuShortcut", createStartMenu ? "1" : "0");
            instIni.Save(instIniPath);

            if (createDesktop)
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(Path.Combine(desk, "Tzar - HD Launcher.lnk"), launcherExe, "", gameDir, iconLoc);
            }
            if (createStartMenu)
            {
                string sm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Tzar HD Patch");
                Directory.CreateDirectory(sm);
                CreateShortcut(Path.Combine(sm, "Tzar - HD Launcher.lnk"), launcherExe, "", gameDir, iconLoc);
                CreateShortcut(Path.Combine(sm, "Tzar HD Patch entfernen.lnk"), uninstExe, "/uninstall /dir=\"" + gameDir + "\"", gameDir, iconLoc);
            }

            Report("Writing file list …", 0.82f);
            // 10. Save files.txt
            var sorted = new List<string>(newFiles);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            FileUtil.WriteAtomicText(filesTxt, string.Join("\r\n", sorted.ToArray()) + "\r\n", Encoding.UTF8);

            Report("Registering in Apps & Features …", 0.91f);
            // 11. HKCU Apps & Features entry (no admin needed)
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppInfo.UninstallRegKey))
                {
                    if (k != null)
                    {
                        k.SetValue("DisplayName", "Tzar: The Burden of the Crown - HD Patch");
                        k.SetValue("DisplayVersion", AppInfo.Version);
                        k.SetValue("Publisher", "BockwurstWilly");
                        k.SetValue("InstallLocation", gameDir);
                        k.SetValue("DisplayIcon", launcherExe);
                        k.SetValue("UninstallString", "\"" + uninstExe + "\" /uninstall /dir=\"" + gameDir + "\"");
                        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        k.SetValue("EstimatedSize", (int)(totalBytes / 1024), RegistryValueKind.DWord);
                    }
                }
            }
            catch { }

            Report("Done.", 1f);
            return null;
        }

        public static string Uninstall(string gameDir)
        {
            if (Process.GetProcessesByName("Tzar").Length > 0 || Process.GetProcessesByName("Tzar_").Length > 0)
                return L.T("Bitte zuerst Tzar beenden.", "Please close Tzar first.");
            if (LauncherRunning(gameDir))
                return L.T("Bitte schließe zuerst den HD Launcher.", "Please close the HD Launcher first.");

            string hdDir = Path.Combine(gameDir, "_HDPatch");
            string bakDir = Path.Combine(hdDir, "backup");
            string filesTxt = Path.Combine(hdDir, "files.txt");

            Report("Removing patch files …", 0.00f);
            // 1. Delete installed & runtime files
            if (File.Exists(filesTxt))
            {
                foreach (string line in File.ReadAllLines(filesTxt, Encoding.UTF8))
                {
                    string rel = line.Trim();
                    if (rel.Length == 0) continue;
                    string p = Path.Combine(gameDir, rel);
                    DeleteWithRetry(p);
                }
            }

            Report("Restoring original files …", 0.17f);
            // 2. Restore backed-up originals byte-for-byte
            if (Directory.Exists(bakDir))
            {
                foreach (string bakFile in Directory.GetFiles(bakDir, "*", SearchOption.AllDirectories))
                {
                    string rel = bakFile.Substring(bakDir.Length).TrimStart('\\');
                    string dst = Path.Combine(gameDir, rel);
                    RestoreWithRetry(bakFile, dst);
                }
            }

            Report("Removing empty folders …", 0.33f);
            // 3. Remove empty directories created by patch (Shaders, etc.)
            string shadersDir = Path.Combine(gameDir, "Shaders");
            RemoveEmptyTree(shadersDir);

            Report("Removing shortcuts …", 0.50f);
            // 4. Remove shortcuts ONLY if they point into this gameDir
            string deskLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Tzar - HD Launcher.lnk");
            RemoveShortcutIfTargetIn(deskLnk, gameDir);

            string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Tzar HD Patch");
            if (Directory.Exists(smDir))
            {
                RemoveShortcutIfTargetIn(Path.Combine(smDir, "Tzar - HD Launcher.lnk"), gameDir);
                RemoveShortcutIfTargetIn(Path.Combine(smDir, "Tzar HD Patch entfernen.lnk"), gameDir);
                RemoveEmptyTree(smDir);
            }

            Report("Removing _HDPatch …", 0.67f);
            // 5. Remove _HDPatch folder
            if (Directory.Exists(hdDir))
            {
                for (int i = 0; i < 10; i++)
                {
                    try { Directory.Delete(hdDir, true); break; }
                    catch { Thread.Sleep(250); }
                }
            }

            Report("Removing Apps & Features entry …", 0.83f);
            // 6. Remove HKCU Uninstall entry ONLY if it points to this gameDir
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppInfo.UninstallRegKey))
                {
                    if (k != null)
                    {
                        string loc = k.GetValue("InstallLocation") as string;
                        if (loc != null && loc.TrimEnd('\\').Equals(gameDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                            Registry.CurrentUser.DeleteSubKeyTree(AppInfo.UninstallRegKey, false);
                    }
                }
            }
            catch { }

            Report("Done.", 1f);
            return null;
        }

        private static void DeleteWithRetry(string path)
        {
            if (!File.Exists(path)) return;
            for (int i = 0; i < 12; i++)
            {
                try { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); return; }
                catch { Thread.Sleep(200); }
            }
        }

        private static void RestoreWithRetry(string src, string dst)
        {
            for (int i = 0; i < 12; i++)
            {
                try { FileUtil.WriteAtomic(dst, File.ReadAllBytes(src)); return; }
                catch { Thread.Sleep(200); }
            }
        }

        private static void RemoveEmptyTree(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string sub in Directory.GetDirectories(dir)) RemoveEmptyTree(sub);
            try
            {
                if (Directory.GetFiles(dir).Length == 0 && Directory.GetDirectories(dir).Length == 0)
                    Directory.Delete(dir, false);
            }
            catch { }
        }

        private static void CreateShortcut(string lnkPath, string target, string args, string workDir, string icon)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { icon });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }

        private static void RemoveShortcutIfTargetIn(string lnkPath, string gameDir)
        {
            if (!File.Exists(lnkPath)) return;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
                string target = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string;
                if (target != null && target.StartsWith(gameDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    File.Delete(lnkPath);
            }
            catch { }
        }
    }
}
