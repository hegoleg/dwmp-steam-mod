using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Dwmp.Updater
{
    internal sealed class HashMismatchException : Exception
    {
        public HashMismatchException(string message) : base(message)
        {
        }
    }

    internal sealed class GameRunningException : Exception
    {
        public GameRunningException() : base("DummyWar is running.")
        {
        }
    }

    internal sealed class UpdateResult
    {
        public string OldVersion { get; set; }
        public string NewVersion { get; set; }
        public string BackupPath { get; set; }
        public long DllBytes { get; set; }
    }

    internal static class UpdateInstaller
    {
        private const string DllName = "DummyWar.Multiplayer.dll";
        private const string VersionName = "version.txt";

        public static UpdateResult Install(
            string gameDir,
            UpdateManifest manifest,
            string localVersion,
            IProgress<int> progress)
        {
            if (!GameLocator.IsGameDirectory(gameDir))
            {
                throw new IOException("The selected folder does not contain DummyWar.exe.");
            }
            if (GameProcess.IsRunning())
            {
                throw new GameRunningException();
            }

            string workDir = Path.Combine(
                Path.GetTempPath(),
                "dwmp-updater",
                "run-" + Guid.NewGuid().ToString("N"));

            try
            {
                Directory.CreateDirectory(workDir);

                string zipPath = Path.Combine(workDir, "update.zip");
                string extractDir = Path.Combine(workDir, "extract");

                Report(progress, 0);
                UpdateClient.DownloadFile(
                    manifest.Url,
                    zipPath,
                    new ProgressMapper(progress, 0, 80));

                Report(progress, 82);
                string actualHash = UpdateClient.Sha256File(zipPath);
                if (!actualHash.Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new HashMismatchException(
                        "SHA-256 mismatch.\r\nExpected: " + manifest.Sha256 +
                        "\r\nReceived: " + actualHash);
                }

                Report(progress, 88);
                Directory.CreateDirectory(extractDir);
                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string dllSource = FindSingleFile(extractDir, DllName);
                string versionSource = FindSingleFile(extractDir, VersionName);
                if (dllSource == null)
                {
                    throw new InvalidDataException("The update ZIP does not contain " + DllName + ".");
                }
                if (versionSource == null)
                {
                    throw new InvalidDataException("The update ZIP does not contain " + VersionName + ".");
                }

                FileInfo dllInfo = new FileInfo(dllSource);
                if (!dllInfo.Exists || dllInfo.Length == 0)
                {
                    throw new InvalidDataException("The DLL in the update ZIP is empty.");
                }

                string versionText = File.ReadAllText(versionSource, Encoding.UTF8);
                string zipVersion = LocalVersion.ParseVersionLine(versionText);
                if (zipVersion == null)
                {
                    throw new InvalidDataException("The version.txt inside the update ZIP is invalid.");
                }
                if (!VersionUtil.AreEqual(zipVersion, manifest.Version))
                {
                    throw new InvalidDataException(
                        "The update ZIP contains version " + zipVersion +
                        " but the manifest says " + manifest.Version + ".");
                }

                Report(progress, 94);
                if (GameProcess.IsRunning())
                {
                    throw new GameRunningException();
                }
                UpdateResult result = ReplaceFiles(
                    gameDir,
                    dllSource,
                    versionText,
                    localVersion,
                    manifest.Version,
                    dllInfo.Length);

                string installed = LocalVersion.Read(gameDir);
                if (!VersionUtil.AreEqual(installed, manifest.Version))
                {
                    throw new InvalidDataException(
                        "The files were written but version.txt could not be verified afterwards.");
                }

                Report(progress, 100);
                return result;
            }
            finally
            {
                TryDeleteDirectory(workDir);
            }
        }

        private static UpdateResult ReplaceFiles(
            string gameDir,
            string dllSource,
            string versionText,
            string localVersion,
            string newVersion,
            long dllBytes)
        {
            string targetDll = Path.Combine(gameDir, DllName);
            string targetVersion = Path.Combine(gameDir, VersionName);

            string token = Guid.NewGuid().ToString("N");
            string newDll = Path.Combine(gameDir, ".DummyWar.Multiplayer.dll.new-" + token);
            string newVersionFile = Path.Combine(gameDir, ".version.txt.new-" + token);

            string backupPath = null;
            bool dllReplaced = false;

            try
            {
                // Write both payloads into the game folder first. This catches access-denied
                // before the existing DLL is touched.
                File.Copy(dllSource, newDll, true);
                File.WriteAllText(newVersionFile, versionText, new UTF8Encoding(false));

                if (File.Exists(targetDll))
                {
                    backupPath = Path.Combine(
                        gameDir,
                        DllName + ".bak-" + SafeVersionName(localVersion));

                    if (File.Exists(backupPath))
                    {
                        File.Delete(backupPath);
                    }

                    try
                    {
                        File.Replace(newDll, targetDll, backupPath, true);
                    }
                    catch (IOException)
                    {
                        ReplaceWithCopy(newDll, targetDll, backupPath);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        ReplaceWithCopy(newDll, targetDll, backupPath);
                    }
                }
                else
                {
                    File.Move(newDll, targetDll);
                }
                dllReplaced = true;

                File.Copy(newVersionFile, targetVersion, true);
                File.Delete(newVersionFile);

                UpdateResult result = new UpdateResult();
                result.OldVersion = string.IsNullOrEmpty(localVersion) ? "unknown" : localVersion;
                result.NewVersion = newVersion;
                result.BackupPath = backupPath;
                result.DllBytes = dllBytes;
                return result;
            }
            catch
            {
                if (dllReplaced && backupPath != null && File.Exists(backupPath))
                {
                    try
                    {
                        File.Copy(backupPath, targetDll, true);
                    }
                    catch
                    {
                        // Rollback is best effort; the original error is more useful.
                    }
                }
                throw;
            }
            finally
            {
                TryDeleteFile(newDll);
                TryDeleteFile(newVersionFile);
            }
        }

        private static void ReplaceWithCopy(string newFile, string target, string backup)
        {
            File.Copy(target, backup, true);
            File.Copy(newFile, target, true);
            File.Delete(newFile);
        }

        private static string FindSingleFile(string root, string fileName)
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(root, fileName, SearchOption.AllDirectories);
            }
            catch
            {
                return null;
            }

            if (files.Length == 0)
            {
                return null;
            }

            // Prefer the shallowest match if a ZIP contains nested folders.
            string best = files[0];
            for (int i = 1; i < files.Length; i++)
            {
                if (files[i].Length < best.Length)
                {
                    best = files[i];
                }
            }
            return best;
        }

        private static string SafeVersionName(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                return "unknown";
            }

            StringBuilder text = new StringBuilder();
            foreach (char value in version)
            {
                bool safe = (value >= '0' && value <= '9') ||
                            (value >= 'A' && value <= 'Z') ||
                            (value >= 'a' && value <= 'z') ||
                            value == '.' || value == '-' || value == '_';
                text.Append(safe ? value : '_');
                if (text.Length >= 40)
                {
                    break;
                }
            }

            return text.Length == 0 ? "unknown" : text.ToString();
        }

        private static void Report(IProgress<int> progress, int value)
        {
            if (progress != null)
            {
                progress.Report(value);
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private sealed class ProgressMapper : IProgress<int>
        {
            private readonly IProgress<int> _inner;
            private readonly int _from;
            private readonly int _to;

            public ProgressMapper(IProgress<int> inner, int from, int to)
            {
                _inner = inner;
                _from = from;
                _to = to;
            }

            public void Report(int value)
            {
                if (_inner == null)
                {
                    return;
                }
                if (value < 0)
                {
                    value = 0;
                }
                if (value > 100)
                {
                    value = 100;
                }
                _inner.Report(_from + (value * (_to - _from)) / 100);
            }
        }
    }
}
