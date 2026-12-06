using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace SuperBattery.Setup
{
    /// <summary>
    /// Checks GitHub Releases for a newer SuperBattery.exe, downloads it, verifies its SHA-256 (SHA256SUMS.txt, shared
    /// with the Mac archive) and installs it.
    /// </summary>
    internal static class Updater
    {
        public const string ChecksumsName = "SHA256SUMS.txt";

        public sealed class ReleaseInfo
        {
            public Version Version;
            public string Tag;
            public string ExeUrl;
            public string ChecksumsUrl;
        }

        private static WebClient NewClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = AppInfo.Name + "/" + AppInfo.VersionText;
            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return wc;
        }

        public static ReleaseInfo GetLatest()
        {
            using (var wc = NewClient())
            {
                var json = wc.DownloadString(AppInfo.LatestReleaseApi);
                var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
                var tag = d.TryGetValue("tag_name", out var t) ? t as string ?? "" : "";
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) throw new InvalidDataException("Unexpected release tag: " + tag);

                var info = new ReleaseInfo { Version = version, Tag = tag };
                if (d.TryGetValue("assets", out var assets) && assets is IEnumerable list)
                {
                    foreach (var a in list.OfType<Dictionary<string, object>>())
                    {
                        var name = a.TryGetValue("name", out var n) ? n as string : null;
                        var url = a.TryGetValue("browser_download_url", out var u) ? u as string : null;
                        if (string.Equals(name, AppInfo.ExeName, StringComparison.OrdinalIgnoreCase)) info.ExeUrl = url;
                        else if (string.Equals(name, ChecksumsName, StringComparison.OrdinalIgnoreCase)) info.ChecksumsUrl = url;
                    }
                }
                if (info.ExeUrl == null) throw new InvalidDataException("Release " + tag + " has no " + AppInfo.ExeName);
                return info;
            }
        }

        public static bool IsNewer(ReleaseInfo r) =>
            r != null && r.Version > new Version(AppInfo.Version.Major, AppInfo.Version.Minor, Math.Max(0, AppInfo.Version.Build));

        /// <summary>The checksum listed for <paramref name="fileName"/> in a SHA256SUMS.txt ("&lt;sha256&gt;  name" lines), or null.</summary>
        public static string ExpectedHash(string checksums, string fileName)
        {
            foreach (var line in checksums.Split('\n'))
            {
                var fields = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length >= 2 && string.Equals(fields[fields.Length - 1].TrimStart('*'), fileName, StringComparison.OrdinalIgnoreCase))
                    return fields[0].ToLowerInvariant();
            }
            return null;
        }

        /// <summary>Downloads and verifies the new exe, then starts it in install mode (it stops this instance and restarts).</summary>
        public static void DownloadAndInstall(ReleaseInfo r)
        {
            var dir = Path.Combine(Path.GetTempPath(), AppInfo.Name + "-update");
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, AppInfo.Name + "-" + r.Version.ToString(3) + ".exe");
            using (var wc = NewClient())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/octet-stream";
                wc.DownloadFile(r.ExeUrl, exe);
                if (r.ChecksumsUrl != null)
                {
                    var expected = ExpectedHash(wc.DownloadString(r.ChecksumsUrl), AppInfo.ExeName);
                    if (expected != null && expected != Sha256(exe))
                    {
                        File.Delete(exe);
                        throw new InvalidDataException("SHA-256 mismatch for the downloaded file");
                    }
                }
            }
            Process.Start(new ProcessStartInfo(exe, "--install") { UseShellExecute = false, WorkingDirectory = dir });
        }

        public static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }
    }
}
