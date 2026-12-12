using System;
using System.Diagnostics;
using System.Threading;

namespace Dwmp.Updater
{
    internal static class GameProcess
    {
        private const string ProcessName = "DummyWar";

        public static bool IsRunning()
        {
            Process[] processes = GetProcesses();
            bool running = processes.Length > 0;
            DisposeAll(processes);
            return running;
        }

        /// <summary>
        /// Asks the game to close normally. Returns true when no DummyWar process remains.
        /// </summary>
        public static bool TryClose(int timeoutSeconds)
        {
            Process[] processes = GetProcesses();
            if (processes.Length == 0)
            {
                return true;
            }

            foreach (Process process in processes)
            {
                try
                {
                    process.CloseMainWindow();
                }
                catch
                {
                    // The process may have exited or may not have a main window.
                }
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            while (DateTime.UtcNow < deadline)
            {
                if (!IsRunning())
                {
                    DisposeAll(processes);
                    return true;
                }
                Thread.Sleep(250);
            }

            bool stillRunning = IsRunning();
            DisposeAll(processes);
            return !stillRunning;
        }

        /// <summary>
        /// Force-closes the game. Only called after the user explicitly confirms.
        /// </summary>
        public static void ForceKill(int timeoutSeconds)
        {
            Process[] processes = GetProcesses();
            foreach (Process process in processes)
            {
                try
                {
                    process.Kill();
                }
                catch
                {
                    // Already gone.
                }
                finally
                {
                    process.Dispose();
                }
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            while (DateTime.UtcNow < deadline)
            {
                if (!IsRunning())
                {
                    return;
                }
                Thread.Sleep(250);
            }
        }

        private static Process[] GetProcesses()
        {
            try
            {
                return Process.GetProcessesByName(ProcessName);
            }
            catch
            {
                return new Process[0];
            }
        }

        private static void DisposeAll(Process[] processes)
        {
            foreach (Process process in processes)
            {
                try
                {
                    process.Dispose();
                }
                catch
                {
                }
            }
        }
    }
}
