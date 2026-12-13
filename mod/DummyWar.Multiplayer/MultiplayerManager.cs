using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DummyWar.Multiplayer
{
    internal sealed class PlayerInfo
    {
        public int Id;
        public string Name = "Player";
        public int Side;
        public bool Ready;
        public bool IsHost;
        public int ControlledId = -1;
    }

    internal enum NetRole
    {
        None,
        Host,
        Client
    }

    internal enum SessionGameMode
    {
        KillAll,
        CapturePoints
    }

    [DefaultExecutionOrder(50)]
    internal sealed partial class MultiplayerManager : MonoBehaviour
    {
        public const int ProtocolVersion = 20;
        public const int MaxClients = 5; // the host plus five clients = six players

        public static MultiplayerManager Instance { get; private set; }

        public NetRole Role { get; private set; }
        public bool IsHost => Role == NetRole.Host;
        public bool IsClient => Role == NetRole.Client;
        public bool Connected => IsClient ? (peer != null && peer.Alive && remoteConnected) : (IsHost && Clients.Count > 0);

        public int LocalSide = 0;
        public int RemoteSide = -1;
        internal bool Cooperative;
        private int EditorLocalSide => Cooperative ? (IsHost ? 0 : 1) : LocalSide;
        private int EditorRemoteSide => Cooperative ? 1 - EditorLocalSide : RemoteSide;
        public string PlayerName = "Player";
        public string RoomName = "";
        public bool RoomPasswordProtected;
        public string RemoteName = "";
        public string SelectedMap = "CombatZone";

        internal readonly List<ClientSession> Clients = new List<ClientSession>();
        internal readonly List<PlayerInfo> ClientPlayers = new List<PlayerInfo>();
        internal readonly List<string> ChatLog = new List<string>();
        internal int LocalSessionId = 0;
        internal int NextClientId = 1;
        internal string ChatDraft = "";
        internal bool ChatOpen;
        private float nextPlayerListAt;

        public bool PanelOpen;
        public bool ShowHud = true;
        public bool UseSteam;
        public SessionGameMode ModeChoice = SessionGameMode.KillAll;
        private readonly TeamRoster[] offlineRosters = new TeamRoster[BattleSetup.Teams.Length];
        private readonly TeamRoster[] remoteRosters = new TeamRoster[BattleSetup.Teams.Length];
        private SandboxEditor sessionEditor;
        private SandboxEditor.WinRule offlineWin;
        private int offlineEditorTeam;
        private bool editorTeamRestricted;
        internal bool HostReady;
        internal bool ClientReady;
        internal bool allowFightStart;
        internal float NextReadyCheckAt;
        internal CaptureController CapturePoints;
        internal float MatchStartedAt;
        internal int MatchWinner = -1;
        internal int LastKillCount;
        public string Status = "Multiplayer is off";
        public string JoinAddress = "127.0.0.1";

        internal INetPeer peer;
        internal NetServer server;
        internal bool remoteConnected;
        private bool backgroundSettingSaved;
        private bool originalRunInBackground;
        private int connectionGeneration;
        private float nextHeartbeatAt;
        private float lastPeerMessageAt;
        internal bool hostSceneReady;
        internal bool clientSceneReady;
        internal bool battleActive;
        internal bool replicasReady;
        internal bool clientBattleReady;
        internal bool loading;
        private float loadingAt;
        private bool welcomeReceived;
        private float nextHelloRetryAt;
        private float nextLogFlushAt;

        internal string CurrentScene = "";
        internal SandboxEditor Editor;
        internal BattleDirector Director;

        internal readonly Dictionary<int, CombatBrain> BrainsById = new Dictionary<int, CombatBrain>();
        internal readonly Dictionary<CombatBrain, NetIdentity> IdsByBrain = new Dictionary<CombatBrain, NetIdentity>();
        internal readonly Dictionary<int, Vehicle> VehiclesById = new Dictionary<int, Vehicle>();
        internal readonly Dictionary<Vehicle, NetIdentity> IdsByVehicle = new Dictionary<Vehicle, NetIdentity>();
        internal readonly Dictionary<int, ReplicaUnit> Replicas = new Dictionary<int, ReplicaUnit>();
        internal int NextNetId = 1;

        internal CombatBrain ClientControlledBrain;
        internal int ClientControlledId = -1;
        internal int HostPossessedId = -1;
        internal int LocalPossessedId = -1;
        internal int AssignedClientUnitId = -1;

        internal readonly List<UnitDesc> PendingUnitDescs = new List<UnitDesc>();
        internal readonly List<VehicleDesc> PendingVehicleDescs = new List<VehicleDesc>();
        internal readonly List<UnitDesc> SentUnitDescs = new List<UnitDesc>();
        internal readonly List<VehicleDesc> SentVehicleDescs = new List<VehicleDesc>();

        internal float NextSnapshotAt;
        internal float NextScenarioPollAt;
        internal float NextAutoPossessAt;
        internal float AutoPossessDeadline;
        internal bool AutoPossessScheduled;
        internal bool AutoPossessDone;
        internal float ForceScenarioAt;

        internal bool LocalDeployAvailable;
        internal string DeployStatus = "";
        internal float RespawnDelay = 10f;
        private int lastLocalRosterIndex = -1;
        private int lastLocalSide = -1;
        private bool deployPanelOpened;
        private bool spawnPending;
        private float hostSpawnAt = -1f;
        private float clientSpawnAt = -1f;
        private int pendingDeployId = -1;
        private float pendingDeployUntil;
        private float nextPendingDeployCheck;
        private float localDeathAt;

        internal bool SpawnPending => spawnPending;

        internal ulong LocalScenarioHash;
        internal ulong LastRemoteScenarioHash;
        internal byte[] LastLocalScenarioBytes;
        internal int ScenarioRevision;
        internal float LastScenarioChangeAt;

        internal InputPacket LatestClientInput;
        internal float LatestClientInputAt;
        internal float ClientInputReceiveTime;
        internal bool HasClientInput;
        internal uint LastClientSeq;
        internal float NextInputSendAt;
        private bool RemoteAutoPossess;
        internal float LastPacketRestAt;
        internal float LastPacketUseAt;
        internal float LastPacketSeatAt;
        internal float LastPacketBandageAt;
        internal float LastPacketInjectAt;
        internal float LastPacketMedicAt;
        internal float LastPacketTriggerAt;
        internal float HostTriggerAt = -10f;
        internal float LatchReload;
        internal float LatchPickUp;
        internal float LatchDrag;
        internal float LatchThrow;
        internal float LatchJump;
        internal float LatchWeapon;
        internal int LatchedWeapon;
        internal float HostInputUseAt;
        internal float HostInputSeatAt;
        internal float HostInputBandageAt;
        internal float HostInputInjectAt;
        internal float HostInputMedicAt;
        internal float HostInputRestAt;
        internal int HostInputSeatTo;

        internal bool applyingRemote;
        internal bool suppressNetwork;
        internal bool suppressNextRelease;
        internal bool RemoteSpawning;
        internal bool lastPolledEditing = true;
        internal CombatBrain lastPolledPossessed;
        internal float LastSnapshotAt;
        internal int SnapshotCount;
        internal int LastUnitCount;
        internal float StatusUntil;

        internal readonly ConcurrentQueue<Action> MainThreadActions = new ConcurrentQueue<Action>();

        private bool testHost;
        private bool testClient;
        private string testClientAddress = "127.0.0.1";
        private bool testStarted;
        private bool testBootSkipped;
        private bool testScenarioAdded;
        private bool testFightStarted;
        private bool testClientEdited;
        private bool testClientReadySent;
        private bool testBackDone;
        private bool testCaptureWon;
        private bool testKillAllForced;
        private bool testWoundDone;
        private bool testKillClientDone;
        private int testBlockedBattleReady;
        private bool testMapSent;
        private float testBattleAt;
        private float testStartAt;
        private float testFightAt;
        private float testNextInputAt;
        private float testNextStateAt;
        private bool testFpForced;
        private bool testChatSent;

        private void Awake()
        {
            Instance = this;
            CurrentScene = Bootstrap.LastSceneName;
            PlayerName = Plugin.PlayerName;
            ShowHud = Plugin.ShowHud;
            UseSteam = Plugin.UseSteam;
            RespawnDelay = Mathf.Clamp(Plugin.RespawnDelay, 3, 30);
            PanelOpen = false;
            Status = UseSteam
                ? "Browse public rooms or create one."
                : "LAN ready. Create or join a room.";
            if (UseSteam)
            {
                if (!SteamLobby.Init())
                {
                    Plugin.Warn("Steam lobby init failed: " + SteamLobby.Status);
                }
                VoiceChat.Enabled = Plugin.VoiceChat;
                VoiceChat.Init();
            }
            JoinAddress = "127.0.0.1";
            SelectedMap = "CombatZone";
            SceneManager.sceneLoaded += OnSceneLoaded;
            RepairAudioBackend();
            CapturePoints = gameObject.AddComponent<CaptureController>();
            ParseTestArguments();
            Plugin.Info("Multiplayer manager ready. F7 - panel, F5 - possess, F6 - release.");
            UpdateChecker.Check(this);
        }

        private void OnDestroy()
        {
            SteamPresence.Leave();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            CloseSession("Manager destroyed");
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CurrentScene = scene.name;
            Editor = null;
            Director = null;
            hostSceneReady = false;
            clientSceneReady = false;
            battleActive = false;
            replicasReady = false;
            clientBattleReady = false;
            loading = false;
            loadingAt = 0f;
            lastPolledEditing = true;
            lastPolledPossessed = null;
            suppressNextRelease = false;
            HostReady = false;
            ClientReady = false;
            NextReadyCheckAt = 0f;
            if (CapturePoints != null) CapturePoints.Stop();
            ClearBattleMaps();
            Plugin.Info("Scene loaded: " + scene.name);
            if (scene.name == "MainMenu" && Role == NetRole.None)
            {
                PanelOpen = true;
            }
            else if (IsBattleMap(scene.name))
            {
                PanelOpen = Role != NetRole.None;
            }
            if (IsHost && Connected && IsBattleMap(CurrentScene))
            {
                // The host is already in a map; the client was told to load it by StartBattle.
            }
        }

        private void ParseTestArguments()
        {
            testHost = Plugin.TestHost;
            testClient = Plugin.TestClient;
            testClientAddress = Plugin.TestClientAddress;
            if (testHost)
            {
                Plugin.Info("Test host mode");
            }
            if (testClient)
            {
                Plugin.Info("Test client mode -> " + testClientAddress);
            }
        }

        private void Update()
        {
            DrainActions();
            // The log writer is buffered; flush it periodically so a running
            // host's log is readable without quitting the game.
            if (Time.unscaledTime >= nextLogFlushAt)
            {
                nextLogFlushAt = Time.unscaledTime + 2f;
                Plugin.FlushLog();
            }
            SteamTransport.Pump();
            UpdateChecker.Tick();
            if (UseSteam)
            {
                SteamLobby.Tick();
                SteamPresence.Tick();
            }
            VoiceChat.Tick();
            HandleHotkeys();
            UpdateSceneState();
            PollGameTransitions();
            EnforceEditorSide();
            RemoveUnauthorizedClientSpawns();
            DrainNetwork();
            UpdateNetworkHealth();
            UpdateHandshakeRetry();
            UpdateBattleSyncRetry();
            UpdateSceneSyncRetry();
            UpdateEditorSync();
            if (Connected && battleActive && Time.timeScale == 0f) Time.timeScale = 1f;
            UpdateBattleNet();
            MaybeStartReadyFight();
            CheckKillAllWin();
            UpdateAutoPossession();
            UpdateDeploy();
            UpdateGiveUp();
            UpdateTestDriver();
            UpdateUi();
        }

        private void DrainActions()
        {
            Action action;
            while (MainThreadActions.TryDequeue(out action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Plugin.Error("Main thread action failed: " + ex);
                }
            }
        }

        private void HandleHotkeys()
        {
            if (uiChatInput != null && uiChatInput.isFocused)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    SendChatFromUi();
                }
                return;
            }
            if (Input.GetKeyDown(KeyCode.F7))
            {
                PanelOpen = !PanelOpen;
                if (PanelOpen)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                UISound.Tick();
            }
            if (Input.GetKeyDown(KeyCode.F5))
            {
                PossessNextForLocalPlayer();
            }
            if (Input.GetKeyDown(KeyCode.F6))
            {
                ReleaseLocalPossession(true);
            }
            if (!PanelOpen && VoiceChat.Enabled)
            {
                if (Input.GetKeyDown(KeyCode.N))
                {
                    VoiceChat.StartTalking();
                }
            }
        }

        private void UpdateSceneState()
        {
            if (Editor != SandboxEditor.Instance)
            {
                Editor = SandboxEditor.Instance;
            }
            if (Director != BattleDirector.Instance)
            {
                Director = BattleDirector.Instance;
            }
            if (Editor != null && Director != null && !hostSceneReady)
            {
                hostSceneReady = true;
                OnLocalEditorReady();
            }
        }

        private void OnLocalEditorReady()
        {
            Plugin.Info("Sandbox editor ready in " + CurrentScene + (IsClient ? " (client)" : ""));
            lastPolledEditing = GameAccess.Editing(Editor);
            ApplyModeWin();
            ResetReadiness(false);
            if (IsClient)
            {
                // Keep client-created entries in their own id range so concurrent edits cannot collide.
                try
                {
                    GameAccess.SetNextIds(Editor, 1000000, 0);
                    byte[] baseline = SerializeScenarioContent(BuildScenario());
                    LocalScenarioHash = Hash64(baseline);
                    LastLocalScenarioBytes = baseline;
                }
                catch
                {
                }
                SendSceneReady();
                SendScenarioNow();
                SetStatus("In the sandbox. Waiting for the host.");
                ProcessPendingFightIfAny();
            }
            else if (IsHost)
            {
                SetStatus(Connected ? "Sandbox ready. Waiting for the other player." : "Sandbox ready.");
                try
                {
                    byte[] baseline = SerializeScenarioContent(BuildScenario());
                    LocalScenarioHash = Hash64(baseline);
                    LastLocalScenarioBytes = baseline;
                }
                catch
                {
                }
                // A client can connect while the host is still loading the
                // battle map. SendStartBattle was skipped in SendWelcome
                // because Editor was null, so send it now or the client waits
                // in the menu forever while the host waits for SceneReady.
                if (Connected && Clients.Count > 0)
                {
                    for (int i = 0; i < Clients.Count; i++)
                    {
                        ClientSession c = Clients[i];
                        if (c != null && !c.SceneReady)
                        {
                            SendStartBattle(c);
                        }
                    }
                    // Also update PlayerList; its small map hint makes the
                    // client auto-load even if StartBattle is delayed.
                    BroadcastPlayerList();
                }
                if (!GameAccess.Editing(Editor))
                {
                    OnHostFightStarted();
                }
                else if (Connected && clientSceneReady)
                {
                    SendScenarioNow();
                }
            }
        }

        private bool IsBattleMap(string scene)
        {
            return scene == "CombatZone" || scene == "EasternBattle" || scene == "DeadGround";
        }

        private void KeepNetworkRunningInBackground()
        {
            if (backgroundSettingSaved) return;
            backgroundSettingSaved = BackgroundMode.TryEnable(out originalRunInBackground);
            if (backgroundSettingSaved) Plugin.Info("Network match can continue while the window is inactive");
        }

        private void RestoreBackgroundSetting()
        {
            if (!backgroundSettingSaved) return;
            BackgroundMode.Restore(originalRunInBackground);
            backgroundSettingSaved = false;
        }

        private bool CanSendLocalControls => testHost || testClient || (Application.isFocused && !PanelOpen);

        private void UpdateHandshakeRetry()
        {
            if (!IsClient || !Connected || welcomeReceived)
            {
                nextHelloRetryAt = 0f;
                return;
            }
            if (nextHelloRetryAt <= 0f)
            {
                nextHelloRetryAt = Time.unscaledTime + 2f;
                return;
            }
            if (Time.unscaledTime < nextHelloRetryAt)
            {
                return;
            }
            nextHelloRetryAt = Time.unscaledTime + 2f;
            Plugin.Info("Hello retry: still waiting for Welcome");
            SendHello();
        }

        private void UpdateNetworkHealth()
        {
            if (IsHost)
            {
                ClientSession[] snapshot = Clients.ToArray();
                for (int i = 0; i < snapshot.Length; i++)
                {
                    ClientSession c = snapshot[i];
                    if (c != null && (!c.Alive || Time.unscaledTime - c.LastMessageAt > 15f))
                    {
                        RemoveClient(c, "The connection was closed");
                    }
                }
                if (Clients.Count > 0 && Time.unscaledTime >= nextHeartbeatAt)
                {
                    nextHeartbeatAt = Time.unscaledTime + 2f;
                    Send(MsgType.Ping, Array.Empty<byte>());
                }
                return;
            }
            if (peer != null && (!peer.Alive || Time.unscaledTime - lastPeerMessageAt > 15f))
            {
                OnPeerLost("The connection was closed");
            }
            if (Connected && Time.unscaledTime >= nextHeartbeatAt)
            {
                nextHeartbeatAt = Time.unscaledTime + 2f;
                Send(MsgType.Ping, Array.Empty<byte>());
            }
        }

        public void CreateRoom()
        {
            if (Role != NetRole.None)
            {
                return;
            }
            if (UseSteam)
            {
                if (!SteamLobby.Init())
                {
                    SetStatus(string.IsNullOrEmpty(SteamLobby.Status)
                        ? "Steam is not running. Start Steam and Spacewar (480)."
                        : SteamLobby.Status);
                    return;
                }
                if (SteamLobby.InLobby || SteamLobby.Creating)
                {
                    SetStatus(SteamLobby.InLobby
                        ? "Already in a Steam lobby. Leave it first."
                        : "A Steam lobby is already being created.");
                    return;
                }
                if (string.IsNullOrWhiteSpace(RoomName))
                {
                    RoomName = (PlayerName == "Player" || string.IsNullOrEmpty(PlayerName)
                        ? SteamLobby.GetPersonaName()
                        : PlayerName) + "'s room";
                }
                PanelOpen = true;
                if (!SteamLobby.CreatePublicLobby(
                        RoomName, SelectedMap, Cooperative ? "CO-OP" : "VERSUS",
                        RoomPasswordProtected, MaxClients + 1))
                {
                    SetStatus(SteamLobby.Status);
                    return;
                }
                SetStatus("Creating public Steam lobby...");
                return;
            }
            int port = Plugin.Port;
            server = new NetServer();
            server.Accepted += OnPeerAcceptedThread;
            if (!server.Start(port))
            {
                SetStatus("Could not listen on port " + port + ". Another program may use it.");
                server = null;
                return;
            }
            Role = NetRole.Host;
            Cooperative = testHost && Plugin.TestCoop;
            KeepNetworkRunningInBackground();
            LocalSide = 0;
            RemoteSide = -1;
            LocalSessionId = 0;
            NextClientId = 1;
            Clients.Clear();
            PanelOpen = true;
            cachedLocalAddresses = null;
            Plugin.Info("Room created on port " + port + " for up to " + MaxClients + " clients");
            SetStatus("Room is open. Your address: " + string.Join(" / ", LocalAddresses()));
        }

        public void ToggleTransport()
        {
            if (Role != NetRole.None)
            {
                return;
            }
            UseSteam = !UseSteam;
            Plugin.UseSteam = UseSteam;
            Plugin.SaveConfig();
            if (UseSteam)
            {
                if (SteamTransport.Init())
                {
                    VoiceChat.Enabled = Plugin.VoiceChat;
                    VoiceChat.Init();
                    SetStatus("Steam P2P selected. Your SteamID64: " + SteamTransport.LocalSteamId);
                }
                else
                {
                    SetStatus("Steam is not running or Spacewar (480) is unavailable. Switch to LAN or start Steam.");
                }
            }
            else
            {
                SteamPresence.Leave();
                SetStatus("LAN (TCP) selected.");
            }
        }

        private void OnPeerAcceptedThread(NetPeer accepted)
        {
            MainThreadActions.Enqueue(() => OnPeerAccepted(accepted));
        }

        internal void OnSteamLobbyCreated(ulong lobbyId)
        {
            SteamLobby.Creating = false;
            if (Role != NetRole.None)
            {
                SteamLobby.Leave();
                return;
            }
            if (PlayerName == "Player" || string.IsNullOrEmpty(PlayerName))
            {
                PlayerName = SteamLobby.GetPersonaName();
            }
            Role = NetRole.Host;
            Cooperative = testHost && Plugin.TestCoop;
            KeepNetworkRunningInBackground();
            LocalSide = 0;
            RemoteSide = -1;
            LocalSessionId = 0;
            NextClientId = 1;
            Clients.Clear();
            PanelOpen = true;
            server = null;
            if (!SteamTransport.StartHost(OnPeerAccepted))
            {
                Role = NetRole.None;
                RestoreBackgroundSetting();
                SetStatus("Could not start the Steam host.");
                SteamLobby.Leave();
                return;
            }
            SteamLobby.PreAcceptLobbyMembers();
            SteamLobby.UpdateHostData();
            Plugin.Info("Steam lobby host started. Lobby=" + lobbyId);
            SetStatus("Steam room open: " + RoomName + ". SteamID64: " + SteamTransport.LocalSteamId);
        }

        internal void JoinSteamHost(ulong hostId)
        {
            if (Role != NetRole.None)
            {
                return;
            }
            if (PlayerName == "Player" || string.IsNullOrEmpty(PlayerName))
            {
                PlayerName = SteamLobby.GetPersonaName();
            }
            Role = NetRole.Client;
            Cooperative = false;
            KeepNetworkRunningInBackground();
            LocalSide = 1;
            RemoteSide = 0;
            PanelOpen = true;
            SetStatus("Connecting to Steam lobby host...");
            SteamPeer connected = SteamTransport.Connect(hostId);
            if (connected == null)
            {
                Role = NetRole.None;
                RestoreBackgroundSetting();
                SteamLobby.Status = "Steam P2P connection failed.";
                SetStatus("Steam connection failed.");
                SteamLobby.Leave();
                return;
            }
            peer = connected;
            lastPeerMessageAt = Time.unscaledTime;
            remoteConnected = true;
            welcomeReceived = false;
            nextHelloRetryAt = Time.unscaledTime + 2f;
            SendHello();
            SteamLobby.Status = "Connected via Steam P2P.";
            SetStatus("Connected to Steam lobby host. Waiting for the host...");
        }

        internal void OnSteamLobbyMemberLeft(ulong steamId)
        {
            if (!IsHost)
            {
                return;
            }
            string address = "steam:" + steamId;
            for (int i = Clients.Count - 1; i >= 0; i--)
            {
                ClientSession client = Clients[i];
                if (client.Peer != null && client.Peer.RemoteAddress == address)
                {
                    RemoveClient(client, "left the lobby");
                    break;
                }
            }
            SteamLobby.UpdateHostData();
        }

        internal void OnSteamLobbyHostLeft()
        {
            if (!IsClient && Role != NetRole.Client)
            {
                return;
            }
            SteamLobby.Leave();
            CloseSession("The host left the Steam lobby.");
        }

        private void OnPeerAccepted(INetPeer accepted)
        {
            if (Role != NetRole.Host || Clients.Count >= MaxClients || battleActive)
            {
                try { accepted.Close(); } catch { }
                return;
            }
            int id = NextClientId++;
            ClientSession session = new ClientSession
            {
                Id = id,
                Peer = accepted,
                SteamId = GetSteamId(accepted),
                Name = "Player " + id,
                Side = NextSideForNewClient(),
                AutoPossess = true,
                LastMessageAt = Time.unscaledTime
            };
            Clients.Add(session);
            remoteConnected = true;
            SyncPrimaryClient();
            Plugin.Info("Player accepted from " + accepted.RemoteAddress + " as #" + session.Id + " (" + Clients.Count + "/" + MaxClients + ")");
            SetStatus("Player connected, handshake...");
            BroadcastPlayerList();
            BroadcastVoicePeers();
            SteamLobby.UpdateHostData();
        }

        private static ulong GetSteamId(INetPeer peer)
        {
            SteamPeer steam = peer as SteamPeer;
            return steam != null ? steam.RemoteId : 0;
        }

        private int NextSideForNewClient()
        {
            if (Cooperative)
            {
                return 0;
            }
            int side0 = LocalSide == 0 ? 1 : 0;
            int side1 = LocalSide == 1 ? 1 : 0;
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i].Side == 0) side0++;
                else side1++;
            }
            return side0 <= side1 ? 0 : 1;
        }

        public void JoinRoom(string address)
        {
            if (Role != NetRole.None)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(address))
            {
                SetStatus("Enter the host address first.");
                return;
            }
            JoinAddress = address.Trim();
            if (UseSteam)
            {
                ulong hostId;
                if (!ulong.TryParse(JoinAddress, out hostId) || hostId == 0)
                {
                    SetStatus("Enter the host SteamID64 (17 digits).");
                    return;
                }
                if (!SteamTransport.Init())
                {
                    SetStatus("Steam is not running. Start Steam and install Spacewar (480).");
                    return;
                }
                Role = NetRole.Client;
                Cooperative = false;
                KeepNetworkRunningInBackground();
                LocalSide = 1;
                RemoteSide = 0;
                PanelOpen = true;
                SetStatus("Connecting via Steam to " + hostId + "...");
                SteamPeer connected = SteamTransport.Connect(hostId);
                if (connected == null)
                {
                    Role = NetRole.None;
                    RestoreBackgroundSetting();
                    SetStatus("Steam connection failed.");
                    return;
                }
                peer = connected;
                lastPeerMessageAt = Time.unscaledTime;
                remoteConnected = true;
                SendHello();
                SetStatus("Connected to Steam host. Waiting for the host...");
                return;
            }
            Role = NetRole.Client;
            Cooperative = false;
            KeepNetworkRunningInBackground();
            LocalSide = 1;
            RemoteSide = 0;
            PanelOpen = true;
            SetStatus("Connecting to " + JoinAddress + "...");
            int port = Plugin.Port;
            int request = ++connectionGeneration;
            string destination = JoinAddress;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string error;
                NetPeer connected = NetPeer.Connect(destination, port, 6000, out error);
                MainThreadActions.Enqueue(() =>
                {
                    if (connectionGeneration != request || !IsClient)
                    {
                        connected?.Close();
                        return;
                    }
                    if (connected == null)
                    {
                        Role = NetRole.None;
                        RestoreBackgroundSetting();
                        SetStatus("Connection failed: " + error);
                        return;
                    }
                    peer = connected;
                    lastPeerMessageAt = Time.unscaledTime;
                    remoteConnected = true;
                    SendHello();
                    SetStatus("Connected. Waiting for the host...");
                });
            });
        }

        private void SendHello()
        {
            Send(MsgType.Hello, w =>
            {
                w.Write(ProtocolVersion);
                Wire.WriteString(w, PlayerName);
                w.Write(LocalSide);
                w.Write(Plugin.AutoPossess);
            });
            if (Plugin.Verbose)
            {
                Plugin.Info("Sent hello");
            }
        }

        private void SendWelcome(ClientSession to)
        {
            SendTo(to, MsgType.Welcome, w =>
            {
                w.Write(ProtocolVersion);
                Wire.WriteString(w, PlayerName);
                w.Write(LocalSide);
                Wire.WriteString(w, IsBattleMap(CurrentScene) ? CurrentScene : SelectedMap);
                w.Write(battleActive);
                w.Write(Director != null ? Director.MaxSoldiers : 36);
                w.Write(to.Id);
                w.Write(to.Side);
                w.Write(MaxClients);
                w.Write(Cooperative);
            });
            SendRoomRules(to);
            SendMode(to);
            SendReadyState(to);
            SendPlayerList(to);
            SendTo(to, MsgType.RespawnConfig, w => w.Write(RespawnDelay));
            SendVoicePeers(to);
            Plugin.Info("Sent welcome to " + to.Name + " (session " + to.Id + ")");
            if (Editor != null && IsBattleMap(CurrentScene))
            {
                SendStartBattle(to);
            }
        }

        private void SendStartBattle()
        {
            string map = IsBattleMap(CurrentScene) ? CurrentScene : SelectedMap;
            if (Clients.Count > 0)
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    SendStartBattle(Clients[i]);
                }
            }
            Plugin.Info("StartBattle -> " + Clients.Count + " client(s), map " + map);
            if (!IsBattleMap(CurrentScene) || Editor == null)
            {
                BattleSetup.Map = map;
                BattleSetup.Mode = GameMode.Sandbox;
                loading = true;
                LoadingScreen.Load(map, true);
            }
            SteamLobby.UpdateHostData();
        }

        private void SendStartBattle(ClientSession to)
        {
            string map = IsBattleMap(CurrentScene) ? CurrentScene : SelectedMap;
            SendTo(to, MsgType.StartBattle, w =>
            {
                Wire.WriteString(w, map);
                w.Write(0); // GameMode.Sandbox
                Wire.WriteString(w, GameAccess.RosterJson(0));
                Wire.WriteString(w, GameAccess.RosterJson(1));
                w.Write(LocalSide);
                w.Write(Director != null ? Director.MaxSoldiers : 36);
            });
            Plugin.Info("StartBattle -> " + (to != null ? to.Name : "client") + ", map " + map);
        }

        private void SendSceneReady()
        {
            Send(MsgType.SceneReady, w =>
            {
                Wire.WriteString(w, CurrentScene);
                w.Write(IsClient ? LocalSide : 0);
            });
            Plugin.Info("SceneReady -> host: " + CurrentScene);
        }

        private void SendRoomRules()
        {
            if (!IsHost) return;
            for (int i = 0; i < Clients.Count; i++)
            {
                SendRoomRules(Clients[i]);
            }
        }

        private void SendRoomRules(ClientSession to)
        {
            if (to == null) return;
            SendTo(to, MsgType.RoomRules, w =>
            {
                w.Write(Cooperative);
                w.Write(LocalSide);
                w.Write(MaxClients);
            });
        }

        private void SetRoomRules(bool cooperative)
        {
            if (!IsHost || battleActive || Cooperative == cooperative) return;
            Cooperative = cooperative;
            if (!Cooperative)
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    Clients[i].Side = 1 - LocalSide;
                }
            }
            else
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    Clients[i].Side = LocalSide;
                }
            }
            SendRoomRules();
            BroadcastPlayerList();
            for (int i = 0; i < Clients.Count; i++)
            {
                SendYourSide(Clients[i]);
            }
            ResetReadiness(true);
            SteamLobby.UpdateHostData();
        }

        public void SendSide(int side)
        {
            side = Mathf.Clamp(side, 0, 1);
            if (IsHost)
            {
                if (LocalSide == side) return;
                LocalSide = side;
                if (!Cooperative)
                {
                    for (int i = 0; i < Clients.Count; i++)
                    {
                        Clients[i].Side = 1 - side;
                    }
                }
                SendRoomRules();
                BroadcastPlayerList();
                for (int i = 0; i < Clients.Count; i++)
                {
                    SendYourSide(Clients[i]);
                }
                if (!battleActive) ResetReadiness(true);
                SteamLobby.UpdateHostData();
                return;
            }
            if (!IsClient) return;
            LocalSide = side;
            Send(MsgType.Side, w => w.Write(side));
            if (!battleActive) ResetReadiness(true);
            Plugin.Info("Requested side " + side);
        }

        private void HandleSide(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            int side = Mathf.Clamp(r.ReadInt32(), 0, 1);
            if (battleActive && !Cooperative)
            {
                return;
            }
            from.Side = side;
            SyncPrimaryClient();
            SendYourSide(from);
            BroadcastPlayerList();
            ResetReadiness(false);
            SetStatus(from.Name + " is " + SideName(side));
        }

        internal void SendYourSide(ClientSession to)
        {
            if (to != null)
            {
                SendTo(to, MsgType.YourSide, w => w.Write(to.Side));
            }
        }

        private void HandleVoicePeers(BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > MaxClients + 1)
            {
                return;
            }
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < count; i++)
            {
                int sessionId = r.ReadInt32();
                ulong steamId = r.ReadUInt64();
                if (sessionId == 0 || sessionId == LocalSessionId)
                {
                    continue;
                }
                if (steamId == 0 || steamId == SteamTransport.LocalSteamId)
                {
                    continue;
                }
                if (!ids.Contains(steamId))
                {
                    ids.Add(steamId);
                }
            }
            SteamTransport.SetVoicePeers(ids);
            Plugin.Info("Voice mesh peers: " + ids.Count);
        }

        internal void BroadcastPlayerList()
        {
            if (!IsHost || Clients.Count == 0) return;
            for (int i = 0; i < Clients.Count; i++)
            {
                SendPlayerList(Clients[i]);
            }
        }

        private void BroadcastVoicePeers()
        {
            if (!IsHost)
            {
                return;
            }
            for (int i = 0; i < Clients.Count; i++)
            {
                SendVoicePeers(Clients[i]);
            }
        }

        private void SendVoicePeers(ClientSession to)
        {
            if (to == null)
            {
                return;
            }
            SendTo(to, MsgType.VoicePeers, w =>
            {
                w.Write(Clients.Count + 1);
                w.Write(0);
                w.Write(SteamTransport.LocalSteamId);
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession client = Clients[i];
                    if (client == null)
                    {
                        continue;
                    }
                    w.Write(client.Id);
                    w.Write(client.SteamId);
                }
            });
        }

        private void SendPlayerList(ClientSession to)
        {
            SendTo(to, MsgType.PlayerList, w =>
            {
                w.Write(Clients.Count + 1);
                w.Write(0);
                Wire.WriteString(w, PlayerName);
                w.Write(LocalSide);
                w.Write(HostReady);
                w.Write(true);
                w.Write(HostPossessedId);
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession c = Clients[i];
                    if (c == null) continue;
                    w.Write(c.Id);
                    Wire.WriteString(w, c.Name);
                    w.Write(c.Side);
                    w.Write(c.Ready);
                    w.Write(false);
                    w.Write(c.ControlledId);
                }
                // Small map hint. PlayerList is already delivered during the
                // handshake, so a client can auto-load even if the larger
                // StartBattle message is delayed or lost.
                bool hostInBattle = IsBattleMap(CurrentScene);
                w.Write(hostInBattle);
                Wire.WriteString(w, hostInBattle ? CurrentScene : SelectedMap);
            });
        }

        private void HandlePlayerList(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            int count = r.ReadInt32();
            if (count < 0 || count > MaxClients + 1)
            {
                return;
            }
            ClientPlayers.Clear();
            for (int i = 0; i < count; i++)
            {
                PlayerInfo p = new PlayerInfo
                {
                    Id = r.ReadInt32(),
                    Name = r.ReadString(),
                    Side = Mathf.Clamp(r.ReadInt32(), 0, 1),
                    Ready = r.ReadBoolean(),
                    IsHost = r.ReadBoolean(),
                    ControlledId = r.ReadInt32()
                };
                ClientPlayers.Add(p);
                if (p.Id == LocalSessionId)
                {
                    LocalSide = p.Side;
                }
            }
            // Fallback when Welcome was missed/rejected: identify the client
            // as the first non-host player so the (you) marker and side are not
            // stuck on the host.
            if (LocalSessionId == 0)
            {
                for (int i = 0; i < ClientPlayers.Count; i++)
                {
                    PlayerInfo p = ClientPlayers[i];
                    if (!p.IsHost)
                    {
                        LocalSessionId = p.Id;
                        LocalSide = p.Side;
                        break;
                    }
                }
            }
            // New hosts append a small "host is in battle + map" hint. Old
            // hosts do not, so read it only if the message still has bytes.
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                bool hostInBattle = r.ReadBoolean();
                string map = Wire.ReadString(r);
                if (hostInBattle && !string.IsNullOrEmpty(map) &&
                    CurrentScene == "MainMenu" && !loading && Editor == null)
                {
                    SelectedMap = map;
                    Plugin.Info("Host is in battle; auto-loading " + map);
                    ForceLoadMap();
                }
            }
        }

        private void HandleChat(ClientSession from, BinaryReader r)
        {
            string name = r.ReadString();
            string text = r.ReadString();
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.Length > 240) text = text.Substring(0, 240);
            string line = (string.IsNullOrWhiteSpace(name) ? "Player" : name) + ": " + text;
            AddChatLine(line);
            if (IsHost)
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    if (Clients[i] != from)
                    {
                        SendTo(Clients[i], MsgType.Chat, w =>
                        {
                            Wire.WriteString(w, name);
                            Wire.WriteString(w, text);
                        });
                    }
                }
            }
        }

        internal void SendChat(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.Length > 240) text = text.Substring(0, 240);
            if (IsHost)
            {
                AddChatLine(PlayerName + ": " + text);
                for (int i = 0; i < Clients.Count; i++)
                {
                    SendTo(Clients[i], MsgType.Chat, w =>
                    {
                        Wire.WriteString(w, PlayerName);
                        Wire.WriteString(w, text);
                    });
                }
            }
            else if (IsClient)
            {
                AddChatLine(PlayerName + ": " + text);
                Send(MsgType.Chat, w =>
                {
                    Wire.WriteString(w, PlayerName);
                    Wire.WriteString(w, text);
                });
            }
        }

        internal void AddChatLine(string line)
        {
            ChatLog.Add(line);
            while (ChatLog.Count > 10)
            {
                ChatLog.RemoveAt(0);
            }
            Plugin.Info("Chat: " + line);
        }

        internal void SendHostVoice(byte[] data, uint sequence)
        {
            if (!IsHost || data == null || data.Length == 0)
            {
                return;
            }
            for (int i = 0; i < Clients.Count; i++)
            {
                SendVoicePacket(Clients[i], 0, sequence, data);
            }
        }

        internal void SendVoiceMesh(byte[] data, uint sequence)
        {
            if (!IsClient || data == null || data.Length == 0)
            {
                return;
            }
            int speaker = LocalSessionId > 0 ? LocalSessionId : 0;
            byte[] payload;
            using (MemoryStream ms = new MemoryStream(data.Length + 16))
            {
                using (BinaryWriter writer = new BinaryWriter(ms, Encoding.UTF8))
                {
                    WriteVoicePacket(writer, speaker, sequence, data);
                }
                payload = ms.ToArray();
            }
            if (peer != null && peer.Alive)
            {
                peer.Send(MsgType.Voice, payload);
            }
            SteamPeer[] voicePeers = SteamTransport.GetVoicePeers();
            for (int i = 0; i < voicePeers.Length; i++)
            {
                SteamPeer voicePeer = voicePeers[i];
                if (voicePeer != null && voicePeer != peer && voicePeer.Alive)
                {
                    voicePeer.Send(MsgType.Voice, payload);
                }
            }
        }

        private void SendVoicePacket(ClientSession to, int speaker, uint sequence, byte[] data)
        {
            if (to == null || data == null)
            {
                return;
            }
            SendTo(to, MsgType.Voice, w => WriteVoicePacket(w, speaker, sequence, data));
        }

        private static void WriteVoicePacket(
            BinaryWriter writer, int speaker, uint sequence, byte[] data)
        {
            writer.Write(speaker);
            writer.Write(sequence);
            writer.Write(data.Length);
            writer.Write(data);
        }

        internal void RemoveClient(ClientSession session, string reason)
        {
            if (session == null) return;
            if (Clients.Remove(session))
            {
                try { ReleaseClientBrain(session); } catch { }
                try { session.Peer?.Close(); } catch { }
                SyncPrimaryClient();
                BroadcastPlayerList();
                BroadcastVoicePeers();
                SteamLobby.UpdateHostData();
                Plugin.Info("Client removed: " + session.Name + " (" + reason + ")");
                SetStatus(session.Name + " left. " + reason);
                Notice(session.Name + " left.");
            }
        }

        private void SyncPrimaryClient()
        {
            if (!IsHost) return;
            if (Clients.Count > 0)
            {
                ClientSession first = Clients[0];
                peer = first.Peer;
                remoteConnected = true;
                RemoteName = first.Name;
                RemoteSide = first.Side;
                ClientReady = first.Ready;
                clientSceneReady = first.SceneReady;
                clientBattleReady = first.BattleReady;
            }
            else
            {
                peer = null;
                remoteConnected = false;
                RemoteName = "";
                RemoteSide = -1;
                ClientReady = false;
                clientSceneReady = false;
                clientBattleReady = false;
            }
        }

        internal bool AllClientsSceneReady()
        {
            if (Clients.Count == 0) return true;
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] == null || !Clients[i].SceneReady) return false;
            }
            return true;
        }

        internal bool AllClientsBattleReady()
        {
            if (Clients.Count == 0) return true;
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] == null || !Clients[i].BattleReady) return false;
            }
            return true;
        }

        internal bool ClientsAll(System.Func<ClientSession, bool> predicate)
        {
            if (Clients.Count == 0) return true;
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] == null || !predicate(Clients[i])) return false;
            }
            return true;
        }

        internal bool Send(MsgType type, Action<BinaryWriter> writer)
        {
            if (IsHost)
            {
                bool sent = false;
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession session = Clients[i];
                    if (session != null && session.Alive)
                    {
                        sent |= session.Peer.Send(type, writer);
                    }
                }
                return sent;
            }
            if (peer == null || !remoteConnected)
            {
                return false;
            }
            return peer.Send(type, writer);
        }

        internal bool Send(MsgType type, byte[] payload)
        {
            if (IsHost)
            {
                bool sent = false;
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession session = Clients[i];
                    if (session != null && session.Alive)
                    {
                        sent |= session.Peer.Send(type, payload);
                    }
                }
                return sent;
            }
            if (peer == null || !remoteConnected)
            {
                return false;
            }
            return peer.Send(type, payload);
        }

        internal bool SendTo(ClientSession to, MsgType type, Action<BinaryWriter> writer)
        {
            return to != null && to.Alive && to.Peer.Send(type, writer);
        }

        internal bool SendTo(ClientSession to, MsgType type, byte[] payload)
        {
            return to != null && to.Alive && to.Peer.Send(type, payload);
        }

        private void DrainNetwork()
        {
            if (IsHost)
            {
                ClientSession[] snapshot = Clients.ToArray();
                for (int i = 0; i < snapshot.Length; i++)
                {
                    ClientSession session = snapshot[i];
                    if (session == null || session.Peer == null) continue;
                    NetMessage msg;
                    int guard = 0;
                    while (guard++ < 256 && session.Peer.TryDequeue(out msg))
                    {
                        try
                        {
                            session.LastMessageAt = Time.unscaledTime;
                            if (Plugin.Verbose)
                            {
                                Plugin.Info("Msg " + msg.Type + " from " + session.Name + " len " + (msg.Payload != null ? msg.Payload.Length : 0));
                            }
                            HandleMessage(session, msg);
                        }
                        catch (Exception ex)
                        {
                            Plugin.Error("Message " + msg.Type + " from " + session.Name + " failed: " + ex);
                        }
                    }
                }
                return;
            }
            if (peer == null)
            {
                return;
            }
            NetMessage message;
            int guardClient = 0;
            while (guardClient++ < 512 && peer != null && peer.TryDequeue(out message))
            {
                try
                {
                    lastPeerMessageAt = Time.unscaledTime;
                    if (Plugin.Verbose)
                    {
                        Plugin.Info("Msg " + message.Type + " from host len "
                            + (message.Payload != null ? message.Payload.Length : 0));
                    }
                    HandleMessage(null, message);
                }
                catch (Exception ex)
                {
                    Plugin.Error("Message " + message.Type + " failed: " + ex);
                }
            }
            SteamPeer[] voicePeers = SteamTransport.GetVoicePeers();
            for (int i = 0; i < voicePeers.Length; i++)
            {
                SteamPeer voicePeer = voicePeers[i];
                if (voicePeer == null || !voicePeer.Alive || ReferenceEquals(voicePeer, peer))
                {
                    continue;
                }
                int guardVoice = 0;
                while (guardVoice++ < 256 && voicePeer.TryDequeue(out message))
                {
                    if (message.Type != MsgType.Voice)
                    {
                        continue;
                    }
                    try
                    {
                        HandleMessage(null, message);
                    }
                    catch (Exception ex)
                    {
                        Plugin.Error("Voice message from mesh peer failed: " + ex);
                    }
                }
            }
        }

        private void HandleMessage(ClientSession from, NetMessage msg)
        {
            if (msg.Type == MsgType.FightStarted || msg.Type == MsgType.BattleReady ||
                msg.Type == MsgType.Resync)
            {
                Plugin.Info("Msg " + msg.Type + " received: from=" +
                    (from != null ? from.Name : "host") + " len=" +
                    (msg.Payload != null ? msg.Payload.Length : 0) +
                    " role=" + (IsHost ? "host" : IsClient ? "client" : "none"));
            }
            using (MemoryStream ms = new MemoryStream(msg.Payload ?? Array.Empty<byte>()))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
            {
                switch (msg.Type)
                {
                    case MsgType.Hello:
                        HandleHello(from, r);
                        break;
                    case MsgType.Welcome:
                        HandleWelcome(r);
                        break;
                    case MsgType.Side:
                        if (IsHost)
                        {
                            HandleSide(from, r);
                        }
                        else
                        {
                            int side = Mathf.Clamp(r.ReadInt32(), 0, 1);
                            RemoteSide = side;
                            if (!battleActive) ResetReadiness(false);
                            SetStatus("Host is " + SideName(RemoteSide));
                        }
                        break;
                    case MsgType.YourSide:
                        if (IsClient)
                        {
                            LocalSide = Mathf.Clamp(r.ReadInt32(), 0, 1);
                            if (!battleActive) ResetReadiness(false);
                        }
                        break;
                    case MsgType.RoomRules:
                        bool coop = r.ReadBoolean();
                        int hostSide = Mathf.Clamp(r.ReadInt32(), 0, 1);
                        if (r.BaseStream.Position < r.BaseStream.Length)
                        {
                            r.ReadInt32(); // max clients, informational
                        }
                        if (IsClient && !battleActive)
                        {
                            Cooperative = coop;
                            RemoteSide = hostSide;
                            if (!Cooperative && LocalSide == hostSide)
                            {
                                LocalSide = 1 - hostSide;
                            }
                            else if (testClient && Plugin.TestCoop) SendSide(hostSide);
                            ResetReadiness(false);
                        }
                        break;
                    case MsgType.StartBattle:
                        HandleStartBattle(r);
                        break;
                    case MsgType.SceneReady:
                        HandleSceneReady(from, r);
                        break;
                    case MsgType.Scenario:
                        HandleScenario(from, r);
                        break;
                    case MsgType.FightStarted:
                        HandleFightStarted(r);
                        break;
                    case MsgType.BackToSetup:
                        HandleBackToSetup(r);
                        break;
                    case MsgType.BattleReady:
                        HandleBattleReady(from, r);
                        break;
                    case MsgType.UnitSpawn:
                        HandleUnitSpawn(r);
                        break;
                    case MsgType.VehicleSpawn:
                        HandleVehicleSpawn(r);
                        break;
                    case MsgType.Snapshot:
                        HandleSnapshot(r);
                        break;
                    case MsgType.Mode:
                        HandleMode(r);
                        break;
                    case MsgType.Ready:
                        HandleReady(from, r);
                        break;
                    case MsgType.ReadyState:
                        HandleReadyState(r);
                        break;
                    case MsgType.CaptureState:
                        HandleCaptureState(r);
                        break;
                    case MsgType.CaptureWin:
                        HandleCaptureWin(r);
                        break;
                    case MsgType.MatchWin:
                        HandleMatchWin(r);
                        break;
                    case MsgType.KillEvent:
                        HandleKillEvent(r);
                        break;
                    case MsgType.PlayerList:
                        HandlePlayerList(r);
                        break;
                    case MsgType.Chat:
                        HandleChat(from, r);
                        break;
                    case MsgType.Voice:
                        VoiceChat.HandlePacket(from, r);
                        break;
                    case MsgType.Deploy:
                        if (IsHost)
                        {
                            HandleDeployRequest(from, r);
                        }
                        break;
                    case MsgType.DeployPending:
                        if (IsClient)
                        {
                            HandleDeployPending(r);
                        }
                        break;
                    case MsgType.DeployResult:
                        if (IsClient)
                        {
                            HandleDeployResult(r);
                        }
                        break;
                    case MsgType.RespawnConfig:
                        if (IsClient)
                        {
                            RespawnDelay = Mathf.Clamp(r.ReadSingle(), 3f, 30f);
                        }
                        break;
                    case MsgType.VoicePeers:
                        if (IsClient)
                        {
                            HandleVoicePeers(r);
                        }
                        break;
                    case MsgType.GiveUp:
                        if (IsHost)
                        {
                            HandleGiveUp(from, r);
                        }
                        break;
                    case MsgType.Resync:
                        if (IsClient)
                        {
                            HandleResync();
                        }
                        break;
                    case MsgType.Kick:
                        if (IsClient)
                        {
                            string kickReason = r.ReadString();
                            OnPeerLost(string.IsNullOrEmpty(kickReason) ? "Kicked by the host" : "Kicked: " + kickReason);
                        }
                        break;
                    case MsgType.ClientUnit:
                        if (IsClient && battleActive)
                        {
                            AssignedClientUnitId = r.ReadInt32();
                            Plugin.Info("Host assigned client unit " + AssignedClientUnitId);
                            TryPossessAssignedUnit();
                        }
                        break;
                    case MsgType.ClientInput:
                        HandleClientInput(from, r);
                        break;
                    case MsgType.DroneInput:
                        HandleDroneInput(r);
                        break;
                    case MsgType.ClientPossess:
                        HandleClientPossess(from, r);
                        break;
                    case MsgType.ClientPossessConfirmed:
                        int confirmed = r.ReadInt32();
                        if (IsClient && battleActive && confirmed == LocalPossessedId)
                            confirmedClientUnitId = confirmed;
                        break;
                    case MsgType.ClientRelease:
                        HandleClientRelease(from, r);
                        break;
                    case MsgType.HostPossess:
                        HandleHostPossess(r);
                        break;
                    case MsgType.HostRelease:
                        HandleHostRelease(r);
                        break;
                    case MsgType.PossessDenied:
                        HandlePossessDenied(r);
                        break;
                    case MsgType.Shot:
                        HandleShot(r);
                        break;
                    case MsgType.Explosion:
                        HandleExplosion(r);
                        break;
                    case MsgType.BodyHit:
                        HandleBodyHit(r);
                        break;
                    case MsgType.Notice:
                        Notice(r.ReadString());
                        break;
                    case MsgType.Ping:
                        if (IsHost && from != null)
                        {
                            SendTo(from, MsgType.Pong, w => w.Write(Time.realtimeSinceStartup));
                        }
                        else if (IsClient)
                        {
                            Send(MsgType.Pong, w => w.Write(Time.realtimeSinceStartup));
                        }
                        break;
                    case MsgType.Pong:
                        break;
                    case MsgType.Disconnect:
                        if (IsHost && from != null)
                        {
                            RemoveClient(from, "The player disconnected");
                        }
                        else
                        {
                            OnPeerLost("The host disconnected");
                        }
                        break;
                    default:
                        Plugin.VerboseInfo("Unknown message " + msg.Type);
                        break;
                }
            }
        }

        private void HandleHello(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            int version = r.ReadInt32();
            string name = r.ReadString();
            int side = r.ReadInt32();
            bool autoPossess = r.ReadBoolean();
            if (version != ProtocolVersion)
            {
                Plugin.Warn("Protocol mismatch " + version + " vs " + ProtocolVersion);
                SendTo(from, MsgType.Notice, w => Wire.WriteString(w, UpdateChecker.ProtocolHint()));
                RemoveClient(from, "Protocol mismatch");
                return;
            }
            from.Name = string.IsNullOrWhiteSpace(name) ? ("Player " + from.Id) : name.Trim();
            if (Cooperative)
            {
                from.Side = Mathf.Clamp(side, 0, 1);
            }
            from.AutoPossess = autoPossess;
            from.LastMessageAt = Time.unscaledTime;
            SyncPrimaryClient();
            SetStatus("Connected: " + from.Name + " (" + SideName(from.Side) + ")");
            Plugin.Info("Hello from " + from.Name + ", side " + from.Side + ", id " + from.Id);
            SendWelcome(from);
            BroadcastPlayerList();
        }

        private void HandleWelcome(BinaryReader r)
        {
            int version = r.ReadInt32();
            string name = r.ReadString();
            int side = r.ReadInt32();
            string map = r.ReadString();
            bool hostBattle = r.ReadBoolean();
            int max = r.ReadInt32();
            int sessionId = r.ReadInt32();
            int yourSide = Mathf.Clamp(r.ReadInt32(), 0, 1);
            int maxClients = r.ReadInt32();
            bool coop = r.ReadBoolean();
            if (version != ProtocolVersion)
            {
                SetStatus(UpdateChecker.ProtocolHint());
                ClosePeer();
                return;
            }
            RemoteName = name;
            RemoteSide = Mathf.Clamp(side, 0, 1);
            SelectedMap = map;
            LocalSessionId = sessionId;
            LocalSide = yourSide;
            Cooperative = coop;
            welcomeReceived = true;
            nextHelloRetryAt = 0f;
            if (!Cooperative && LocalSide == RemoteSide)
            {
                LocalSide = 1 - RemoteSide;
            }
            SetStatus("Connected to " + RemoteName + " (" + SideName(RemoteSide) + ").");
            Plugin.Info("Welcome from " + RemoteName + ", map " + map + ", battle=" + hostBattle +
                ", session " + sessionId + "/" + maxClients);
            if (Director != null)
            {
                Director.MaxSoldiers = Mathf.Max(Director.MaxSoldiers, max);
            }
        }

        private void HandleStartBattle(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            Plugin.Info("StartBattle received (client); loading=" + loading +
                ", scene=" + CurrentScene);
            if (loading && CurrentScene == "MainMenu" &&
                Time.unscaledTime - loadingAt >= 10f)
            {
                Plugin.Warn("StartBattle while stuck in MainMenu; clearing loading flag");
                loading = false;
                loadingAt = 0f;
            }
            if (loading)
            {
                if (Time.unscaledTime - loadingAt < 10f)
                {
                    Plugin.VerboseInfo("Duplicate StartBattle ignored while loading");
                    return;
                }
                // The previous load never completed (usually because the
                // client was still in the menu when the host sent StartBattle).
                Plugin.Warn("StartBattle retried after a stuck load (" +
                    (Time.unscaledTime - loadingAt).ToString("0.0") + " s)");
                loading = false;
            }
            string map = r.ReadString();
            int mode = r.ReadInt32();
            string roster0 = r.ReadString();
            string roster1 = r.ReadString();
            int hostSide = r.ReadInt32();
            int max = r.ReadInt32();
            SelectedMap = map;
            RemoteSide = Mathf.Clamp(hostSide, 0, 1);
            BattleSetup.Map = map;
            BattleSetup.Mode = GameMode.Sandbox;
            try
            {
                ApplyRemoteRoster(roster0, roster1, LocalSide, RemoteSide, true, false);
            }
            catch (Exception ex)
            {
                Plugin.Error("ApplyRemoteRoster failed; loading the map anyway: " + ex);
            }
            Plugin.Info("Client entering battle scene " + map + " (mode " + mode + ")");
            SetStatus("Loading " + MapName(map) + "...");
            loading = true;
            loadingAt = Time.unscaledTime;
            if (!(IsBattleMap(CurrentScene) && Editor != null && CurrentScene == map))
            {
                LoadingScreen.Load(map, true);
            }
            else
            {
                loading = false;
                loadingAt = 0f;
                SendSceneReady();
            }
        }

        private void HandleSceneReady(ClientSession from, BinaryReader r)
        {
            string map = r.ReadString();
            int side = r.ReadInt32();
            if (!IsHost || from == null)
            {
                return;
            }
            if (map != CurrentScene && IsBattleMap(CurrentScene))
            {
                Plugin.Warn("Client scene '" + map + "' but host is in '" + CurrentScene + "'");
                return;
            }
            from.SceneReady = true;
            if (side >= 0 && side <= 1)
            {
                from.Side = side;
            }
            SyncPrimaryClient();
            Plugin.Info("Client scene ready: " + map + " (" + from.Name + ")");
            SetStatus(from.Name + " is ready.");
            BroadcastPlayerList();
            if (battleActive)
            {
                if (AllClientsSceneReady())
                {
                    SendFightStartedNow(true);
                }
            }
            else
            {
                SendScenarioNow();
            }
        }

        private void HandleBattleReady(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            int revision = r.ReadInt32();
            if (!battleActive || revision != announcedFightRevision || from.BattleReady)
            {
                Plugin.Info("BattleReady ignored: from=" + from.Name + " rev=" + revision +
                    " announced=" + announcedFightRevision + " active=" + battleActive +
                    " already=" + from.BattleReady);
                return;
            }
            if (Plugin.TestBlockBattleReady > 0 &&
                testBlockedBattleReady < Plugin.TestBlockBattleReady)
            {
                testBlockedBattleReady++;
                Plugin.Info("TEST: ignoring BattleReady " + testBlockedBattleReady +
                    "/" + Plugin.TestBlockBattleReady);
                return;
            }
            from.BattleReady = true;
            SyncPrimaryClient();
            if (from.ControlledId > 0)
            {
                SendTo(from, MsgType.ClientUnit, w => w.Write(from.ControlledId));
            }
            Plugin.Info("Client battle ready for revision " + revision + " (" + from.Name + ")");
            if (AllClientsBattleReady())
            {
                NextSnapshotAt = 0f;
                SetStatus("Battle synchronized.");
            }
            else
            {
                SetStatus("Waiting for other players to synchronize...");
            }
        }

        private void HandlePossessDenied(BinaryReader r)
        {
            string reason = r.ReadString();
            Plugin.Warn("Possession denied: " + reason);
            if (Director != null && Director.Possessed != null && IsClient)
            {
                bool old = suppressNetwork;
                suppressNetwork = true;
                try { Director.Release(); } finally { suppressNetwork = old; }
            }
            Notice("Cannot take that soldier: " + reason);
        }

        internal void SetStatus(string text)
        {
            Status = ModText.Dynamic(text);
            StatusUntil = Time.unscaledTime + 8f;
            Plugin.Info("Status: " + text);
        }

        internal void OnUpdateAvailable(string latest)
        {
            SetStatus("Р”РѕСЃС‚СѓРїРЅРѕ РѕР±РЅРѕРІР»РµРЅРёРµ РјРѕРґР°: " + latest + ". РЎРєР°С‡Р°С‚СЊ: " + UpdateChecker.DownloadUrl);
            Notice("РћР±РЅРѕРІР»РµРЅРёРµ РјРѕРґР°: " + latest + ". РЎРєР°С‡Р°С‚СЊ: " + UpdateChecker.DownloadUrl);
        }

        internal void Notice(string text)
        {
            try
            {
                if (BattleDirector.Instance != null)
                {
                    BattleDirector.Instance.Notice?.Invoke(ModText.Dynamic(text));
                }
            }
            catch
            {
            }
            Plugin.Info("Notice: " + text);
        }

        internal static string SideName(int side)
        {
            try
            {
                if (BattleDirector.Instance != null && BattleDirector.Instance.Teams != null &&
                    side >= 0 && side < BattleDirector.Instance.Teams.Length)
                {
                    return BattleDirector.Instance.Teams[side].Name;
                }
            }
            catch
            {
            }
            return side == 0 ? "Alpha" : "Bravo";
        }

        internal static string MapName(string scene)
        {
            for (int i = 0; i < SceneFlow.Maps.Length; i++)
            {
                if (SceneFlow.Maps[i].Scene == scene)
                {
                    return SceneFlow.Maps[i].Name;
                }
            }
            return scene;
        }

        [System.Runtime.InteropServices.DllImport("ws2_32.dll")]
        private static extern int getsockname(IntPtr socket, byte[] name, ref int nameLength);

        [System.Runtime.InteropServices.DllImport("ws2_32.dll", CharSet = System.Runtime.InteropServices.CharSet.Ansi)]
        private static extern IntPtr gethostbyname(string name);
        private struct WindowsHostEntry
        {
            public IntPtr Name;
            public IntPtr Aliases;
            public short AddressType;
            public short AddressLength;
            public IntPtr Addresses;
        }

        private static List<string> cachedLocalAddresses;

        internal static unsafe List<string> LocalAddresses()
        {
            if (cachedLocalAddresses != null) return cachedLocalAddresses;
            List<string> list = new List<string>();
            try
            {
                IntPtr result = gethostbyname(Dns.GetHostName());
                if (result != IntPtr.Zero)
                {
                    WindowsHostEntry entry = *(WindowsHostEntry*)result.ToPointer();
                    if (entry.AddressType == (short)AddressFamily.InterNetwork && entry.AddressLength == 4 && entry.Addresses != IntPtr.Zero)
                    {
                        for (int i = 0; i < 128; i++)
                        {
                            IntPtr pointer = ((IntPtr*)entry.Addresses.ToPointer())[i];
                            if (pointer == IntPtr.Zero) break;
                            uint raw = *(uint*)pointer.ToPointer();
                            var address = new IPAddress((long)raw);
                            if (!IPAddress.IsLoopback(address) && !list.Contains(address.ToString()))
                            {
                                list.Add(address.ToString());
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            if (list.Count > 0)
            {
                return cachedLocalAddresses = list;
            }
            try
            {
                using (Socket probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    probe.Connect(new IPEndPoint(IPAddress.Parse("8.8.8.8"), 65530));
                    byte[] addr = new byte[16];
                    int len = 16;
                    if (getsockname(probe.Handle, addr, ref len) == 0)
                    {
                        uint raw = (uint)(addr[4] | (addr[5] << 8) | (addr[6] << 16) | (addr[7] << 24));
                        if (raw != 0)
                        {
                            IPAddress ip = new IPAddress((long)raw);
                            if (!IPAddress.IsLoopback(ip))
                            {
                                list.Add(ip.ToString());
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            if (list.Count == 0)
            {
                list.Add("127.0.0.1");
            }
            return cachedLocalAddresses = list;
        }

        private void ApplyRemoteRoster(string roster0, string roster1, int localSide, int forcedRemoteSide, bool allRemote, bool takeLocalIncoming)
        {
            for (int side = 0; side < BattleSetup.Teams.Length; side++)
            {
                bool apply = side != localSide && (allRemote || side == forcedRemoteSide);
                if (takeLocalIncoming && side == localSide) apply = true;
                if (!apply) continue;
                ApplyRemoteRosterSide(side, side == 0 ? roster0 : roster1);
            }
        }

        private void ApplyRemoteRosterSide(int side, string roster)
        {
            if (side < 0 || side >= BattleSetup.Teams.Length || string.IsNullOrEmpty(roster))
            {
                return;
            }
            TeamRoster previous = BattleSetup.Teams[side];
            if (GameAccess.ApplyRosterJson(side, roster))
            {
                if (!ReferenceEquals(previous, remoteRosters[side]))
                {
                    offlineRosters[side] = previous;
                }
                remoteRosters[side] = BattleSetup.Teams[side];
            }
        }

        private void RememberEditorSettings()
        {
            if (Editor == sessionEditor)
            {
                return;
            }
            sessionEditor = Editor;
            offlineWin = Editor.Win;
            offlineEditorTeam = GameAccess.GetEditorTeam(Editor);
            editorTeamRestricted = false;
        }

        private void RestoreSessionSettings()
        {
            for (int side = 0; side < remoteRosters.Length; side++)
            {
                if (remoteRosters[side] != null && ReferenceEquals(BattleSetup.Teams[side], remoteRosters[side]))
                {
                    BattleSetup.Teams[side] = offlineRosters[side];
                }
                remoteRosters[side] = null;
                offlineRosters[side] = null;
            }

            if (sessionEditor != null)
            {
                sessionEditor.Win = offlineWin;
                if (editorTeamRestricted)
                {
                    GameAccess.SetEditorTeam(sessionEditor, offlineEditorTeam);
                    GameAccess.RestrictEditorTeam(sessionEditor, -1);
                }
            }
            sessionEditor = null;
            editorTeamRestricted = false;
        }

        public void Disconnect()
        {
            CloseSession("Disconnected by the player");
        }

        private void CloseSession(string reason)
        {
            if (IsHost && Clients.Count > 0)
            {
                Send(MsgType.Disconnect, w => { });
            }
            else if (IsClient && Connected)
            {
                Send(MsgType.Disconnect, w => { });
            }
            ClosePeer();
            if (server != null)
            {
                server.Stop();
                server = null;
            }
            bool restoreClientBattle = IsClient && Editor != null && (battleActive || !Editor.enabled);
            Role = NetRole.None;
            RestoreBackgroundSetting();
            remoteConnected = false;
            RemoteName = "";
            RemoteSide = -1;
            LocalSessionId = 0;
            welcomeReceived = false;
            nextHelloRetryAt = 0f;
            Clients.Clear();
            ClientPlayers.Clear();
            battleActive = false;
            replicasReady = false;
            clientBattleReady = false;
            clientSceneReady = false;
            hostSceneReady = false;
            loading = false;
            loadingAt = 0f;
            HostReady = false;
            ClientReady = false;
            NextReadyCheckAt = 0f;
            if (CapturePoints != null) CapturePoints.Stop();
            ClearBattleMaps();
            RestoreSessionSettings();
            if (SteamLobby.InLobby || SteamLobby.Creating)
            {
                SteamLobby.Leave();
            }
            if (restoreClientBattle)
            {
                ReturnClientToSetup(reason);
            }
            SetStatus(reason);
            PanelOpen = true;
        }

        private void ClosePeer()
        {
            connectionGeneration++;
            hasPendingFight = false;
            pendingFightScenario = null;
            if (IsHost)
            {
                if (UseSteam)
                {
                    SteamTransport.StopHost();
                }
                for (int i = 0; i < Clients.Count; i++)
                {
                    try { Clients[i].Peer?.Close(); } catch { }
                }
                Clients.Clear();
                peer = null;
            }
            else if (peer != null)
            {
                peer.Close();
                peer = null;
            }
            remoteConnected = false;
            if (server != null)
            {
                server.Stop();
                server = null;
            }
            VoiceChat.Reset();
        }

        private void OnPeerLost(string reason)
        {
            if (Role == NetRole.None)
            {
                return;
            }
            Plugin.Warn("Peer lost: " + reason);
            bool restoreClientBattle = IsClient && Editor != null && (battleActive || !Editor.enabled);
            ClosePeer();
            if (server != null)
            {
                server.Stop();
                server = null;
            }
            if (SteamLobby.InLobby || SteamLobby.Creating)
            {
                SteamLobby.Leave();
            }
            Role = NetRole.None;
            RestoreBackgroundSetting();
            remoteConnected = false;
            RemoteName = "";
            welcomeReceived = false;
            nextHelloRetryAt = 0f;
            battleActive = false;
            replicasReady = false;
            clientBattleReady = false;
            clientSceneReady = false;
            HostReady = false;
            ClientReady = false;
            NextReadyCheckAt = 0f;
            if (CapturePoints != null) CapturePoints.Stop();
            ClearBattleMaps();
            RestoreSessionSettings();
            if (restoreClientBattle)
            {
                ReturnClientToSetup(reason);
            }
            SetStatus(reason);
            Notice(reason);
            PanelOpen = true;
        }

        private void ReturnClientToSetup(string reason)
        {
            if (Director != null && Director.Possessed != null)
            {
                bool old = suppressNetwork;
                suppressNetwork = true;
                try { Director.Release(); } finally { suppressNetwork = old; }
            }
            if (Editor != null)
            {
                Editor.enabled = true;
                GameAccess.ShowEditorCanvas(Editor);
                applyingRemote = true;
                suppressNetwork = true;
                try
                {
                    Editor.BackToSetup();
                }
                catch (Exception ex)
                {
                    Plugin.Warn("Return to setup after disconnect failed: " + ex.Message);
                }
                finally
                {
                    applyingRemote = false;
                    suppressNetwork = false;
                }
                ClearRoundOrdnance();
                Notice("Connection lost - back to the setup.");
            }
            battleActive = false;
            replicasReady = false;
            clientBattleReady = false;
            ResetReadiness(false);
            if (CapturePoints != null) CapturePoints.Stop();
            PanelOpen = true;
        }

        private Vehicle testDrivenVehicle;
        private Vector3 testVehicleStart;
        private bool testVehicleMoved;
        private bool testVehicleBoarded;
        private bool testVehicleExited;

        private void CheckTestVehicleActions()
        {
            if (!ClientControlledBrain || !ClientControlledBrain.Body)
            {
                return;
            }
            ArenaTarget rider = ClientControlledBrain.Body;
            if (!testVehicleBoarded && rider.Seated && rider.SeatRole == SeatRole.Driver)
            {
                testVehicleBoarded = true;
                testDrivenVehicle = rider.Vehicle;
                testVehicleStart = testDrivenVehicle.transform.position;
                Plugin.Info("TEST: host accepted client boarding request for the driver's seat");
            }
            if (!testVehicleMoved && testDrivenVehicle &&
                (testDrivenVehicle.transform.position - testVehicleStart).sqrMagnitude > 1f)
            {
                testVehicleMoved = true;
                Plugin.Info("TEST: buggy moved with client input");
            }
            if (testVehicleBoarded && !testVehicleExited && !rider.Vehicle)
            {
                testVehicleExited = true;
                Plugin.Info("TEST: host accepted client exit from vehicle");
            }
        }

        private bool testCloseExplosionDone;
        private bool testSecondRoundReady;
        private bool testClientSawBattle;

        private void UpdateTestDriver()
        {
            if (!testHost && !testClient && !Plugin.SkipBoot)
            {
                return;
            }
            RunCombatFeedbackTest();
            if (!testBootSkipped && CurrentScene == "Boot" && Time.unscaledTime > 2f)
            {
                testBootSkipped = true;
                Plugin.Info("TEST: skipping boot screens");
                SceneManager.LoadSceneAsync("MainMenu");
                return;
            }
            if (!testHost && !testClient)
            {
                return;
            }
            if (battleActive && testBattleAt <= 0f)
            {
                testBattleAt = Time.unscaledTime;
            }
            if (testHost)
            {
                if (Role == NetRole.None && CurrentScene == "MainMenu")
                {
                    if (testStartAt == 0f)
                    {
                        testStartAt = Time.unscaledTime + 2f;
                    }
                    if (Time.unscaledTime >= testStartAt)
                    {
                        CreateRoom();
                        testStartAt = Time.unscaledTime + 1.5f;
                    }
                    return;
                }
                if (Role == NetRole.Host && Editor == null && CurrentScene == "MainMenu" && Connected && !testMapSent && Time.unscaledTime >= testStartAt)
                {
                    testMapSent = true;
                    SelectedMap = "CombatZone";
                    SendStartBattle();
                }
                if (Editor != null && IsBattleMap(CurrentScene))
                {
                    if (!testScenarioAdded && Time.unscaledTime >= testStartAt)
                    {
                        if (Plugin.TestCaptureMode && ModeChoice != SessionGameMode.CapturePoints)
                        {
                            SetMode(SessionGameMode.CapturePoints);
                        }
                        AddTestScenario();
                        testScenarioAdded = true;
                        testFightAt = Time.unscaledTime + Plugin.TestFightDelay;
                    }
                    if (testScenarioAdded && !testFightStarted && Time.unscaledTime >= testFightAt)
                    {
                        testFightStarted = true;
                        if (Plugin.TestReadyFlow)
                        {
                            Plugin.Info("TEST: host presses READY");
                            HostReady = true;
                            MaybeStartReadyFight();
                        }
                        else
                        {
                            Plugin.Info("TEST: host starting fight");
                            bool old = suppressNetwork;
                            suppressNetwork = false;
                            HostReady = true;
                            ClientReady = Connected;
                            allowFightStart = true;
                            Editor.StartFight();
                            allowFightStart = false;
                            suppressNetwork = old;
                        }
                        AutoPossessScheduled = true;
                        AutoPossessDeadline = Time.unscaledTime + 20f;
                        NextAutoPossessAt = Time.unscaledTime + 1f;
                        testBattleAt = Time.unscaledTime;
                    }
                    if (Plugin.TestCloseExplosion && battleActive && !testCloseExplosionDone && ClientControlledBrain &&
                        Time.unscaledTime - testBattleAt > 11f)
                    {
                        testCloseExplosionDone = true;
                        ArenaTarget target = ClientControlledBrain.Body;
                        Vector3 centre = target.Body.Pelvis.Body.position + Vector3.right * 1.2f;
                        Director.Host.Detonate(centre, Director.Possessed != null ? Director.Possessed.Body : null, 0.7f, 0.5f);
                        Plugin.Info("TEST: near-client blast at " + centre + " health=" + target.Health);
                    }
                    CombatBrain killTarget = Clients.Count > 0 ? Clients[0].ControlledBrain : null;
                    if (Plugin.TestKillClient && battleActive && !testKillClientDone &&
                        killTarget != null && killTarget.Alive &&
                        Time.unscaledTime - testBattleAt > 6f)
                    {
                        testKillClientDone = true;
                        killTarget.Body.Vitals.Kill(DeathCause.BloodLoss);
                        Plugin.Info("TEST: killed client soldier net " + GetBrainId(killTarget));
                    }
                    CombatBrain woundTarget = Clients.Count > 0 ? Clients[0].ControlledBrain : null;
                    if (Plugin.TestWoundClient && testFightStarted && !testWoundDone && woundTarget != null && woundTarget.Body != null && Time.unscaledTime - testBattleAt > 8f)
                    {
                        testWoundDone = true;
                        try
                        {
                            HitZone leg = woundTarget.Body.Body.Shins[1];
                            if (leg != null && leg.Body != null)
                            {
                                Vector3 point = leg.Body.position;
                                Director.Host.Strike(Director.Possessed != null ? Director.Possessed.Body : null, leg, point, Vector3.up, Vector3.forward, 45f, false);
                                Plugin.Info("TEST: wounded client leg");
                            }
                        }
                        catch (Exception ex)
                        {
                            Plugin.Warn("TEST wound failed: " + ex.Message);
                        }
                    }
                    if (Plugin.TestVehicleActions && battleActive)
                    {
                        CheckTestVehicleActions();
                    }
                    if (Plugin.TestClientActions && !Plugin.TestVehicleActions && !Plugin.TestWoundClient && battleActive && ClientControlledBrain &&
                        Time.unscaledTime - testBattleAt > 10f)
                    {
                        if (!testDrivenVehicle)
                        {
                            foreach (Vehicle vehicle in Vehicle.All)
                            {
                                if (vehicle && ClientControlledBrain.Body.MountAtOnce(vehicle, Vehicle.Driver))
                                {
                                    testDrivenVehicle = vehicle;
                                    testVehicleStart = vehicle.transform.position;
                                    Plugin.Info("TEST: client seated in " + vehicle.GetType().Name);
                                    break;
                                }
                            }
                        }
                        else if (!testVehicleMoved && (testDrivenVehicle.transform.position - testVehicleStart).sqrMagnitude > 1f)
                        {
                            testVehicleMoved = true;
                            Plugin.Info("TEST: buggy moved with client input");
                        }
                    }
                    if (Plugin.TestKillAllWin && testFightStarted && ModeChoice == SessionGameMode.KillAll && !testKillAllForced && Time.unscaledTime - testBattleAt > 10f)
                    {
                        testKillAllForced = true;
                        for (int i = 0; i < CombatBrain.All.Count; i++)
                        {
                            CombatBrain b = CombatBrain.All[i];
                            if (b && b.Team == 1 && b.Body != null && b.Body.Body != null)
                            {
                                b.Body.Health = 0f;
                                GameAccess.SetDead(b.Body.Body, true);
                            }
                        }
                        Plugin.Info("TEST: forced Bravo deaths for kill-all win");
                    }
                    if (Plugin.TestCaptureWin && testFightStarted && CapturePoints != null && CapturePoints.Active && !testCaptureWon && Time.unscaledTime - testBattleAt > 10f)
                    {
                        testCaptureWon = true;
                        for (int i = 0; i < CapturePoints.Points.Count; i++)
                        {
                            if (CapturePoints.Points[i] != null)
                            {
                                CapturePoints.Points[i].SetOwner(0);
                                CapturePoints.Points[i].Control = 1f;
                            }
                        }
                        Plugin.Info("TEST: forcing capture win for Alpha");
                    }
                    if (testFightStarted && Plugin.TestBackToSetupAfter > 0 && !testBackDone && Time.unscaledTime - testBattleAt > Plugin.TestBackToSetupAfter)
                    {
                        testBackDone = true;
                        if (Plugin.TestSoldierView && Plugin.TestRepeatBattle && Director != null && Director.Possessed)
                        {
                            ArenaTarget shooter = Director.Possessed.Body;
                            Vector3 spot = shooter.Body.Head.transform.position + Vector3.up * 6f;
                            HandGrenade.Throw(shooter, spot, Quaternion.identity, Vector3.zero);
                            SmokeScreen.Lay(spot, 2f, 10f);
                            Plugin.Info("TEST: left a live grenade and smoke at the round boundary");
                        }
                        Plugin.Info("TEST: host returns to setup");
                        if (Editor != null) Editor.BackToSetup();
                    }
                    if (Plugin.TestRepeatBattle && testBackDone && !testSecondRoundReady && !battleActive &&
                        GameAccess.Editing(Editor) && Time.unscaledTime > testBattleAt + Plugin.TestBackToSetupAfter + 2f)
                    {
                        testSecondRoundReady = true;
                        Plugin.Info("TEST: host ready for second battle");
                        ToggleLocalReady();
                    }
                }
            }
            if (testClient)
            {
                if (Plugin.TestAutoRespawn && IsClient && battleActive &&
                    LocalDeployAvailable && !spawnPending)
                {
                    Plugin.Info("TEST: auto SPAWN");
                    StartRespawnCountdown();
                }
                if (Role == NetRole.None && CurrentScene == "MainMenu")
                {
                    if (testStartAt == 0f)
                    {
                        testStartAt = Time.unscaledTime + 3f;
                    }
                    if (Time.unscaledTime >= testStartAt)
                    {
                        JoinRoom(testClientAddress);
                        testStartAt = float.MaxValue;
                    }
                }
                if (Plugin.TestReadyFlow && IsClient && Editor != null && Editor != null && GameAccess.Editing(Editor) && Connected && !testClientReadySent && Time.unscaledTime > 18f)
                {
                    testClientReadySent = true;
                    Plugin.Info("TEST: client presses READY");
                    ToggleLocalReady();
                }
                testClientSawBattle |= battleActive && replicasReady;
                if (Plugin.TestRepeatBattle && testClientSawBattle && !testSecondRoundReady &&
                    IsClient && Connected && !battleActive && Editor != null && GameAccess.Editing(Editor))
                {
                    testSecondRoundReady = true;
                    Plugin.Info("TEST: client ready for second battle");
                    ToggleLocalReady();
                }
                if (Plugin.TestChat && IsClient && Connected && !testChatSent && Time.unscaledTime > 12f)
                {
                    testChatSent = true;
                    SendChat("hello from " + PlayerName);
                }
                if (Plugin.TestClientEdit && IsClient && Editor != null && GameAccess.Editing(Editor) && !testClientEdited && Time.unscaledTime > 18f)
                {
                    List<SandboxEditor.Entry> list = GameAccess.Entries(Editor);
                    SandboxEditor.Entry e = null;
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] != null && list[i].Team == LocalSide)
                            {
                                e = list[i];
                                break;
                            }
                        }
                    }
                    if (e != null)
                    {
                        testClientEdited = true;
                        e.At += new Vector3(2f, 0f, 1f);
                        GameAccess.Live(Editor, e, false);
                        Plugin.Info("TEST: client moved entry " + e.Id + " to " + e.At);
                    }
                }
                if (IsClient && battleActive && replicasReady && Time.unscaledTime >= testNextInputAt)
                {
                    testNextInputAt = Time.unscaledTime + 0.5f;
                    if (Director != null && Director.Possessed != null)
                    {
                        Director.TestMove = new Vector2(0f, 1f);
                        Director.TestFire = false;
                    }
                }
            }
            if ((testClient || testHost) && battleActive && (replicasReady || testHost) && Director != null && Director.Possessed != null && !testFpForced)
            {
                testFpForced = true;
                Director.FirstPerson = true;
                Director.TestAim = true;
                Director.TestTurn = testClient ? 90f : 0f;
                Plugin.Info("TEST: forced first-person aim on " + (testHost ? "host" : "client"));
            }
            else if (testClient && testFpForced && Director != null && Director.TestTurn != 0f && Time.unscaledTime >= testNextStateAt - 2f)
            {
                Director.TestTurn = 0f;
            }
            if (Director != null && Director.Possessed != null && Time.unscaledTime >= testNextStateAt)
            {
                testNextStateAt = Time.unscaledTime + 2f;
                LogTestState(Director.Possessed);
            }
        }

        private void LogTestState(CombatBrain brain)
        {
            try
            {
                CarriedRifle rifle = brain.Body != null ? brain.Body.Rifle : null;
                Vector3 cam = Director != null && Director.View != null ? Director.View.transform.position : Vector3.zero;
                Vector3 head = brain.Body != null && brain.Body.Body != null ? brain.Body.Body.Head.transform.position : Vector3.zero;
                Vector3 hand = brain.Body != null && brain.Body.Body != null ? brain.Body.Body.Hands[1].transform.position : Vector3.zero;
                ScopeSight[] scopes = rifle != null ? rifle.GetComponentsInChildren<ScopeSight>(true) : null;
                ScopeSight scope = scopes != null && scopes.Length > 0 ? scopes[0] : null;
                string rifleInfo = rifle == null ? "none" : (rifle.Def.Id + " r=" + rifle.Rounds + " spare=" + rifle.Spare.Count + " held=" + rifle.Held + " stowed=" + rifle.Stowed + " scope=" + (scope != null ? scope.Live.ToString() : "null"));
                Plugin.Info("TESTSTATE " + (IsHost ? "host" : "client") +
                    " id=" + GetBrainId(brain) +
                    " first=" + (Director != null && Director.FirstPerson) +
                    " ads=" + (Director != null && Director.AimingDownSights) +
                    " ammo=" + brain.Ammo + "/" + brain.Magazine +
                    " rifle=" + rifleInfo +
                    " cam=" + cam.ToString("F2") +
                    " head=" + head.ToString("F2") +
                    " camHead=" + (cam - head).magnitude.ToString("F2") +
                    " hand=" + hand.ToString("F2") +
                    " camHand=" + (cam - hand).magnitude.ToString("F2"));
                TeamRoster r0 = BattleSetup.Teams != null && BattleSetup.Teams.Length > 0 ? BattleSetup.Teams[0] : null;
                TeamRoster r1 = BattleSetup.Teams != null && BattleSetup.Teams.Length > 1 ? BattleSetup.Teams[1] : null;
                Color a0 = Director != null && Director.Teams != null && Director.Teams.Length > 0 && Director.Teams[0].Armband != null ? Director.Teams[0].Armband.color : Color.clear;
                Color a1 = Director != null && Director.Teams != null && Director.Teams.Length > 1 && Director.Teams[1].Armband != null ? Director.Teams[1].Armband.color : Color.clear;
                UniformSkin skin = brain.GetComponent<UniformSkin>();
                Plugin.Info("TESTROSTER " + (IsHost ? "host" : "client") +
                    " r0=" + (r0 != null ? (r0.Name + "/" + r0.Faction + "/" + r0.Camo + "/" + r0.Armband) : "null") +
                    " r1=" + (r1 != null ? (r1.Name + "/" + r1.Faction + "/" + r1.Camo + "/" + r1.Armband) : "null") +
                    " arm0=" + a0 + " arm1=" + a1 +
                    " skin=" + (skin != null ? skin.Uniform : "none") +
                    " team=" + brain.Team);
            }
            catch (Exception ex)
            {
                Plugin.Error("TESTSTATE failed: " + ex.Message);
            }
        }

        private void AddTestScenario()
        {
            try
            {
                SandboxEditor ed = Editor;
                List<SandboxEditor.Entry> list = GameAccess.Entries(ed);
                if (list == null)
                {
                    return;
                }
                int id = GameAccess.NextId(ed);
                for (int team = 0; team < 2; team++)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 at = Director.BasePoint(team);
                        if (i > 0)
                        {
                            at += Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * (2.2f + i);
                        }
                        SandboxEditor.Entry e = new SandboxEditor.Entry
                        {
                            Id = id++,
                            Kind = SandboxEditor.Kind.Soldier,
                            Team = team,
                            Role = i != 0 ? CombatBrain.Role.Rifleman
                                : (Plugin.TestDroneRole == "host-fpv" || (team == 1 && Plugin.TestDroneRole == "fpv")) ? CombatBrain.Role.Operator
                                : (Plugin.TestDroneRole == "host-bomber" || (team == 1 && Plugin.TestDroneRole == "bomber")) ? CombatBrain.Role.Bomber
                                : CombatBrain.Role.Commander,
                            Name = "Test " + SideName(team) + " " + (i + 1),
                            Primary = string.IsNullOrEmpty(Plugin.TestPrimary) ? "ak74" : Plugin.TestPrimary,
                            Pistol = "g17",
                            Grenades = 2,
                            At = at,
                            Yaw = team == 0 ? 0f : 180f
                        };
                        list.Add(e);
                        GameAccess.Live(ed, e, false);
                    }
                }
                SandboxEditor.Entry car = new SandboxEditor.Entry
                {
                    Id = id++,
                    Kind = SandboxEditor.Kind.Vehicle,
                    Team = Plugin.TestVehicleActions ? 1 : 0,
                    Vehicle = "buggy",
                    Name = "Test Buggy",
                    At = Plugin.TestVehicleActions
                        ? list.First(entry => entry.Team == 1 && entry.Kind == SandboxEditor.Kind.Soldier).At + Vector3.right * 2.1f
                        : Director.BasePoint(0) + Vector3.forward * 4f,
                    Yaw = 0f
                };
                list.Add(car);
                GameAccess.Live(ed, car, false);
                GameAccess.SetNextIds(ed, id + 100, 0);
                Plugin.Info("TEST: scenario with 6 soldiers and a buggy created");
            }
            catch (Exception ex)
            {
                Plugin.Error("AddTestScenario failed: " + ex);
            }
        }

        private void OnApplicationQuit()
        {
            SteamPresence.Leave();
            SteamLobby.Leave();
            CloseSession("Application quitting");
            VoiceChat.Shutdown();
            SteamTransport.Shutdown();
            Plugin.FlushLog();
        }
    }
}
