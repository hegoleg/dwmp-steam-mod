using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Dwmp.Updater
{
    internal static class LocalVersion
    {
        private static readonly Regex VersionLine = new Regex(
            @"(?im)^\s*version\s*=\s*([^\s;#]+)",
            RegexOptions.CultureInvariant);

        /// <summary>
        /// Returns the value of version=... from gameDir\version.txt, or null when absent.
        /// </summary>
        public static string Read(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir))
            {
                return null;
            }

            string path = Path.Combine(gameDir, "version.txt");
            if (!File.Exists(path))
            {
                return null;
            }

            string text = File.ReadAllText(path, Encoding.UTF8);
            return ParseVersionLine(text);
        }

        public static string ParseVersionLine(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            Match match = VersionLine.Match(text);
            if (!match.Success)
            {
                return null;
            }

            string value = match.Groups[1].Value.Trim().Trim('"', '\'');
            return value.Length == 0 ? null : value;
        }
    }

    internal static class VersionUtil
    {
        private static readonly Regex NumericVersion = new Regex(
            @"^\s*[vV]?(\d+(?:\.\d+){1,3})",
            RegexOptions.CultureInvariant);

        public static Version Parse(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            Match match = NumericVersion.Match(value.Trim());
            if (!match.Success)
            {
                return null;
            }

            Version parsed;
            if (Version.TryParse(match.Groups[1].Value, out parsed))
            {
                return parsed;
            }
            return null;
        }

        public static bool IsNewer(string candidate, string local)
        {
            Version candidateVersion = Parse(candidate);
            if (candidateVersion == null)
            {
                throw new FormatException("Invalid version in the update manifest: " + candidate);
            }

            Version localVersion = Parse(local);
            if (localVersion == null)
            {
                // Missing or unreadable local version is treated as older.
                return true;
            }

            return candidateVersion > localVersion;
        }

        public static bool AreEqual(string left, string right)
        {
            Version a = Parse(left);
            Version b = Parse(right);
            if (a == null || b == null)
            {
                return false;
            }
            return a == b;
        }
    }
}
