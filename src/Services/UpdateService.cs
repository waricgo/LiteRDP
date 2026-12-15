using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;

namespace LiteRDP.Services
{
    public sealed class UpdateCheckResult
    {
        public bool UpdateAvailable { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestTag { get; set; }
        public string ReleaseUrl { get; set; }
    }

    /// <summary>
    /// Проверка обновлений на GitHub Releases строго по запросу пользователя (без фоновой активности).
    /// </summary>
    public static class UpdateService
    {
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/waricgo/LiteRDP/releases/latest";
        private const string FallbackReleasesPage = "https://github.com/waricgo/LiteRDP/releases/latest";

        public static string GetCurrentVersionString()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null) return "1.3.5";
            return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
        }

        public static bool IsSafeReleaseUrl(string url)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return false;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (!uri.IsDefaultPort)
            {
                return false;
            }
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }
            if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string path = uri.AbsolutePath ?? "";
            return path.Equals("/waricgo/LiteRDP/releases", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/waricgo/LiteRDP/releases/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Возвращает > 0, если latestTag новее currentVersion; 0 если равны; < 0 если старее.
        /// </summary>
        public static int CompareVersions(string currentVersion, string latestTag)
        {
            Version cur = ParseLooseVersion(currentVersion);
            Version lat = ParseLooseVersion(latestTag);
            return lat.CompareTo(cur);
        }

        private static Version ParseLooseVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new Version(0, 0, 0, 0);
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1);
            }
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);

            string[] parts = s.Split('.');
            int major = 0, minor = 0, build = 0, rev = 0;
            if (parts.Length > 0) int.TryParse(parts[0], out major);
            if (parts.Length > 1) int.TryParse(parts[1], out minor);
            if (parts.Length > 2) int.TryParse(parts[2], out build);
            if (parts.Length > 3) int.TryParse(parts[3], out rev);
            return new Version(major, minor, build, rev);
        }

        public static void CheckLatestReleaseAsync(Action<UpdateCheckResult, Exception> callback)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // TLS 1.2 (3072) обязателен для GitHub API на .NET Framework 4.x.
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
                    req.Method = "GET";
                    req.UserAgent = "LiteRDP/" + GetCurrentVersionString();
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 8000;
                    req.ReadWriteTimeout = 8000;

                    string json;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream stream = resp.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream))
                    {
                        json = reader.ReadToEnd();
                    }

                    Match mTag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                    Match mUrl = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+)\"");

                    string latestTag = mTag.Success ? mTag.Groups[1].Value : "";
                    string htmlUrl = mUrl.Success ? mUrl.Groups[1].Value : FallbackReleasesPage;
                    if (!IsSafeReleaseUrl(htmlUrl))
                    {
                        htmlUrl = FallbackReleasesPage;
                    }
                    string current = GetCurrentVersionString();

                    UpdateCheckResult result = new UpdateCheckResult
                    {
                        CurrentVersion = current,
                        LatestTag = string.IsNullOrEmpty(latestTag) ? ("v" + current) : latestTag,
                        ReleaseUrl = htmlUrl,
                        UpdateAvailable = !string.IsNullOrEmpty(latestTag) && CompareVersions(current, latestTag) > 0
                    };
                    if (callback != null) callback(result, null);
                }
                catch (Exception ex)
                {
                    if (callback != null) callback(null, ex);
                }
            });
        }
    }
}
