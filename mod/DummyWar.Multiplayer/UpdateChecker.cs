using System;
using System.Text;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// Lightweight startup update check. Uses Steam's HTTP interface so the
    /// Unity build does not need a managed TLS stack. It never downloads or
    /// replaces files automatically.
    /// </summary>
    internal static class UpdateChecker
    {
        internal const string VersionUrl =
            "https://api.github.com/repos/hegoleg/dwmp-steam-mod/contents/version.txt";
        internal const string DownloadUrl =
            "https://drive.google.com/drive/folders/1_tVuov_zYA7R1aBtWLb29fkPkee0gMbE";

        internal static bool Checked;
        internal static bool UpdateAvailable;
        internal static string LatestVersion = "";
        internal static string Status = "";

        private static bool running;
        private static IntPtr http;
        private static IntPtr utils;
        private static uint request;
        private static ulong call;
        private static float startedAt;

        internal static void Check(MultiplayerManager manager)
        {
            if (running || Checked || !Plugin.CheckUpdates || manager == null ||
                !manager.UseSteam)
            {
                return;
            }
            if (!SteamTransport.Initialized && !SteamTransport.Init())
            {
                return;
            }
            http = SteamNative.SteamAPI_SteamHTTP_v003();
            utils = SteamNative.SteamAPI_SteamUtils_v010();
            if (http == IntPtr.Zero || utils == IntPtr.Zero)
            {
                return;
            }
            IntPtr url = SteamText.Alloc(VersionUrl + "?t=" + DateTime.UtcNow.Ticks);
            try
            {
                request = SteamNative.SteamAPI_ISteamHTTP_CreateHTTPRequest(http, 1, url);
            }
            finally
            {
                SteamText.Free(url);
            }
            if (request == 0)
            {
                return;
            }
            ulong callHandle;
            if (!SteamNative.SteamAPI_ISteamHTTP_SendHTTPRequest(http, request, out callHandle) ||
                callHandle == 0)
            {
                SteamNative.SteamAPI_ISteamHTTP_ReleaseHTTPRequest(http, request);
                request = 0;
                return;
            }
            call = callHandle;
            startedAt = Time.unscaledTime;
            running = true;
        }

        internal static void Tick()
        {
            if (!running)
            {
                return;
            }
            if (Time.unscaledTime - startedAt > 10f)
            {
                FinishFailure("timeout");
                return;
            }
            byte failed;
            if (!SteamNative.SteamAPI_ISteamUtils_IsAPICallCompleted(utils, call, out failed))
            {
                return;
            }
            IntPtr buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
            try
            {
                byte callFailed;
                bool ok = SteamNative.SteamAPI_ISteamUtils_GetAPICallResult(
                    utils, call, buffer, 64, 2101, out callFailed);
                if (!ok)
                {
                    FinishFailure("call result unavailable");
                    return;
                }
                bool success = SteamMemory.ReadByte(buffer, 16) != 0;
                int status = SteamMemory.ReadInt32(buffer, 20);
                uint size = (uint)SteamMemory.ReadInt32(buffer, 24);
                if (!success || status != 200 || size == 0 || size > 256 * 1024)
                {
                    FinishFailure("HTTP " + status);
                    return;
                }
                byte[] body = new byte[size];
                if (!SteamNative.SteamAPI_ISteamHTTP_GetHTTPResponseBodyData(
                        http, request, body, size))
                {
                    FinishFailure("body unavailable");
                    return;
                }
                string text = Encoding.UTF8.GetString(body);
                FinishSuccess(text);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
            }
        }

        private static void FinishSuccess(string text)
        {
            SteamNative.SteamAPI_ISteamHTTP_ReleaseHTTPRequest(http, request);
            request = 0;
            call = 0;
            running = false;
            Checked = true;
            string latest = ParseVersion(ExtractText(text));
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
                if (MultiplayerManager.Instance != null)
                {
                    MultiplayerManager.Instance.OnUpdateAvailable(latest);
                }
            }
            else
            {
                Plugin.VerboseInfo("Update check: latest " + latest + ", local " + Plugin.PluginVersion);
            }
        }

        private static void FinishFailure(string reason)
        {
            if (request != 0 && http != IntPtr.Zero)
            {
                SteamNative.SteamAPI_ISteamHTTP_ReleaseHTTPRequest(http, request);
            }
            request = 0;
            call = 0;
            running = false;
            Checked = true;
            Plugin.VerboseInfo("Update check failed: " + reason);
        }

        internal static string ProtocolHint()
        {
            return "Protocol mismatch: update the mod. Latest version: "
                + (string.IsNullOrEmpty(LatestVersion) ? "check GitHub/Drive" : LatestVersion)
                + ". Download: " + DownloadUrl;
        }

        private static string ExtractText(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.TrimStart().StartsWith("{"))
            {
                return text;
            }
            int key = text.IndexOf("\"content\"", StringComparison.Ordinal);
            if (key < 0)
            {
                return text;
            }
            int colon = text.IndexOf(':', key);
            int firstQuote = colon >= 0 ? text.IndexOf('"', colon + 1) : -1;
            int secondQuote = firstQuote >= 0 ? text.IndexOf('"', firstQuote + 1) : -1;
            if (firstQuote < 0 || secondQuote <= firstQuote)
            {
                return text;
            }
            string base64 = text.Substring(firstQuote + 1, secondQuote - firstQuote - 1);
            base64 = base64.Replace("\\n", "").Replace("\n", "").Replace("\r", "");
            try
            {
                return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
            }
            catch
            {
                return text;
            }
        }

        private static string ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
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
