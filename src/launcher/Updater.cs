using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace TzarHD
{
    public class UpdateResult
    {
        public bool Available;
        public string LatestVersion;
        public string DownloadUrl;
        public string ExpectedSha256;
        public string PageUrl;
        public string Error;
    }

    public static class Updater
    {
        public static UpdateResult Check()
        {
            var res = new UpdateResult();
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                string url = Environment.GetEnvironmentVariable("TZARHD_UPDATE_URL");
                if (string.IsNullOrEmpty(url))
                    url = "https://api.github.com/repos/" + AppInfo.RepoOwner + "/" + AppInfo.RepoName + "/releases/latest";

                string json = DownloadString(url);
                var ser = new JavaScriptSerializer();
                var obj = ser.Deserialize<Dictionary<string, object>>(json);
                if (obj == null) { res.Error = "Invalid JSON"; return res; }
                if (obj.ContainsKey("draft") && Convert.ToBoolean(obj["draft"])) return res;
                if (obj.ContainsKey("prerelease") && Convert.ToBoolean(obj["prerelease"])) return res;

                string tag = obj.ContainsKey("tag_name") ? Convert.ToString(obj["tag_name"]) : "";
                string ver = tag.TrimStart('v', 'V');
                res.LatestVersion = ver;
                res.PageUrl = obj.ContainsKey("html_url") ? Convert.ToString(obj["html_url"]) : "";
                if (!IsNewer(ver, AppInfo.Version)) return res;

                string body = obj.ContainsKey("body") ? Convert.ToString(obj["body"]) : "";
                string shaUrl = null;
                if (obj.ContainsKey("assets") && obj["assets"] is object[])
                {
                    foreach (object a in (object[])obj["assets"])
                    {
                        var ad = a as Dictionary<string, object>;
                        if (ad == null) continue;
                        string name = ad.ContainsKey("name") ? Convert.ToString(ad["name"]) : "";
                        string dl = ad.ContainsKey("browser_download_url") ? Convert.ToString(ad["browser_download_url"]) : "";
                        if (name.Equals(AppInfo.SetupExeName, StringComparison.OrdinalIgnoreCase)) res.DownloadUrl = dl;
                        else if (name.Equals(AppInfo.SetupExeName + ".sha256", StringComparison.OrdinalIgnoreCase)) shaUrl = dl;
                    }
                }

                if (!string.IsNullOrEmpty(shaUrl))
                {
                    string s = DownloadString(shaUrl).Trim();
                    var m = Regex.Match(s, @"\b([0-9A-Fa-f]{64})\b");
                    if (m.Success) res.ExpectedSha256 = m.Groups[1].Value.ToUpperInvariant();
                }
                else if (!string.IsNullOrEmpty(body))
                {
                    var m = Regex.Match(body, @"SHA-?256[^\r\n]*?\b([0-9A-Fa-f]{64})\b", RegexOptions.IgnoreCase);
                    if (m.Success) res.ExpectedSha256 = m.Groups[1].Value.ToUpperInvariant();
                }

                res.Available = true;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            return res;
        }

        public static string DownloadAndLaunchSetup(UpdateResult upd, string gameDir)
        {
            if (string.IsNullOrEmpty(upd.DownloadUrl) || string.IsNullOrEmpty(upd.ExpectedSha256))
                return L.T("Kein geprüftes Setup-Paket gefunden.", "No verified setup asset found.");

            string tmpDir = Path.Combine(Path.GetTempPath(), "TzarHD_Update");
            Directory.CreateDirectory(tmpDir);
            string dst = Path.Combine(tmpDir, AppInfo.SetupExeName);

            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "TzarHD-Launcher/" + AppInfo.Version);
                wc.DownloadFile(upd.DownloadUrl, dst);
            }
            FileUtil.Unblock(dst);

            string actual = FileUtil.Sha256Hex(dst);
            if (!actual.Equals(upd.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(dst); } catch { }
                return L.T("SHA-256-Prüfsumme stimmt nicht überein.", "SHA-256 checksum mismatch.");
            }

            int pid = Process.GetCurrentProcess().Id;
            string args = "/install /silent /restart /waitpid=" + pid + " /dir=\"" + gameDir + "\"";
            Process.Start(new ProcessStartInfo(dst, args) { UseShellExecute = true });
            return null;
        }

        private static string DownloadString(string url)
        {
            if (url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                string path = new Uri(url).LocalPath;
                return File.ReadAllText(path);
            }
            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "TzarHD-Launcher/" + AppInfo.Version);
                return wc.DownloadString(url);
            }
        }

        private static bool IsNewer(string remote, string local)
        {
            Version vr, vl;
            if (!Version.TryParse(remote, out vr)) return false;
            if (!Version.TryParse(local, out vl)) return false;
            return vr > vl;
        }
    }
}
