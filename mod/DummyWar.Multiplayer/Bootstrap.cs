using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DummyWar.Multiplayer
{
    internal static class Plugin
    {
        public const string PluginVersion = "0.9.12";

        public static int Port = 47821;
        public static string PlayerName = "Player";
        public static int SnapshotHz = 20;
        public static bool AutoPossess = true;
        public static bool ShowHud = true;
        public static bool Verbose;
        public static bool TestHost;
        public static bool TestClient;
        public static bool SkipBoot;
        public static string TestClientAddress = "127.0.0.1";
        public static int TestFightDelay = 3;
        public static bool TestClientEdit;
        public static int TestBackToSetupAfter;
        public static bool TestCaptureMode;
        public static bool TestReadyFlow;
        public static bool TestCaptureWin;
        public static bool TestKillAllWin;
        public static string TestPrimary = "";
        public static bool TestWoundClient;
        public static bool TestKillClient;
        public static bool TestAutoRespawn;
        public static int TestBlockBattleReady;
        public static bool TestVehicleActions;
        public static bool TestClientActions;
        public static bool TestCombatFeedback;
        public static string TestDroneRole = "";
        public static bool TestCloseExplosion;
        public static bool TestSoldierView;
        public static bool TestCoop;
        public static bool TestRepeatBattle;
        public static bool TestChat;
        public static bool UseSteam;
        public static bool VoiceChat = true;
        public static bool DeployOnDeath = true;
        public static int RespawnDelay = 10;
        public static bool CheckUpdates = true;

        private static readonly object logLock = new object();
        private const long MaxLogBytes = 8L * 1024 * 1024;
        private static string baseDir;
        private static string logPath;
        private static StreamWriter logWriter;
        private static int logPending;
        private static long logBytes;

        public static string BaseDir
        {
            get
            {
                if (baseDir == null)
                {
                    try { baseDir = Directory.GetCurrentDirectory(); }
                    catch { baseDir = "."; }
                }
                return baseDir;
            }
        }

        public static void LoadConfig()
        {
            try
            {
                string path = Path.Combine(BaseDir, "DummyWar_MP.ini");
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(path))
                {
                    string[] lines = File.ReadAllText(path).Split(new char[] { (char)13, (char)10 }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[')
                        {
                            continue;
                        }
                        int eq = line.IndexOf('=');
                        if (eq > 0)
                        {
                            values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                        }
                    }
                }
                string v;
                int n;
                bool b;
                if (values.TryGetValue("Port", out v) && int.TryParse(v, out n) && n > 0 && n < 65536) Port = n;
                if (values.TryGetValue("PlayerName", out v) && !string.IsNullOrEmpty(v)) PlayerName = v;
                if (values.TryGetValue("SnapshotHz", out v) && int.TryParse(v, out n)) SnapshotHz = Mathf.Clamp(n, 5, 30);
                if (values.TryGetValue("AutoPossess", out v) && bool.TryParse(v, out b)) AutoPossess = b;
                if (values.TryGetValue("ShowHud", out v) && bool.TryParse(v, out b)) ShowHud = b;
                if (values.TryGetValue("Verbose", out v) && bool.TryParse(v, out b)) Verbose = b;
                if (values.TryGetValue("TestHost", out v) && bool.TryParse(v, out b)) TestHost = b;
                if (values.TryGetValue("TestClient", out v) && bool.TryParse(v, out b)) TestClient = b;
                if (values.TryGetValue("SkipBoot", out v) && bool.TryParse(v, out b)) SkipBoot = b;
                if (values.TryGetValue("TestClientAddress", out v) && !string.IsNullOrEmpty(v)) TestClientAddress = v;
                if (values.TryGetValue("TestFightDelay", out v) && int.TryParse(v, out n)) TestFightDelay = Mathf.Max(0, n);
                if (values.TryGetValue("TestClientEdit", out v) && bool.TryParse(v, out b)) TestClientEdit = b;
                if (values.TryGetValue("TestBackToSetupAfter", out v) && int.TryParse(v, out n)) TestBackToSetupAfter = Mathf.Max(0, n);
                if (values.TryGetValue("TestCaptureMode", out v) && bool.TryParse(v, out b)) TestCaptureMode = b;
                if (values.TryGetValue("TestReadyFlow", out v) && bool.TryParse(v, out b)) TestReadyFlow = b;
                if (values.TryGetValue("TestCaptureWin", out v) && bool.TryParse(v, out b)) TestCaptureWin = b;
                if (values.TryGetValue("TestKillAllWin", out v) && bool.TryParse(v, out b)) TestKillAllWin = b;
                if (values.TryGetValue("TestPrimary", out v)) TestPrimary = v;
                if (values.TryGetValue("TestWoundClient", out v) && bool.TryParse(v, out b)) TestWoundClient = b;
                if (values.TryGetValue("TestKillClient", out v) && bool.TryParse(v, out b)) TestKillClient = b;
                if (values.TryGetValue("TestAutoRespawn", out v) && bool.TryParse(v, out b)) TestAutoRespawn = b;
                if (values.TryGetValue("TestBlockBattleReady", out v) && int.TryParse(v, out n)) TestBlockBattleReady = Mathf.Max(0, n);
                if (values.TryGetValue("TestVehicleActions", out v) && bool.TryParse(v, out b)) TestVehicleActions = b;
                if (values.TryGetValue("TestClientActions", out v) && bool.TryParse(v, out b)) TestClientActions = b;
                if (values.TryGetValue("TestDroneRole", out v)) TestDroneRole = v;
                if (values.TryGetValue("TestCombatFeedback", out v) && bool.TryParse(v, out b)) TestCombatFeedback = b;
                if (values.TryGetValue("TestCloseExplosion", out v) && bool.TryParse(v, out b)) TestCloseExplosion = b;
                if (values.TryGetValue("TestSoldierView", out v) && bool.TryParse(v, out b)) TestSoldierView = b;
                if (values.TryGetValue("TestCoop", out v) && bool.TryParse(v, out b)) TestCoop = b;
                if (values.TryGetValue("TestRepeatBattle", out v) && bool.TryParse(v, out b)) TestRepeatBattle = b;
                if (values.TryGetValue("TestChat", out v) && bool.TryParse(v, out b)) TestChat = b;
                if (values.TryGetValue("UseSteam", out v) && bool.TryParse(v, out b)) UseSteam = b;
                if (values.TryGetValue("VoiceChat", out v) && bool.TryParse(v, out b)) VoiceChat = b;
                if (values.TryGetValue("DeployOnDeath", out v) && bool.TryParse(v, out b)) DeployOnDeath = b;
                if (values.TryGetValue("RespawnDelay", out v) && int.TryParse(v, out n)) RespawnDelay = Mathf.Clamp(n, 3, 30);
                if (values.TryGetValue("CheckUpdates", out v) && bool.TryParse(v, out b)) CheckUpdates = b;
                if (!File.Exists(path))
                {
                    File.WriteAllText(path,
                        "# DummyWar Multiplayer settings\n" +
                        "# Port used by the host (TCP)\n" +
                        "Port=" + Port + "\n" +
                        "PlayerName=" + PlayerName + "\n" +
                        "SnapshotHz=" + SnapshotHz + "\n" +
                        "AutoPossess=" + AutoPossess + "\n" +
                        "ShowHud=" + ShowHud + "\n" +
                        "UseSteam=" + UseSteam + "\n" +
                        "VoiceChat=" + VoiceChat + "\n" +
                        "DeployOnDeath=" + DeployOnDeath + "\n" +
                        "RespawnDelay=" + RespawnDelay + "\n" +
                        "CheckUpdates=" + CheckUpdates + "\n" +
                        "Verbose=False\n");
                }
            }
            catch (Exception ex)
            {
                LogRaw("Config load failed: " + ex.Message);
            }
        }

        public static void SaveConfig()
        {
            try
            {
                string path = Path.Combine(BaseDir, "DummyWar_MP.ini");
                File.WriteAllText(path,
                    "# DummyWar Multiplayer settings\r\n" +
                    "Port=" + Port + "\r\n" +
                    "PlayerName=" + PlayerName + "\r\n" +
                    "SnapshotHz=" + SnapshotHz + "\r\n" +
                    "AutoPossess=" + AutoPossess + "\r\n" +
                    "ShowHud=" + ShowHud + "\r\n" +
                    "UseSteam=" + UseSteam + "\r\n" +
                    "VoiceChat=" + VoiceChat + "\r\n" +
                    "DeployOnDeath=" + DeployOnDeath + "\r\n" +
                    "RespawnDelay=" + RespawnDelay + "\r\n" +
                    "CheckUpdates=" + CheckUpdates + "\r\n" +
                    "Verbose=" + Verbose + "\r\n");
            }
            catch
            {
            }
        }

        public static void Info(string text)
        {
            LogRaw(text);
            try { Debug.Log("[DWMP] " + text); } catch { }
        }

        public static void Warn(string text)
        {
            LogRaw("WARN: " + text);
            try { Debug.LogWarning("[DWMP] " + text); } catch { }
        }

        public static void Error(string text)
        {
            LogRaw("ERROR: " + text);
            try { Debug.LogError("[DWMP] " + text); } catch { }
        }

        public static void VerboseInfo(string text)
        {
            if (Verbose)
            {
                Info(text);
            }
        }

        public static void FlushLog()
        {
            try
            {
                lock (logLock)
                {
                    if (logWriter != null)
                    {
                        logWriter.Flush();
                        logPending = 0;
                    }
                }
            }
            catch
            {
            }
        }

        private static void LogRaw(string text)
        {
            try
            {
                lock (logLock)
                {
                    if (logPath == null)
                    {
                        logPath = Path.Combine(BaseDir, "dwmp.log");
                    }
                    if (logWriter == null)
                    {
                        OpenLogWriter();
                    }
                    string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + text;
                    logWriter.WriteLine(line);
                    // Keep the writer buffered as before; this only tracks the
                    // approximate on-disk size so a long session cannot grow
                    // dwmp.log without bound.
                    logBytes += Encoding.UTF8.GetByteCount(line) + 2;
                    if (++logPending >= 16)
                    {
                        logWriter.Flush();
                        logPending = 0;
                    }
                    if (logBytes >= MaxLogBytes)
                    {
                        RotateLog();
                    }
                }
            }
            catch
            {
            }
        }

        private static void OpenLogWriter()
        {
            logWriter = new StreamWriter(logPath, true);
            logWriter.AutoFlush = false;
            logBytes = 0;
            try
            {
                using (FileStream stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    logBytes = stream.Length;
                }
            }
            catch
            {
            }
        }

        private static void RotateLog()
        {
            try
            {
                logWriter.Flush();
                logWriter.Dispose();
            }
            catch
            {
            }
            logWriter = null;
            logPending = 0;
            logBytes = 0;
            // The game's stripped mscorlib has no File.Move, so truncate the
            // log instead of keeping one rotated generation.
            bool deleted = false;
            try
            {
                File.Delete(logPath);
                deleted = true;
            }
            catch
            {
            }
            if (!deleted)
            {
                try
                {
                    using (new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                    {
                    }
                }
                catch
                {
                }
            }
        }
    }

    public static class Bootstrap
    {
        private static bool started;
        private static bool subscribed;
        internal static string LastSceneName = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnAfterSceneLoad()
        {
            EnsureStarted();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnBeforeSceneLoad()
        {
            EnsureStarted();
        }

        internal static void Start()
        {
            Plugin.LoadConfig();
            Plugin.Info("DummyWar Multiplayer " + Plugin.PluginVersion + " entrypoint (scene hook)");
            if (!subscribed)
            {
                try
                {
                    SceneManager.sceneLoaded += OnSceneLoaded;
                    subscribed = true;
                    Plugin.Info("Subscribed to SceneManager.sceneLoaded");
                }
                catch (Exception ex)
                {
                    Plugin.Error("sceneLoaded subscription failed: " + ex);
                }
            }

        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            LastSceneName = scene.name;
            Plugin.Info("Scene loaded hook: " + scene.name);
            EnsureStarted();
        }

        private static void EnsureStarted()
        {
            if (started)
            {
                return;
            }
            started = true;
            try
            {
                Plugin.Info("Creating manager");
                GameObject go = new GameObject("DummyWar.Multiplayer");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<MultiplayerManager>();
                Plugin.Info("Manager created");
            }
            catch (Exception ex)
            {
                started = false;
                Plugin.Error("Manager creation failed: " + ex);
            }
        }
    }
}

namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            try
            {
                string dir = Directory.GetCurrentDirectory();
                using (StreamWriter sw = new StreamWriter(Path.Combine(dir, "dwmp.log"), true))
                {
                    sw.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " Doorstop entrypoint loaded");
                    sw.Flush();
                }
            }
            catch
            {
            }
            try
            {
                DummyWar.Multiplayer.Bootstrap.Start();
            }
            catch (Exception ex)
            {
                try
                {
                    using (StreamWriter sw = new StreamWriter(Path.Combine(Directory.GetCurrentDirectory(), "dwmp.log"), true))
                    {
                        sw.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " Entrypoint bootstrap failed: " + ex);
                        sw.Flush();
                    }
                }
                catch
                {
                }
            }
        }
    }
}
