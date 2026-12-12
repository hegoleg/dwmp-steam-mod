using System;
using System.IO;
using System.Security;
using System.Text;

namespace Dwmp.Updater
{
    /// <summary>
    /// Hidden --auto mode used by maintainers and by the local smoke test.
    /// It never opens a window and never kills a running game.
    /// </summary>
    internal static class AutoRunner
    {
        public static int Run(string gameDirOverride)
        {
            string logPath = Path.Combine(Path.GetTempPath(), "dwmp-updater", "auto.log");
            StreamWriter log = null;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                log = new StreamWriter(logPath, false, new UTF8Encoding(false));
                log.AutoFlush = true;
                return RunCore(gameDirOverride, log);
            }
            catch (UnauthorizedAccessException ex)
            {
                Log(log, "ACCESS DENIED: " + ex.Message);
                return 4;
            }
            catch (SecurityException ex)
            {
                Log(log, "ACCESS DENIED: " + ex.Message);
                return 4;
            }
            catch (GameRunningException ex)
            {
                Log(log, ex.Message);
                return 3;
            }
            catch (Exception ex)
            {
                Log(log, "ERROR: " + ex);
                return 1;
            }
            finally
            {
                if (log != null)
                {
                    log.Dispose();
                }
            }
        }

        private static int RunCore(string gameDirOverride, StreamWriter log)
        {
            AppConfig config = AppConfig.Load();
            string gameDir = GameLocator.Find(gameDirOverride, config);

            if (gameDir == null)
            {
                Log(log, "Game folder not found.");
                return 2;
            }

            try
            {
                config.SaveGameDir(gameDir);
            }
            catch (Exception ex)
            {
                Log(log, "Could not save GameDir in DWMP-Updater.ini: " + ex.Message);
            }

            string localVersion = LocalVersion.Read(gameDir);
            Log(log, "Game folder: " + gameDir);
            Log(log, "Installed version: " + (string.IsNullOrEmpty(localVersion) ? "not found" : localVersion));
            Log(log, "Manifest: " + config.ManifestUrl);

            UpdateManifest manifest = UpdateClient.FetchManifest(config.ManifestUrl);
            Log(log, "Latest version: " + manifest.Version);

            if (!VersionUtil.IsNewer(manifest.Version, localVersion))
            {
                Log(log, "Already up to date.");
                return 0;
            }

            if (GameProcess.IsRunning())
            {
                Log(log, "DummyWar is running; refusing to update in auto mode.");
                return 3;
            }

            Log(log, "Downloading " + manifest.Url);
            UpdateResult result = UpdateInstaller.Install(gameDir, manifest, localVersion, null);
            Log(log, "Updated " + result.OldVersion + " -> " + result.NewVersion);
            Log(log, "Backup: " + (result.BackupPath == null ? "(none)" : result.BackupPath));
            return 0;
        }

        private static void Log(StreamWriter log, string message)
        {
            if (log == null)
            {
                return;
            }

            try
            {
                log.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message);
            }
            catch
            {
            }
        }
    }
}
