using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("DWMP Updater")]
[assembly: AssemblyDescription("Updater for the DWMP Steam Mod")]
[assembly: AssemblyProduct("DWMP Updater")]
[assembly: AssemblyCopyright("DWMP Steam Mod contributors")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Dwmp.Updater
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // GitHub no longer serves TLS 1.0/1.1. Pin TLS 1.2 before any network call.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            string gameDirOverride = null;
            bool auto = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                string lower = arg.ToLowerInvariant();

                if (lower == "--auto" || lower == "/auto" || lower == "-auto")
                {
                    auto = true;
                }
                else if (lower == "--help" || lower == "/?" || lower == "-h")
                {
                    ShowUsage();
                    return 0;
                }
                else if (lower == "--dir" || lower == "/dir")
                {
                    if (i + 1 < args.Length)
                    {
                        gameDirOverride = args[++i];
                    }
                }
                else if (lower.StartsWith("--dir=", StringComparison.Ordinal))
                {
                    gameDirOverride = arg.Substring("--dir=".Length);
                }
                else if (lower.StartsWith("/dir:", StringComparison.Ordinal))
                {
                    gameDirOverride = arg.Substring("/dir:".Length);
                }
            }

            if (!string.IsNullOrEmpty(gameDirOverride))
            {
                try
                {
                    gameDirOverride = Path.GetFullPath(gameDirOverride.Trim().Trim('"'));
                }
                catch
                {
                    // GameLocator will reject an invalid path.
                }
            }

            if (auto)
            {
                // No window, no prompts. Used by scripts and by the maintainers' smoke test.
                return AutoRunner.Run(gameDirOverride);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ShowFatal(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                ShowFatal(e.ExceptionObject as Exception);
            };

            Application.Run(new UpdaterForm(gameDirOverride));
            return 0;
        }

        private static void ShowFatal(Exception ex)
        {
            string message = ex == null ? "Unknown error." : ex.Message;
            MessageBox.Show(
                "DWMP Updater hit an unexpected error:\r\n\r\n" + message,
                "DWMP Updater",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private static void ShowUsage()
        {
            MessageBox.Show(
                "DWMP Updater\r\n\r\n" +
                "Run without arguments for the normal window.\r\n\r\n" +
                "Options:\r\n" +
                "  --auto          Check and install an update without a window.\r\n" +
                "  --dir <folder>  Use this game folder for this run.\r\n\r\n" +
                "Exit codes for --auto:\r\n" +
                "  0 = up to date or updated\r\n" +
                "  1 = error\r\n" +
                "  2 = game folder not found\r\n" +
                "  3 = DummyWar is running\r\n" +
                "  4 = access denied",
                "DWMP Updater",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }
}
