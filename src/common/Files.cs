using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace TzarHD
{
    public static class FileUtil
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string path);

        public static void Unblock(string path)
        {
            try { DeleteFileW(path + ":Zone.Identifier"); } catch { }
        }

        public static void WriteAtomic(string path, byte[] data)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path))
            {
                try { File.SetAttributes(path, FileAttributes.Normal); } catch { }
                File.Replace(tmp, path, null);
            }
            else
            {
                File.Move(tmp, path);
            }
            Unblock(path);
        }

        public static void WriteAtomicText(string path, string text, Encoding enc)
        {
            WriteAtomic(path, enc.GetBytes(text));
        }

        public static string Sha256Hex(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// Simple case-insensitive INI helper preserving formatting and comments.
    /// </summary>
    public class IniFile
    {
        private readonly List<string> _lines = new List<string>();
        private readonly Encoding _enc;

        public IniFile(string path, Encoding enc = null)
        {
            _enc = enc ?? Encoding.ASCII;
            if (File.Exists(path))
            {
                string raw = File.ReadAllText(path, _enc);
                string[] split = raw.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < split.Length; i++)
                {
                    if (i == split.Length - 1 && split[i].Length == 0) break;
                    _lines.Add(split[i]);
                }
            }
        }

        public string Get(string section, string key, string def = "")
        {
            string cur = "";
            foreach (string raw in _lines)
            {
                string s = raw.Trim();
                if (s.Length == 0 || s[0] == ';' || s[0] == '#') continue;
                if (s[0] == '[' && s.EndsWith("]"))
                {
                    cur = s.Substring(1, s.Length - 2).Trim();
                    continue;
                }
                if (!cur.Equals(section, StringComparison.OrdinalIgnoreCase)) continue;
                int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                string k = s.Substring(0, eq).Trim();
                if (k.Equals(key, StringComparison.OrdinalIgnoreCase))
                    return s.Substring(eq + 1).Trim();
            }
            return def;
        }

        public int GetInt(string section, string key, int def)
        {
            int v;
            return int.TryParse(Get(section, key, ""), out v) ? v : def;
        }

        public bool GetBool(string section, string key, bool def)
        {
            string v = Get(section, key, "");
            if (v.Length == 0) return def;
            if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            return def;
        }

        public void Set(string section, string key, string value, bool spacedEquals = false)
        {
            string sep = spacedEquals ? " = " : "=";
            string cur = "";
            int secStart = -1;
            int secEnd = -1;

            for (int i = 0; i < _lines.Count; i++)
            {
                string s = _lines[i].Trim();
                if (s.Length > 0 && s[0] == '[' && s.EndsWith("]"))
                {
                    if (secStart >= 0 && secEnd < 0) secEnd = i;
                    cur = s.Substring(1, s.Length - 2).Trim();
                    if (cur.Equals(section, StringComparison.OrdinalIgnoreCase))
                        secStart = i;
                    continue;
                }
                if (secStart >= 0 && secEnd < 0)
                {
                    if (s.Length == 0 || s[0] == ';' || s[0] == '#') continue;
                    int eq = s.IndexOf('=');
                    if (eq > 0 && s.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    {
                        _lines[i] = key + sep + value;
                        return;
                    }
                }
            }

            if (secStart >= 0)
            {
                int ins = (secEnd >= 0) ? secEnd : _lines.Count;
                while (ins > secStart + 1 && _lines[ins - 1].Trim().Length == 0) ins--;
                _lines.Insert(ins, key + sep + value);
            }
            else
            {
                if (_lines.Count > 0 && _lines[_lines.Count - 1].Trim().Length > 0)
                    _lines.Add("");
                _lines.Add("[" + section + "]");
                _lines.Add(key + sep + value);
            }
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            foreach (string l in _lines) sb.Append(l).Append("\r\n");
            FileUtil.WriteAtomicText(path, sb.ToString(), _enc);
        }
    }

    public static class Game
    {
        /// <summary>
        /// Picture for the launcher's faint backdrop, read from the player's own installation at runtime (the open
        /// chronicle of the credits screen; it carries no localised text). Null if missing.
        /// </summary>
        public static System.Drawing.Bitmap LoadBackdrop(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir)) return null;
            foreach (var rel in new[] { @"IMAGES\SCREENS\S_CREDITS\BACK.BMP", @"IMAGES\SCREENS\S_SCRPLAY\BACK1.BMP" })
            {
                var p = Path.Combine(gameDir, rel);
                if (!File.Exists(p)) continue;
                try
                {
                    using (var fs = File.OpenRead(p))
                    using (var tmp = System.Drawing.Image.FromStream(fs))
                        return new System.Drawing.Bitmap(tmp);
                }
                catch (Exception) { }
            }
            return null;
        }

        public static string FindInstallDir(string preferredDir = null)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(preferredDir)) candidates.Add(preferredDir);
            candidates.Add(AppDomain.CurrentDomain.BaseDirectory);

            // GOG Registry (1207659252)
            TryAddReg(candidates, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\GOG.com\Games\1207659252", "path");
            TryAddReg(candidates, Registry.LocalMachine, @"SOFTWARE\GOG.com\Games\1207659252", "path");
            TryAddReg(candidates, Registry.CurrentUser, @"Software\Haemimont\Tzar", "Path");

            // Common paths
            candidates.Add(@"D:\Tzar");
            candidates.Add(@"C:\GOG Games\Tzar - The Burden of the Crown");
            candidates.Add(@"D:\GOG Games\Tzar - The Burden of the Crown");
            candidates.Add(@"C:\Program Files (x86)\GOG Galaxy\Games\Tzar - The Burden of the Crown");

            foreach (string dir in candidates)
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string clean = dir.TrimEnd('\\', '/');
                if (Check(clean) == null) return clean;
            }
            return null;
        }

        private static void TryAddReg(List<string> list, RegistryKey root, string subkey, string name)
        {
            try
            {
                using (var k = root.OpenSubKey(subkey))
                {
                    if (k == null) return;
                    object v = k.GetValue(name);
                    if (v is string && !string.IsNullOrEmpty((string)v)) list.Add((string)v);
                }
            }
            catch { }
        }

        /// <summary>Returns null if valid Tzar folder, else missing file description.</summary>
        public static string Check(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return L.T("Ordner existiert nicht.", "Folder does not exist.");
            string[] req = {
                "Tzar.exe",
                @"DATA\LAYOUT.INI",
                @"IMAGES\SCREENS\S_VIEW\SCREEN 1024 LEFT.BMP"
            };
            foreach (string r in req)
            {
                if (!File.Exists(Path.Combine(dir, r)))
                    return L.T("Fehlende Spieldatei: ", "Missing game file: ") + r;
            }
            return null;
        }
    }

    /// <summary>
    /// Widens the game's original 16-bit uncompressed SCREEN 1024 LEFT.BMP at runtime/install time
    /// without shipping any original game assets.
    /// </summary>
    public static class HudWidener
    {
        public static void Apply(string gameDir, int width)
        {
            string relBmp = @"IMAGES\SCREENS\S_VIEW\SCREEN 1024 LEFT.BMP";
            string relLay = @"DATA\LAYOUT.INI";
            string dstBmp = Path.Combine(gameDir, relBmp);
            string dstLay = Path.Combine(gameDir, relLay);
            string bakBmp = Path.Combine(gameDir, @"_HDPatch\backup\" + relBmp);
            string bakLay = Path.Combine(gameDir, @"_HDPatch\backup\" + relLay);

            // Source is always the pristine backup if present, else current file (if still 1024)
            string srcBmp = File.Exists(bakBmp) ? bakBmp : dstBmp;
            string srcLay = File.Exists(bakLay) ? bakLay : dstLay;

            if (width <= 1024)
            {
                if (File.Exists(bakBmp)) FileUtil.WriteAtomic(dstBmp, File.ReadAllBytes(bakBmp));
                if (File.Exists(bakLay)) FileUtil.WriteAtomic(dstLay, File.ReadAllBytes(bakLay));
                return;
            }

            // 1. Widen 16-bit BMP (1024x768 -> width x 768)
            byte[] raw = File.ReadAllBytes(srcBmp);
            if (raw.Length < 54 + 1024 * 768 * 2) return;
            int origW = BitConverter.ToInt32(raw, 18);
            int origH = BitConverter.ToInt32(raw, 22);
            short bpp = BitConverter.ToInt16(raw, 28);
            if (origW != 1024 || origH != 768 || bpp != 16) return;

            int newSize = 54 + width * origH * 2;
            byte[] outBuf = new byte[newSize];
            Buffer.BlockCopy(raw, 0, outBuf, 0, 54);
            Buffer.BlockCopy(BitConverter.GetBytes(newSize), 0, outBuf, 2, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(width), 0, outBuf, 18, 4);

            const int tileStart = 870;
            const int tileLen = 152; // 870..1022: 2 full baroque stone vine scrolls
            int extraPx = width - origW;

            for (int rowIdx = 0; rowIdx < origH; rowIdx++)
            {
                int topY = origH - 1 - rowIdx; // BMP is bottom-up
                int srcOff = 54 + rowIdx * origW * 2;
                int dstOff = 54 + rowIdx * width * 2;
                Buffer.BlockCopy(raw, srcOff, outBuf, dstOff, origW * 2);

                if (topY < 30)
                {
                    int rem = extraPx;
                    int writePx = origW;
                    while (rem > 0)
                    {
                        int take = Math.Min(rem, tileLen);
                        Buffer.BlockCopy(raw, srcOff + tileStart * 2, outBuf, dstOff + writePx * 2, take * 2);
                        writePx += take;
                        rem -= take;
                    }
                }
                else
                {
                    // Transparent color key 0x03E0 (RGB555 green)
                    int p = dstOff + origW * 2;
                    for (int x = 0; x < extraPx; x++)
                    {
                        outBuf[p++] = 0xE0;
                        outBuf[p++] = 0x03;
                    }
                }
            }
            FileUtil.WriteAtomic(dstBmp, outBuf);

            // 2. Update DATA\LAYOUT.INI [LAYOUT1024L] view width
            var lay = new IniFile(srcLay, Encoding.ASCII);
            int viewW = width - 150;
            lay.Set("LAYOUT1024L", "view", "150,30," + viewW + ",738", true);
            lay.Save(dstLay);
        }
    }

    public class Settings
    {
        public string ResolutionMode = "auto";   // auto, 1368x768, 1232x768, 1024x768
        public string DisplayMode = "borderless"; // borderless, fullscreen, windowed
        public string Renderer = "opengl";        // opengl, direct3d9, gdi
        public bool KeepAspect = true;
        public bool VSync = true;
        public int MaxFps = 60;                   // 60, 120, 0
        public string HudPosition = "left";       // left, right, bottom
        public bool HwCursor = false;

        public bool Sound = true;
        public bool Eax = true;
        public bool Music = true;
        public bool NatureSounds = true;
        public bool BuildingSounds = true;
        public bool UnitSounds = true;

        public bool SkipLogos = true;
        public bool SkipIntro = false;
        public bool DayNight = true;
        public bool Weather = false;
        public int ScrollSpeed = 2;
        public string LauncherLang = "auto";
        public bool UpdateCheck = true;
        public bool Sounds = true;                // launcher menu sounds

        public static int ResolveWidth(string mode, int screenW, int screenH)
        {
            if (mode == "1368x768") return 1368;
            if (mode == "1232x768") return 1232;
            if (mode == "1024x768") return 1024;
            // auto: pick aspect ratio matching monitor
            double aspect = (screenH > 0) ? (double)screenW / screenH : 1.777;
            if (aspect >= 1.68) return 1368; // 16:9
            if (aspect >= 1.50) return 1232; // 16:10
            return 1024;                     // 4:3
        }

        public static Settings Load(string gameDir)
        {
            var s = new Settings();
            string hdIniPath = Path.Combine(gameDir, "TzarHD.ini");
            string tzIniPath = Path.Combine(gameDir, "tzar.ini");
            string ddIniPath = Path.Combine(gameDir, "ddraw.ini");

            if (File.Exists(hdIniPath))
            {
                var hd = new IniFile(hdIniPath);
                s.ResolutionMode = hd.Get("Display", "Mode", s.ResolutionMode);
                s.DisplayMode = hd.Get("Display", "WindowMode", s.DisplayMode);
                s.Renderer = hd.Get("Display", "Renderer", s.Renderer);
                s.KeepAspect = hd.GetBool("Display", "KeepAspect", s.KeepAspect);
                s.VSync = hd.GetBool("Display", "VSync", s.VSync);
                s.MaxFps = hd.GetInt("Display", "MaxFps", s.MaxFps);
                s.HudPosition = hd.Get("Display", "HudPosition", s.HudPosition);
                s.SkipLogos = hd.GetBool("Fixes", "SkipLogos", s.SkipLogos);
                s.SkipIntro = hd.GetBool("Fixes", "SkipIntro", s.SkipIntro);
                s.LauncherLang = hd.Get("Launcher", "Language", s.LauncherLang);
                s.UpdateCheck = hd.GetBool("Launcher", "UpdateCheck", s.UpdateCheck);
                s.Sounds = hd.GetBool("Launcher", "Sounds", s.Sounds);
            }
            else if (File.Exists(ddIniPath))
            {
                var dd = new IniFile(ddIniPath);
                s.Renderer = dd.Get("ddraw", "renderer", s.Renderer);
                s.VSync = dd.GetBool("ddraw", "vsync", s.VSync);
            }

            if (File.Exists(tzIniPath))
            {
                var tz = new IniFile(tzIniPath);
                s.HwCursor = tz.GetBool("DEFAULTS", "HWCURSOR", s.HwCursor);
                s.DayNight = tz.GetBool("DEFAULTS", "DAYNIGHT", s.DayNight);
                s.Weather = tz.GetBool("DEFAULTS", "WEATHER", s.Weather);
                s.ScrollSpeed = Math.Max(1, Math.Min(5, tz.GetInt("DEFAULTS", "SCROLLSPEED", s.ScrollSpeed)));
                s.Sound = tz.GetBool("SOUND", "SOUND", s.Sound);
                s.Eax = tz.GetBool("SOUND", "EAX", s.Eax);
                s.Music = tz.GetBool("SOUND", "MUSIC", s.Music);
                s.NatureSounds = tz.GetBool("SOUND", "PLAYNATURESOUNDS", s.NatureSounds);
                s.BuildingSounds = tz.GetBool("SOUND", "PLAYBUILDINGSOUNDS", s.BuildingSounds);
                s.UnitSounds = tz.GetBool("SOUND", "PLAYUNITSOUNDS", s.UnitSounds);
            }
            return s;
        }

        public void ApplyToGame(string gameDir, int screenW, int screenH)
        {
            int width = ResolveWidth(ResolutionMode, screenW, screenH);
            string layout = "LAYOUT1024L";
            if (width == 1024)
            {
                if (HudPosition == "right") layout = "LAYOUT1024R";
                else if (HudPosition == "bottom") layout = "LAYOUT1024H";
            }

            // 1. TzarHD.ini (read by wsock32.dll + Launcher)
            var hd = new IniFile(Path.Combine(gameDir, "TzarHD.ini"));
            hd.Set("Display", "Mode", ResolutionMode);
            hd.Set("Display", "Width", width.ToString());
            hd.Set("Display", "Height", "768");
            hd.Set("Display", "WindowMode", DisplayMode);
            hd.Set("Display", "Renderer", Renderer);
            hd.Set("Display", "KeepAspect", KeepAspect ? "1" : "0");
            hd.Set("Display", "VSync", VSync ? "1" : "0");
            hd.Set("Display", "MaxFps", MaxFps.ToString());
            hd.Set("Display", "HudPosition", HudPosition);
            hd.Set("Fixes", "SkipConfigCheck", "1");
            hd.Set("Fixes", "SkipLogos", SkipLogos ? "1" : "0");
            hd.Set("Fixes", "SkipIntro", SkipIntro ? "1" : "0");
            hd.Set("Launcher", "Language", LauncherLang);
            hd.Set("Launcher", "UpdateCheck", UpdateCheck ? "1" : "0");
            hd.Set("Launcher", "Sounds", Sounds ? "1" : "0");
            hd.Save(Path.Combine(gameDir, "TzarHD.ini"));

            // 2. ddraw.ini (cnc-ddraw)
            var dd = new IniFile(Path.Combine(gameDir, "ddraw.ini"));
            dd.Set("ddraw", "fullscreen", DisplayMode == "fullscreen" ? "true" : (DisplayMode == "borderless" ? "true" : "false"));
            dd.Set("ddraw", "windowed", DisplayMode == "windowed" ? "true" : "false");
            dd.Set("ddraw", "border", DisplayMode == "windowed" ? "true" : "false");
            dd.Set("ddraw", "maintas", KeepAspect ? "true" : "false");
            dd.Set("ddraw", "renderer", Renderer);
            dd.Set("ddraw", "vsync", VSync ? "true" : "false");
            dd.Set("ddraw", "maxfps", MaxFps.ToString());
            dd.Set("ddraw", "resolutions", "2");
            dd.Set("ddraw", "inject_resolution", width > 1024 ? (width + "x768") : "");
            dd.Set("Tzar", "adjmouse", "true");
            dd.Set("Tzar_", "adjmouse", "true");
            dd.Save(Path.Combine(gameDir, "ddraw.ini"));

            // 3. tzar.ini
            var tz = new IniFile(Path.Combine(gameDir, "tzar.ini"));
            tz.Set("DEFAULTS", "LAYOUT", layout);
            tz.Set("DEFAULTS", "HWCURSOR", HwCursor ? "1" : "0");
            tz.Set("DEFAULTS", "SCROLLSPEED", ScrollSpeed.ToString());
            tz.Set("DEFAULTS", "WEATHER", Weather ? "1" : "0");
            tz.Set("DEFAULTS", "DAYNIGHT", DayNight ? "1" : "0");
            tz.Set("VIDEO", "DIRECTXDEVICE", "0");
            tz.Set("SOUND", "USEDIRECTSOUND", "1");
            tz.Set("SOUND", "SOUNDDEVICE", "0");
            tz.Set("SOUND", "SOUNDDEVICEDX", "0");
            tz.Set("SOUND", "SOUNDDEVICEMIDI", "0");
            tz.Set("SOUND", "SOUND", Sound ? "1" : "0");
            tz.Set("SOUND", "EAX", Eax ? "1" : "0");
            tz.Set("SOUND", "USE3DMIXER", Eax ? "1" : "0");
            tz.Set("SOUND", "CDAUDIO", "0");
            tz.Set("SOUND", "MUSIC", Music ? "1" : "0");
            tz.Set("SOUND", "STARTSONG", "1");
            tz.Set("SOUND", "ENDSONG", "10");
            tz.Set("SOUND", "PLAYNATURESOUNDS", NatureSounds ? "1" : "0");
            tz.Set("SOUND", "PLAYBUILDINGSOUNDS", BuildingSounds ? "1" : "0");
            tz.Set("SOUND", "PLAYUNITSOUNDS", UnitSounds ? "1" : "0");
            tz.Set("SETUP", "DONESETUP", "1");
            tz.Save(Path.Combine(gameDir, "tzar.ini"));

            // 4. Widen or restore HUD BMP + DATA\LAYOUT.INI
            HudWidener.Apply(gameDir, width);
        }
    }
}
