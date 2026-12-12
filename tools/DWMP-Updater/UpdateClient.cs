using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Dwmp.Updater
{
    internal static class UpdateClient
    {
        private const int TimeoutMilliseconds = 30000;
        private const string UserAgent = "DWMP-Updater/1.0 (+https://github.com/hegoleg/dwmp-steam-mod)";

        public static UpdateManifest FetchManifest(string manifestUrl)
        {
            Uri uri;
            if (!Uri.TryCreate(manifestUrl, UriKind.Absolute, out uri))
            {
                throw new ManifestException("Invalid manifest URL: " + manifestUrl);
            }
            if (uri.Scheme != Uri.UriSchemeHttp &&
                uri.Scheme != Uri.UriSchemeHttps &&
                uri.Scheme != Uri.UriSchemeFile)
            {
                throw new ManifestException("Unsupported manifest URL scheme: " + uri.Scheme);
            }

            string requestUrl = AddCacheBuster(uri.AbsoluteUri);
            string text = DownloadString(requestUrl, uri);
            return UpdateManifest.Parse(text, uri);
        }

        public static void DownloadFile(string url, string destination, IProgress<int> progress)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                throw new ManifestException("Invalid update download URL: " + url);
            }

            string requestUrl = AddCacheBuster(uri.AbsoluteUri);
            Uri requestUri = new Uri(requestUrl);

            using (TimeoutWebClient client = new TimeoutWebClient())
            {
                Prepare(client, requestUri);
                if (progress != null)
                {
                    client.DownloadProgressChanged += delegate(object sender, DownloadProgressChangedEventArgs e)
                    {
                        progress.Report(e.ProgressPercentage);
                    };
                }

                Task task = client.DownloadFileTaskAsync(requestUri, destination);
                task.GetAwaiter().GetResult();
            }

            FileInfo info = new FileInfo(destination);
            if (!info.Exists || info.Length == 0)
            {
                throw new IOException("The downloaded update ZIP is empty.");
            }
        }

        public static string Sha256File(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash)
                {
                    text.Append(value.ToString("X2", CultureInfo.InvariantCulture));
                }
                return text.ToString();
            }
        }

        /// <summary>
        /// raw.githubusercontent.com caches files for a few minutes. A changing query
        /// string makes the updater see a freshly published manifest immediately.
        /// </summary>
        public static string AddCacheBuster(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return url;
            }
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return url;
            }

            UriBuilder builder = new UriBuilder(uri);
            string query = builder.Query;
            if (query.StartsWith("?", StringComparison.Ordinal))
            {
                query = query.Substring(1);
            }
            if (query.Length > 0)
            {
                query += "&";
            }

            long seconds = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            query += "t=" + seconds.ToString(CultureInfo.InvariantCulture);
            builder.Query = query;
            return builder.Uri.AbsoluteUri;
        }

        private static string DownloadString(string url, Uri uri)
        {
            using (TimeoutWebClient client = new TimeoutWebClient())
            {
                Prepare(client, uri);
                client.Encoding = new UTF8Encoding(false);
                return client.DownloadString(url);
            }
        }

        private static void Prepare(WebClient client, Uri uri)
        {
            if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            {
                client.Headers[HttpRequestHeader.UserAgent] = UserAgent;
                client.Headers[HttpRequestHeader.CacheControl] = "no-cache";
                client.Headers[HttpRequestHeader.Pragma] = "no-cache";
                if (uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase))
                {
                    client.Headers[HttpRequestHeader.Accept] = "application/vnd.github.raw";
                }
            }
        }

        private sealed class TimeoutWebClient : WebClient
        {
            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest request = base.GetWebRequest(address);
                if (request != null)
                {
                    request.Timeout = TimeoutMilliseconds;
                    HttpWebRequest http = request as HttpWebRequest;
                    if (http != null)
                    {
                        http.ReadWriteTimeout = TimeoutMilliseconds;
                        http.AllowAutoRedirect = true;
                    }
                }
                return request;
            }
        }
    }
}
