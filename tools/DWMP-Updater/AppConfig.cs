using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Dwmp.Updater
{
    /// <summary>
    /// DWMP-Updater.ini next to the updater executable.
    /// Only two keys are used: GameDir and ManifestUrl (the latter is for testing).
    /// </summary>
    internal sealed class AppConfig
    {
        // The raw.githubusercontent.com CDN can serve a stale manifest for
        // several minutes even with a cache-busting query. The GitHub contents
        // API is authoritative; ask it for the raw file form.
        public const string DefaultManifestUrl =
            "https://api.github.com/repos/hegoleg/dwmp-steam-mod/contents/updates/manifest.txt?ref=main";

        private string _gameDir = "";
        private string _manifestUrl = DefaultManifestUrl;

        public string GameDir
        {
            get { return _gameDir; }
            set { _gameDir = value == null ? "" : value; }
        }

        public string ManifestUrl
        {
            get { return _manifestUrl; }
            set { _manifestUrl = string.IsNullOrEmpty(value) ? DefaultManifestUrl : value; }
        }

        public static string ConfigPath
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DWMP-Updater.ini");
            }
        }

        public static AppConfig Load()
        {
            AppConfig config = new AppConfig();
            string path = ConfigPath;
            if (!File.Exists(path))
            {
                return config;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch
            {
                // A broken or unreadable ini is not fatal: detection still works.
                return config;
            }

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[')
                {
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());

                if (key.Equals("GameDir", StringComparison.OrdinalIgnoreCase))
                {
                    config.GameDir = value;
                }
                else if (key.Equals("ManifestUrl", StringComparison.OrdinalIgnoreCase))
                {
                    config.ManifestUrl = value;
                }
            }

            return config;
        }

        /// <summary>
        /// Writes GameDir while preserving every other line (including ManifestUrl).
        /// </summary>
        public void SaveGameDir(string gameDir)
        {
            List<string> lines = new List<string>();
            bool replaced = false;

            string path = ConfigPath;
            if (File.Exists(path))
            {
                string[] existing = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in existing)
                {
                    string line = raw.Trim();
                    int equals = line.IndexOf('=');
                    string key = equals > 0 ? line.Substring(0, equals).Trim() : "";

                    if (key.Equals("GameDir", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!replaced)
                        {
                            lines.Add("GameDir=" + gameDir);
                            replaced = true;
                        }
                        // Drop duplicate GameDir lines.
                    }
                    else
                    {
                        lines.Add(raw);
                    }
                }
            }

            if (!replaced)
            {
                lines.Add("GameDir=" + gameDir);
            }

            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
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
}
