using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Dwmp.Updater
{
    internal static class GameLocator
    {
        public static bool IsGameDirectory(string directory)
        {
            if (string.IsNullOrEmpty(directory))
            {
                return false;
            }

            try
            {
                return Directory.Exists(directory) &&
                       File.Exists(Path.Combine(directory, "DummyWar.exe"));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Order: explicit --dir, updater's own folder, saved ini path, Steam libraries,
        /// then common per-drive locations.
        /// </summary>
        public static string Find(string overrideDirectory, AppConfig config)
        {
            if (!string.IsNullOrEmpty(overrideDirectory))
            {
                // An explicitly supplied folder must be valid; do not silently fall back.
                return IsGameDirectory(overrideDirectory) ? Normalize(overrideDirectory) : null;
            }

            string executableDirectory = AppDomain.CurrentDomain.BaseDirectory;
            if (IsGameDirectory(executableDirectory))
            {
                return Normalize(executableDirectory);
            }

            if (config != null && !string.IsNullOrEmpty(config.GameDir))
            {
                string saved = config.GameDir.Trim().Trim('"');
                if (IsGameDirectory(saved))
                {
                    return Normalize(saved);
                }
            }

            string steam = FindInSteamLibraries();
            if (steam != null)
            {
                return steam;
            }

            return FindInCommonPlaces();
        }

        private static string FindInSteamLibraries()
        {
            List<string> libraries = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string steamPath = ReadSteamPath();
            if (!string.IsNullOrEmpty(steamPath))
            {
                AddLibrary(libraries, seen, steamPath);
                ParseLibraryFolders(Path.Combine(steamPath, "steamapps", "libraryfolders.vdf"), libraries, seen);
                ParseLibraryFolders(Path.Combine(steamPath, "config", "libraryfolders.vdf"), libraries, seen);
            }

            // A library folder added later may itself contain the vdf; parse the first copy too.
            int initialCount = libraries.Count;
            for (int i = 0; i < initialCount; i++)
            {
                ParseLibraryFolders(Path.Combine(libraries[i], "steamapps", "libraryfolders.vdf"), libraries, seen);
            }

            foreach (string library in libraries)
            {
                string common = Path.Combine(library, "steamapps", "common");
                string found = FindGameSubdirectory(common);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static string FindInCommonPlaces()
        {
            List<string> roots = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddRoot(roots, seen, @"C:\Games");
            AddRoot(roots, seen, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Steam", "steamapps", "common"));
            AddRoot(roots, seen, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Steam", "steamapps", "common"));

            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                        {
                            continue;
                        }

                        string root = drive.RootDirectory.FullName;
                        AddRoot(roots, seen, Path.Combine(root, "Games"));
                        AddRoot(roots, seen, Path.Combine(root, "Steam", "steamapps", "common"));
                        AddRoot(roots, seen, Path.Combine(root, "SteamLibrary", "steamapps", "common"));
                    }
                    catch
                    {
                        // Ignore a drive that disappears or is unreadable.
                    }
                }
            }
            catch
            {
                // DriveInfo.GetDrives can fail in restricted environments.
            }

            foreach (string root in roots)
            {
                string found = FindGameSubdirectory(root);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static string FindGameSubdirectory(string parent)
        {
            if (string.IsNullOrEmpty(parent))
            {
                return null;
            }

            try
            {
                if (!Directory.Exists(parent))
                {
                    return null;
                }

                string[] directories = Directory.GetDirectories(parent, "DummyWar*");
                foreach (string directory in directories)
                {
                    if (IsGameDirectory(directory))
                    {
                        return Normalize(directory);
                    }
                }
            }
            catch
            {
                // Unreadable folder: keep looking elsewhere.
            }

            return null;
        }

        private static string ReadSteamPath()
        {
            object value = ReadRegistryValue(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            if (value == null)
            {
                value = ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "SteamPath");
            }
            if (value == null)
            {
                value = ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "SteamPath");
            }

            string path = value as string;
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            return path.Replace('/', '\\');
        }

        private static object ReadRegistryValue(RegistryKey root, string keyName, string valueName)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(keyName))
                {
                    if (key != null)
                    {
                        return key.GetValue(valueName);
                    }
                }
            }
            catch
            {
                // No registry access, no Steam.
            }
            return null;
        }

        private static void ParseLibraryFolders(string path, List<string> libraries, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            try
            {
                string text = File.ReadAllText(path);
                Regex pathPattern = new Regex(
                    "\"path\"\\s+\"((?:\\\\.|[^\"\\\\])*)\"",
                    RegexOptions.IgnoreCase);
                foreach (Match match in pathPattern.Matches(text))
                {
                    string library = match.Groups[1].Value.Replace("\\\\", "\\");
                    AddLibrary(libraries, seen, library);
                }
            }
            catch
            {
                // Ignore a malformed libraryfolders.vdf.
            }
        }

        private static void AddLibrary(List<string> libraries, HashSet<string> seen, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                string full = Path.GetFullPath(path.Trim().Trim('"'));
                if (seen.Add(full))
                {
                    libraries.Add(full);
                }
            }
            catch
            {
            }
        }

        private static void AddRoot(List<string> roots, HashSet<string> seen, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                string full = Path.GetFullPath(path);
                if (seen.Add(full))
                {
                    roots.Add(full);
                }
            }
            catch
            {
            }
        }

        private static string Normalize(string directory)
        {
            try
            {
                return Path.GetFullPath(directory);
            }
            catch
            {
                return directory;
            }
        }
    }
}
