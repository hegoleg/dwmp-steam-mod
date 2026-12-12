using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Dwmp.Updater
{
    internal sealed class ManifestException : Exception
    {
        public ManifestException(string message) : base(message)
        {
        }
    }

    internal sealed class UpdateManifest
    {
        private static readonly Regex Sha256Pattern = new Regex(
            @"^[0-9a-fA-F]{64}$",
            RegexOptions.CultureInvariant);

        public string Version { get; set; }
        public string FileName { get; set; }
        public string Sha256 { get; set; }
        public string Url { get; set; }

        /// <summary>
        /// Parses the small key=value manifest published at updates/manifest.txt.
        /// </summary>
        public static UpdateManifest Parse(string text, Uri manifestUri)
        {
            if (text == null)
            {
                throw new ManifestException("The update manifest is empty.");
            }

            string version = null;
            string fileName = null;
            string sha256 = null;
            string url = null;

            text = text.TrimStart('\uFEFF');
            using (StringReader reader = new StringReader(text))
            {
                string raw;
                while ((raw = reader.ReadLine()) != null)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    {
                        continue;
                    }

                    int equals = line.IndexOf('=');
                    if (equals <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, equals).Trim().ToLowerInvariant();
                    string value = Unquote(line.Substring(equals + 1).Trim());

                    if (key == "version")
                    {
                        version = value;
                    }
                    else if (key == "file")
                    {
                        fileName = value;
                    }
                    else if (key == "sha256")
                    {
                        sha256 = value;
                    }
                    else if (key == "url")
                    {
                        url = value;
                    }
                }
            }

            if (string.IsNullOrEmpty(version))
            {
                throw new ManifestException("The update manifest does not contain a version= line.");
            }
            if (VersionUtil.Parse(version) == null)
            {
                throw new ManifestException("The update manifest has an invalid version: " + version);
            }
            if (string.IsNullOrEmpty(sha256) || !Sha256Pattern.IsMatch(sha256))
            {
                throw new ManifestException("The update manifest does not contain a valid SHA-256 hash.");
            }

            if (string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(fileName))
            {
                Uri combined;
                if (Uri.TryCreate(manifestUri, fileName, out combined))
                {
                    url = combined.AbsoluteUri;
                }
            }

            if (string.IsNullOrEmpty(url))
            {
                throw new ManifestException("The update manifest does not contain a download URL.");
            }

            Uri downloadUri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out downloadUri))
            {
                throw new ManifestException("The update manifest has an invalid download URL: " + url);
            }

            if (!UpdateSecurity.IsAllowedDownloadUrl(downloadUri, manifestUri))
            {
                throw new ManifestException(
                    "The update manifest points to an untrusted download URL:\r\n" + url);
            }

            if (string.IsNullOrEmpty(fileName))
            {
                fileName = Path.GetFileName(downloadUri.AbsolutePath);
            }

            UpdateManifest manifest = new UpdateManifest();
            manifest.Version = version.Trim();
            manifest.FileName = fileName;
            manifest.Sha256 = sha256.ToUpperInvariant();
            manifest.Url = downloadUri.AbsoluteUri;
            return manifest;
        }

        private static string Unquote(string value)
        {
            if (value.Length >= 2)
            {
                if ((value[0] == '"' && value[value.Length - 1] == '"') ||
                    (value[0] == '\'' && value[value.Length - 1] == '\''))
                {
                    return value.Substring(1, value.Length - 2);
                }
            }
            return value;
        }
    }

    internal static class UpdateSecurity
    {
        private const string GitHubRawHost = "raw.githubusercontent.com";
        private const string GitHubRawPathPrefix = "/hegoleg/dwmp-steam-mod/";

        /// <summary>
        /// Production downloads must come from this repo's raw.githubusercontent.com files.
        /// A local manifest override may point at file:// (tests) or its own host (local test server).
        /// </summary>
        public static bool IsAllowedDownloadUrl(Uri url, Uri manifestUri)
        {
            if (url == null)
            {
                return false;
            }

            if (url.Scheme == Uri.UriSchemeHttps &&
                url.Host.Equals(GitHubRawHost, StringComparison.OrdinalIgnoreCase) &&
                url.AbsolutePath.StartsWith(GitHubRawPathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (manifestUri == null)
            {
                return false;
            }

            if (url.Scheme == Uri.UriSchemeFile && manifestUri.Scheme == Uri.UriSchemeFile)
            {
                return true;
            }

            bool httpUrl = url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps;
            bool httpManifest = manifestUri.Scheme == Uri.UriSchemeHttp || manifestUri.Scheme == Uri.UriSchemeHttps;
            if (httpUrl && httpManifest &&
                url.Host.Equals(manifestUri.Host, StringComparison.OrdinalIgnoreCase) &&
                url.Port == manifestUri.Port)
            {
                return true;
            }

            return false;
        }
    }
}
