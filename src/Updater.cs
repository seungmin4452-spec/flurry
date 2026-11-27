using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace Flurry
{
    /// <summary>
    /// Checks GitHub Releases for a newer Flurry and installs it on request: downloads the release's
    /// FlurrySetup.exe next to the installed app and runs it with /update, which replaces the app
    /// and starts the new version.
    /// </summary>
    static class Updater
    {
        public const string Repo = "seungmin4452-spec/flurry";
        public static string ReleasesPage { get { return "https://github.com/" + Repo + "/releases/latest"; } }
        static string LatestApi { get { return "https://api.github.com/repos/" + Repo + "/releases/latest"; } }
        static string DownloadUrl { get { return "https://github.com/" + Repo + "/releases/latest/download/FlurrySetup.exe"; } }

        /// <summary>Where the downloaded installer is put (deleted again by the next start).</summary>
        public static string Downloaded
        {
            get { return Path.Combine(Path.GetDirectoryName(Installer.Exe), "Flurry-update.exe"); }
        }

        static WebClient Client()
        {
            // Builds without a target-framework attribute default to old TLS; GitHub needs 1.2+.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "Flurry-updater/" + Installer.Version;
            return c;
        }

        /// <summary>Latest released version ("1.2.0"), or null if it can't be found.</summary>
        public static string LatestVersion()
        {
            using (var c = Client())
            {
                c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                string json = c.DownloadString(LatestApi);
                var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9]+(\\.[0-9]+){1,3})\"");
                return m.Success ? m.Groups[1].Value : null;
            }
        }

        public static bool IsNewer(string latest)
        {
            Version a, b;
            return latest != null && Version.TryParse(latest, out a) && Version.TryParse(Installer.Version, out b) && a > b;
        }

        /// <summary>Checks on a worker thread; calls back (on that thread) with a newer version, or null.</summary>
        public static void CheckAsync(Action<string> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string found = null;
                try { string v = LatestVersion(); if (IsNewer(v)) found = v; } catch { /* offline: try later */ }
                done(found);
            });
        }

        /// <summary>Downloads the new installer and runs it. Throws if anything goes wrong.</summary>
        public static void DownloadAndInstall()
        {
            string dst = Downloaded;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            string tmp = dst + ".part";
            using (var c = Client()) c.DownloadFile(DownloadUrl, tmp);

            // A sanity check that we got a Windows program, not an error page.
            var head = new byte[2];
            using (var f = File.OpenRead(tmp)) f.Read(head, 0, 2);
            if (new FileInfo(tmp).Length < 30000 || head[0] != 'M' || head[1] != 'Z')
            {
                File.Delete(tmp);
                throw new InvalidDataException("받은 파일이 올바른 설치 파일이 아니에요.");
            }
            if (File.Exists(dst)) File.Delete(dst);
            File.Move(tmp, dst);
            Process.Start(new ProcessStartInfo(dst, "/update") { UseShellExecute = false });
        }

        /// <summary>Removes the installer left over from the last update.</summary>
        public static void CleanUp()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int i = 0; i < 10; i++)
                {
                    try
                    {
                        if (File.Exists(Downloaded)) File.Delete(Downloaded);
                        if (File.Exists(Downloaded + ".part")) File.Delete(Downloaded + ".part");
                        return;
                    }
                    catch { Thread.Sleep(1000); } // the updater may still be exiting
                }
            });
        }
    }
}
