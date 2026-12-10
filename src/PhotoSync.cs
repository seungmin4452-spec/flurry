using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media.Imaging;

namespace Flurry
{
    /// <summary>
    /// Keeps the present photos in step with the "photos" release on GitHub, so new photos don't need
    /// a new build: whatever is attached to that release is downloaded into %LOCALAPPDATA%\Flurry\photos
    /// and anything removed from it is removed here too. Formats GDI+ can't read (WebP, HEIC, ...) are
    /// converted to PNG on the way in. The release must be marked as a pre-release, or it would become
    /// "latest" and the update check would read its tag as a version.
    /// </summary>
    static class PhotoSync
    {
        public const string Tag = "photos";
        static string Api { get { return "https://api.github.com/repos/" + Updater.Repo + "/releases/tags/" + Tag; } }

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Flurry\photos"); }
        }

        static int busy;

        /// <summary>
        /// ETag of the last release listing fully synced. Asking with it gets a 304 when nothing changed,
        /// which GitHub doesn't count against the 60-an-hour limit for anonymous requests, so checking
        /// often is cheap even for many copies behind one IP.
        /// </summary>
        static string etag;

        /// <summary>Syncs on a worker thread; does nothing if a sync is already running.</summary>
        public static void SyncAsync()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Sync(); } catch { /* offline or rate-limited: try again later */ }
                finally { busy = 0; }
            });
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "Flurry-photos/" + Installer.Version;
            return c;
        }

        static void Sync()
        {
            // Remote list: local file name -> download url, size, upload time.
            var remote = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);
            string json = null, tag = null;
            using (var c = Client())
            {
                c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                if (etag != null) c.Headers[HttpRequestHeader.IfNoneMatch] = etag;
                try
                {
                    json = c.DownloadString(Api);
                    tag = c.ResponseHeaders[HttpResponseHeader.ETag];
                }
                catch (WebException e)
                {
                    var r = e.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.NotModified) return; // nothing changed
                    if (r == null || r.StatusCode != HttpStatusCode.NotFound) throw;
                    // No "photos" release: nothing to show from GitHub, so drop the cache below.
                }
            }
            if (json != null)
            {
                int a = json.IndexOf("\"assets\"", StringComparison.Ordinal);
                if (a < 0) return; // not the answer we expected; leave the cache alone
                foreach (Match m in Regex.Matches(json.Substring(a),
                    "\"size\"\\s*:\\s*(\\d+).*?\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Singleline))
                {
                    string url = m.Groups[2].Value;
                    string name = Safe(Uri.UnescapeDataString(url.Substring(url.LastIndexOf('/') + 1)));
                    if (name.Length == 0 || !IsImageName(name)) continue;
                    var asset = new Asset { Url = url, Size = long.Parse(m.Groups[1].Value) };
                    var d = Regex.Match(m.Value, "\"created_at\"\\s*:\\s*\"([^\"]+)\"");
                    DateTime when;
                    if (d.Success && DateTime.TryParse(d.Groups[1].Value, CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when))
                        asset.Uploaded = when;
                    remote[name] = asset;
                }
            }

            Directory.CreateDirectory(Dir);
            // Local files are named "<remote name>" or "<remote name>.png" (converted), with a size
            // marker file "<remote name>.size" so a replaced upload with the same name is fetched again.
            foreach (var f in Directory.GetFiles(Dir))
            {
                string n = Path.GetFileName(f);
                string key = Key(n);
                if (key == null || !remote.ContainsKey(key)) TryDelete(f);
            }
            foreach (var kv in remote)
            {
                string sizeFile = Path.Combine(Dir, kv.Key + ".size");
                string have = File.Exists(sizeFile) ? File.ReadAllText(sizeFile).Trim() : null;
                if (have != kv.Value.Size.ToString() || Local(kv.Key) == null)
                {
                    Download(kv.Key, kv.Value.Url);
                    File.WriteAllText(sizeFile, kv.Value.Size.ToString());
                }
                // The photo's file time is when it was uploaded to the release, so Photos() can tell
                // which ones are new.
                string local = Local(kv.Key);
                if (local != null && kv.Value.Uploaded.HasValue)
                    try { File.SetLastWriteTimeUtc(local, kv.Value.Uploaded.Value); } catch { }
            }
            etag = tag; // only once everything is in place, so a failed download is retried next time
        }

        class Asset
        {
            public string Url;
            public long Size;
            public DateTime? Uploaded;
        }

        static void Download(string name, string url)
        {
            string tmp = Path.Combine(Dir, name + ".part");
            using (var c = Client()) c.DownloadFile(url, tmp);
            foreach (var old in new[] { Path.Combine(Dir, name), Path.Combine(Dir, name + ".png") }) TryDelete(old);

            if (ReadableByGdi(tmp)) { File.Move(tmp, Path.Combine(Dir, name)); return; }
            try
            {
                BitmapFrame frame;
                using (var s = File.OpenRead(tmp))
                    frame = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(frame);
                string png = Path.Combine(Dir, name + ".png.part");
                using (var s = File.Create(png)) enc.Save(s);
                File.Move(png, Path.Combine(Dir, name + ".png"));
            }
            finally { TryDelete(tmp); }
        }

        static bool ReadableByGdi(string path)
        {
            try { using (var img = Image.FromFile(path)) return img.Width > 0; }
            catch { return false; }
        }

        /// <summary>The photo file for a remote name, or null if it hasn't been downloaded.</summary>
        static string Local(string name)
        {
            foreach (var p in new[] { Path.Combine(Dir, name), Path.Combine(Dir, name + ".png") })
                if (File.Exists(p)) return p;
            return null;
        }

        /// <summary>Which remote name a local file belongs to (null for leftovers like ".part").</summary>
        static string Key(string file)
        {
            if (file.EndsWith(".part", StringComparison.OrdinalIgnoreCase)) return null;
            if (file.EndsWith(".size", StringComparison.OrdinalIgnoreCase)) return file.Substring(0, file.Length - 5);
            if (file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                string inner = file.Substring(0, file.Length - 4); // "a.webp.png" was converted from "a.webp"
                if (IsImageName(inner)) return inner;
            }
            return IsImageName(file) ? file : null;
        }

        static readonly string[] imageExts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".heic", ".heif", ".tif", ".tiff", ".jfif" };

        static bool IsImageName(string n)
        {
            string ext = Path.GetExtension(n).ToLowerInvariant();
            return Array.IndexOf(imageExts, ext) >= 0;
        }

        static string Safe(string n)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            return n.Trim();
        }

        static void TryDelete(string f)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }

        /// <summary>
        /// Downloaded photos ready to show (finished files only). With <paramref name="since"/>, only
        /// those uploaded to the release at or after that time.
        /// </summary>
        public static List<string> Photos(DateTime? since = null)
        {
            var l = new List<string>();
            try
            {
                if (!Directory.Exists(Dir)) return l;
                foreach (var f in Directory.GetFiles(Dir))
                {
                    string n = Path.GetFileName(f);
                    if (n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".size", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!IsImageName(n)) continue;
                    if (since.HasValue && File.GetLastWriteTimeUtc(f) < since.Value.ToUniversalTime()) continue;
                    l.Add(f);
                }
            }
            catch { }
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }
    }
}
