// The "Check for updates" and "Download and install" buttons. Nothing here runs unless one of them is pressed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PCMonitor
{
    public static class Updates
    {
        public const string Repo = AppInfo.Repo;
        const string Page = "https://github.com/" + Repo + "/releases/latest", FolderPrefix = AppInfo.Id + "-update-", FilePrefix = AppInfo.Id + "-Setup-";
        const long MaxBytes = 200L * 1024 * 1024;

        public static string Version { get { return Short(Assembly.GetExecutingAssembly().GetName().Version); } }

        // 1.0 rather than 1.0.0. Release tags and installer file names use the same form.
        static string Short(Version v) { return v.ToString(v.Build > 0 ? 3 : 2); }

        // Url is a page to open by hand. CanInstall means Install will accept this result.
        public class Result
        {
            public string Text, Url;
            public bool CanInstall { get { return Installer != null; } }
            internal string Installer;
            public string FileName { get; internal set; }
        }

        // Replaced by the tests.
        internal static Func<HttpMessageHandler> Handler = () => new HttpClientHandler { AllowAutoRedirect = false };
        internal static Action<string> Launch = path => Explorer(path);

        // An open handle on the checked installer. While it is held, no other program can change or swap the file.
        static FileStream held;

        // ---------------------------------------------------------------- check

        public static async Task<Result> Check()
        {
            if (Repo.Length == 0) return new Result { Text = "There is no public download page yet. You have version " + Version + "." };
            try
            {
                using (var http = Client())
                using (var reply = await Get(http, "https://api.github.com/repos/" + Repo + "/releases/latest").ConfigureAwait(false))
                {
                    if (reply.StatusCode == HttpStatusCode.NotFound) return new Result { Text = "Nothing has been released yet. You have version " + Version + "." };
                    reply.EnsureSuccessStatusCode();
                    return Compare(await reply.Content.ReadAsStringAsync().ConfigureAwait(false), Version);
                }
            }
            catch { return new Result { Text = "The update check did not get an answer. Try again later." }; }
        }

        // Only the version tag is taken from GitHub's answer. Every address is built here, so the answer can't point elsewhere.
        public static Result Compare(string json, string current)
        {
            var release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            string tag = Convert.ToString(release["tag_name"]);
            Version newest = Parse(tag);
            if (newest == null) return new Result { Text = "The newest release has a version number this app can't compare. You have " + current + ".", Url = Page };
            if (!IsNewer(tag, current)) return new Result { Text = "You have the newest version, " + current + "." };

            string name = Short(newest);
            var result = new Result { Text = "Version " + name + " is available. You have " + current + ".", Url = Page };
            if (tag == "v" + name)
            {
                result.FileName = FilePrefix + name + ".exe";
                result.Installer = "https://github.com/" + Repo + "/releases/download/" + tag + "/" + result.FileName;
            }
            return result;
        }

        public static bool IsNewer(string tag, string current)
        {
            Version a = Parse(tag), b = Parse(current);
            return a != null && b != null && a > b;
        }

        // Accepts "v3.1", "3.1.0" and "3.1.0-beta". Missing parts count as zero, so 3.1 and 3.1.0 are equal.
        static Version Parse(string text)
        {
            var m = Regex.Match(text ?? "", @"^\s*[vV]?(\d{1,6})\.(\d{1,6})(?:\.(\d{1,6}))?(?![\d.])");
            return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0) : null;
        }

        // ---------------------------------------------------------------- download and install

        // Downloads the installer, compares it with the checksum published beside it, and opens it only if they match.
        // Returns the text to show. The percent callback can arrive on any thread.
        public static async Task<string> Install(Result update, Action<int> percent)
        {
            if (update == null || !update.CanInstall) return "There is nothing to install.";
            string file = null;
            bool keep = false;
            try
            {
                CleanUp();
                using (var http = Client())
                {
                    string expected;
                    using (var reply = await Get(http, update.Installer + ".sha256").ConfigureAwait(false))
                    {
                        if (reply.StatusCode == HttpStatusCode.NotFound) return "This release has no checksum to compare with, so nothing was downloaded.";
                        reply.EnsureSuccessStatusCode();
                        if (reply.Content.Headers.ContentLength > 4096) return BadChecksum;
                        expected = ReadChecksum(await reply.Content.ReadAsStringAsync().ConfigureAwait(false), update.FileName);
                        if (expected == null) return BadChecksum;
                    }

                    string folder = Path.Combine(Path.GetTempPath(), FolderPrefix + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(folder);
                    file = Path.Combine(folder, update.FileName);
                    using (var reply = await Get(http, update.Installer).ConfigureAwait(false))
                    {
                        reply.EnsureSuccessStatusCode();
                        await Save(reply, file, percent).ConfigureAwait(false);
                    }

                    var check = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                    string actual;
                    using (var sha = SHA256.Create()) actual = BitConverter.ToString(sha.ComputeHash(check)).Replace("-", "");
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        check.Dispose();
                        return "The download doesn't match its published checksum, so it was deleted and not opened. Your current version is unchanged.";
                    }
                    if (held != null) held.Dispose();
                    held = check;
                    keep = true;
                    Launch(file);
                    return "The download matches its checksum. The installer is opening.";
                }
            }
            catch { return keep ? "The installer could not be opened. Use the download page instead." : "The download did not finish. Your current version is unchanged. Try again later."; }
            finally { if (!keep && file != null) Remove(file); }
        }

        const string BadChecksum = "This release's checksum can't be read, so nothing was downloaded.";

        // One line in the usual form: the checksum, two characters, then the file's name.
        internal static string ReadChecksum(string text, string fileName)
        {
            var m = Regex.Match((text ?? "").Trim(), @"\A([0-9a-fA-F]{64}) [ *](\S+)\z");
            return m.Success && m.Groups[2].Value == fileName ? m.Groups[1].Value : null;
        }

        static async Task Save(HttpResponseMessage reply, string file, Action<int> percent)
        {
            long total = reply.Content.Headers.ContentLength ?? 0, done = 0;
            int shown = -1;
            using (var from = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    // HttpClient's own time limit stops at the headers, so a stalled download needs one here.
                    var read = from.ReadAsync(buffer, 0, buffer.Length);
                    if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(30))).ConfigureAwait(false) != read) throw new TimeoutException();
                    int n = await read.ConfigureAwait(false);
                    if (n == 0) break;
                    if ((done += n) > MaxBytes) throw new IOException("Too large");
                    await to.WriteAsync(buffer, 0, n).ConfigureAwait(false);
                    int now = total > 0 ? (int)Math.Min(100, done * 100 / total) : 0;
                    if (now != shown && percent != null) percent(shown = now);
                }
            }
        }

        // ---------------------------------------------------------------- network

        static HttpClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var http = new HttpClient(Handler()) { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Id + "/" + Version);
            return http;
        }

        // GitHub sends downloads on to its own storage. Each step must be HTTPS and stay with GitHub.
        static async Task<HttpResponseMessage> Get(HttpClient http, string address)
        {
            var uri = new Uri(address);
            for (int step = 0; step < 6; step++)
            {
                if (!Trusted(uri)) throw new HttpRequestException("Unexpected address");
                var reply = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                int code = (int)reply.StatusCode;
                if (code < 300 || code > 399) return reply;
                Uri next = reply.Headers.Location;
                reply.Dispose();
                if (next == null) break;
                uri = new Uri(uri, next);
            }
            throw new HttpRequestException("Too many redirects");
        }

        internal static bool Trusted(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
                && (uri.Host == "github.com" || uri.Host == "api.github.com" || uri.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));
        }

        // ---------------------------------------------------------------- opening things

        public static void Open(string url)
        {
            if (url == null || !url.StartsWith("https://github.com/", StringComparison.Ordinal)) return;
            try { Explorer(url); } catch { }
        }

        // Through Explorer, so that the browser or installer doesn't inherit admin rights. Windows then asks before the installer runs.
        static void Explorer(string target)
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (Process.Start(new ProcessStartInfo(explorer, "\"" + target + "\"") { UseShellExecute = false })) { }
        }

        static void Remove(string file)
        {
            try { File.Delete(file); } catch { }
            try { Directory.Delete(Path.GetDirectoryName(file)); } catch { }
        }

        // Installers left from earlier updates.
        static void CleanUp()
        {
            try
            {
                foreach (string folder in Directory.GetDirectories(Path.GetTempPath(), FolderPrefix + "*"))
                    foreach (string file in Directory.GetFiles(folder, FilePrefix + "*.exe")) Remove(file);
            }
            catch { }
        }
    }
}
