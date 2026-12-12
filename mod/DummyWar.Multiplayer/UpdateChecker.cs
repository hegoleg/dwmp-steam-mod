using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// Lightweight startup update check. Reads a public version.txt and asks the
    /// player to update; it never downloads or replaces files automatically.
    /// </summary>
    internal static class UpdateChecker
    {
        internal const string VersionUrl =
            "https://raw.githubusercontent.com/hegoleg/dwmp-steam-mod/main/version.txt";
        internal const string DownloadUrl =
            "https://drive.google.com/drive/folders/1_tVuov_zYA7R1aBtWLb29fkPkee0gMbE";

        internal static bool Checked;
        internal static bool UpdateAvailable;
        internal static string LatestVersion = "";
        internal static string Status = "";

        private static bool running;

        internal static void Check(MultiplayerManager manager)
        {
            if (running || !Plugin.CheckUpdates || manager == null)
            {
                return;
            }
            running = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string latest = "";
                try
                {
                    latest = Download(VersionUrl);
                }
                catch (Exception ex)
                {
                    Plugin.VerboseInfo("Update check failed: " + ex.Message);
                }
                manager.MainThreadActions.Enqueue(() =>
                {
                    running = false;
                    Checked = true;
                    if (string.IsNullOrEmpty(latest))
                    {
                        return;
                    }
                    LatestVersion = latest;
                    Version local;
                    Version remote;
                    if (!TryParse(Plugin.PluginVersion, out local) ||
                        !TryParse(latest, out remote))
                    {
                        return;
                    }
                    if (remote.CompareTo(local) > 0)
                    {
                        UpdateAvailable = true;
                        Status = "Update available: " + latest;
                        Plugin.Info("Update available: " + latest + " (local " + Plugin.PluginVersion + ")");
                        manager.OnUpdateAvailable(latest);
                    }
                });
            });
        }

        internal static string ProtocolHint()
        {
            return "Protocol mismatch: update the mod. Latest version: "
                + (string.IsNullOrEmpty(LatestVersion) ? "check GitHub/Drive" : LatestVersion)
                + ". Download: " + DownloadUrl;
        }

        private static string Download(string url)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (MemoryStream memory = new MemoryStream())
            {
                byte[] buffer = new byte[4096];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    memory.Write(buffer, 0, read);
                }
                return Encoding.UTF8.GetString(memory.ToArray());
            }
        }

        private static string ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("version=", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring("version=".Length).Trim();
                }
            }
            return "";
        }

        private static bool TryParse(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            string[] parts = text.Trim().Split('.');
            if (parts.Length < 2)
            {
                return false;
            }
            int major = 0;
            int minor = 0;
            int build = 0;
            int revision = 0;
            if (!int.TryParse(parts[0], out major) || !int.TryParse(parts[1], out minor))
            {
                return false;
            }
            if (parts.Length > 2)
            {
                int.TryParse(parts[2], out build);
            }
            if (parts.Length > 3)
            {
                int.TryParse(parts[3], out revision);
            }
            version = new Version(major, minor, build, revision);
            return true;
        }
    }
}
