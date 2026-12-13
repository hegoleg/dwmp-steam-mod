using System;
using System.Collections.Generic;
using System.Text;
using CombatSandbox.Demo;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DummyWar.Multiplayer
{
    internal sealed partial class MultiplayerManager
    {
        private Canvas uiCanvas;
        private RectTransform uiPanel;
        private Text uiTitle;
        private Text uiStatus;
        private Text uiHint;
        private UIKit.ButtonParts uiUpdate;

        private UIKit.ButtonParts[] uiTabs = new UIKit.ButtonParts[4];
        private GameObject uiTabOnline;
        private GameObject uiTabLobby;
        private GameObject uiTabChat;
        private GameObject uiTabSettings;
        private int uiTabIndex;

        // Online tab
        private Text uiOnlineAccount;
        private Text uiOnlineCount;
        private Text uiOnlineSteamStatus;
        private Text[] uiServerLabels = new Text[5];
        private UIKit.ButtonParts[] uiServerButtons = new UIKit.ButtonParts[5];
        private Text uiServerEmpty;
        private UIKit.ButtonParts uiRefreshServers;
        private InputField uiRoomName;
        private Button uiCreate;
        private InputField uiJoinAddress;
        private Button uiJoin;
        private Text uiJoinLabel;

        // Lobby tab
        private Text uiLobbyRole;
        private Text uiLobbyAddress;
        private UIKit.ButtonParts uiCopySteam;
        private Text uiLobbyPlayers;
        private Text uiLobbyMembers;
        private UIKit.ButtonParts uiLobbyDisconnect;
        private Text uiLobbyIdle;
        private GameObject uiHostRoot;
        private GameObject uiClientRoot;

        // Lobby respawn
        private GameObject uiDeployRoot;
        private UIKit.ButtonParts uiDeploySpawn;
        private Text uiDeployStatus;
        private Text uiDeployDelay;
        private UIKit.ButtonParts uiRespawnMinus;
        private UIKit.ButtonParts uiRespawnPlus;
        private Text uiRespawnValue;

        private Text uiMapValue;
        private UIKit.ButtonParts uiMapPrev;
        private UIKit.ButtonParts uiMapNext;
        private UIKit.ButtonParts uiModeKill;
        private UIKit.ButtonParts uiModeCoop;
        private UIKit.ButtonParts[] uiSideHost = new UIKit.ButtonParts[2];
        private UIKit.ButtonParts uiLoadBattle;
        private UIKit.ButtonParts uiStartFight;
        private Text uiReadyHostText;
        private UIKit.ButtonParts uiBackSetup;
        private UIKit.ButtonParts uiResend;

        private Text uiClientHost;
        private UIKit.ButtonParts[] uiSideClient = new UIKit.ButtonParts[2];
        private UIKit.ButtonParts uiClientModeKill;
        private UIKit.ButtonParts uiClientModeCoop;
        private UIKit.ButtonParts uiReadyClient;
        private UIKit.ButtonParts uiClientLoadMap;
        private Text uiClientReadyText;
        private Text uiClientBattle;
        private UIKit.ButtonParts uiPossess;
        private UIKit.ButtonParts uiRelease;
        private Text uiClientControlling;

        // Chat tab
        private Text uiChatLog;
        private InputField uiChatInput;
        private UIKit.ButtonParts uiChatSend;

        // Settings tab
        private InputField uiName;
        private UIKit.ButtonParts uiTransport;
        private Text uiSteamIdText;
        private UIKit.ButtonParts uiCopySettings;
        private Text uiSettingsStatus;
        private UIKit.ButtonParts uiVoice;
        private Text uiVoiceHint;

        private bool uiBuilt;
        private bool uiDirty = true;
        private int uiLastRole = -1;

        private void BuildUi()
        {
            if (uiBuilt)
            {
                return;
            }
            EnsureEventSystem();
            UIKit.BeginBuild();
            try
            {
                uiCanvas = UIKit.Canvas(transform, "DWMP UI", 32760);
                if (uiCanvas.GetComponent<GraphicRaycaster>() == null)
                {
                    uiCanvas.gameObject.AddComponent<GraphicRaycaster>();
                }
                Image panel = UIKit.Box(uiCanvas.transform, "DWMP Panel",
                    new Color(0.045f, 0.052f, 0.06f, 1f));
                panel.raycastTarget = true;
                uiPanel = panel.rectTransform;
                UIKit.Place(uiPanel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, 600f));

                uiTitle = UIKit.Label(uiPanel, "DUMMYWAR MULTIPLAYER", 22, UIKit.Accent,
                    TextAnchor.MiddleLeft, true);
                UIKit.Place(uiTitle.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -12f),
                    new Vector2(500f, 28f));
                uiHint = UIKit.Label(uiPanel, "Steam server browser · mod " + Plugin.PluginVersion,
                    12, UIKit.Muted);
                UIKit.Place(uiHint.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -38f),
                    new Vector2(620f, 18f));

                uiUpdate = UIKit.MakeButton(uiPanel, "UPDATE", "info", UIKit.Accent,
                    OpenUpdate, 12);
                UIKit.Place((RectTransform)uiUpdate.Button.transform, new Vector2(0f, 1f),
                    new Vector2(700f, -12f), new Vector2(162f, 30f));
                uiUpdate.Button.gameObject.SetActive(false);

                BuildTabs();

                uiStatus = UIKit.Label(uiPanel, "Multiplayer is off", 13, UIKit.Text,
                    TextAnchor.MiddleLeft);
                uiStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
                uiStatus.verticalOverflow = VerticalWrapMode.Truncate;
                UIKit.Place(uiStatus.rectTransform, new Vector2(0f, 0f), new Vector2(18f, 40f),
                    new Vector2(844f, 34f));

                Text footer = UIKit.Label(uiPanel,
                    "F7 close · F5 possess · F6 release · N voice · Esc menu", 11,
                    new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleLeft);
                UIKit.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(18f, 12f),
                    new Vector2(500f, 18f));

                BuildOnlineTab();
                BuildLobbyTab();
                BuildChatTab();
                BuildSettingsTab();
            }
            finally
            {
                UIKit.EndBuild();
            }
            uiBuilt = true;
            uiDirty = true;
            SetTab(0);
        }

        private void EnsureEventSystem()
        {
            try
            {
                EventSystem es = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
                if (es == null)
                {
                    GameObject go = new GameObject("DWMP EventSystem");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    es = go.AddComponent<EventSystem>();
                }
                StandaloneInputModule module = es.GetComponent<StandaloneInputModule>();
                if (module == null)
                {
                    module = es.gameObject.AddComponent<StandaloneInputModule>();
                }
                if (!module.enabled)
                {
                    module.enabled = true;
                }
                if (!es.enabled)
                {
                    es.enabled = true;
                }
                Plugin.Info("UI EventSystem ready: " + es.name + " module=" + module.GetType().Name);
            }
            catch (Exception ex)
            {
                Plugin.Warn("EventSystem check failed: " + ex.Message);
            }
        }

        private void BuildTabs()
        {
            string[] labels = { "ONLINE", "LOBBY", "CHAT", "SETTINGS" };
            string[] icons = { "target", "flag", "info", "info" };
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                uiTabs[i] = UIKit.MakeButton(uiPanel, labels[i], icons[i], UIKit.PanelLight,
                    () => SetTab(index), 14);
                UIKit.Place((RectTransform)uiTabs[i].Button.transform, new Vector2(0f, 1f),
                    new Vector2(18f + i * 214f, -58f), new Vector2(206f, 34f));
            }
        }

        private RectTransform TabRoot(string name)
        {
            RectTransform root = UIKit.Node(uiPanel, name);
            UIKit.Fill(root);
            return root;
        }

        private void BuildOnlineTab()
        {
            RectTransform root = TabRoot("Online");
            uiTabOnline = root.gameObject;

            Text header = UIKit.Label(root, "PUBLIC STEAM SERVERS", 15, UIKit.Accent,
                TextAnchor.MiddleLeft, true);
            UIKit.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -100f),
                new Vector2(400f, 22f));
            uiOnlineCount = UIKit.Label(root, "", 12, UIKit.Muted, TextAnchor.MiddleLeft);
            UIKit.Place(uiOnlineCount.rectTransform, new Vector2(0f, 1f), new Vector2(420f, -100f),
                new Vector2(260f, 22f));

            for (int i = 0; i < 5; i++)
            {
                int index = i;
                uiServerButtons[i] = UIKit.MakeButton(root, "", "target", UIKit.PanelLight,
                    () => JoinLobbyIndex(index), 12);
                uiServerLabels[i] = uiServerButtons[i].Label;
                uiServerLabels[i].alignment = TextAnchor.MiddleLeft;
                UIKit.Place((RectTransform)uiServerButtons[i].Button.transform,
                    new Vector2(0f, 1f), new Vector2(18f, -128f - i * 46f), new Vector2(662f, 40f));
            }

            uiServerEmpty = UIKit.Label(root, "", 13, UIKit.Muted, TextAnchor.MiddleCenter);
            uiServerEmpty.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiServerEmpty.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiServerEmpty.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -140f),
                new Vector2(662f, 180f));

            uiRefreshServers = UIKit.MakeButton(root, "REFRESH NOW", "info", UIKit.Accent,
                RefreshServers, 13);
            UIKit.Place((RectTransform)uiRefreshServers.Button.transform,
                new Vector2(0f, 1f), new Vector2(18f, -374f), new Vector2(180f, 32f));
            Text autoRefresh = UIKit.Label(root, "Auto-refresh every 5 s", 12, UIKit.Muted);
            UIKit.Place(autoRefresh.rectTransform, new Vector2(0f, 1f), new Vector2(210f, -374f),
                new Vector2(470f, 32f));

            uiOnlineSteamStatus = UIKit.Label(root, "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            uiOnlineSteamStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiOnlineSteamStatus.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiOnlineSteamStatus.rectTransform, new Vector2(0f, 1f),
                new Vector2(18f, -414f), new Vector2(662f, 46f));

            // Right column: room creation and direct connect.
            Text playerHeader = UIKit.Label(root, "PLAYING AS", 11, UIKit.Muted);
            UIKit.Place(playerHeader.rectTransform, new Vector2(0f, 1f), new Vector2(700f, -100f),
                new Vector2(162f, 16f));
            uiOnlineAccount = UIKit.Label(root, "", 12, UIKit.Text, TextAnchor.MiddleLeft);
            UIKit.Place(uiOnlineAccount.rectTransform, new Vector2(0f, 1f), new Vector2(700f, -118f),
                new Vector2(162f, 34f));

            Text roomLabel = UIKit.Label(root, "ROOM NAME", 11, UIKit.Muted);
            UIKit.Place(roomLabel.rectTransform, new Vector2(0f, 1f), new Vector2(700f, -158f),
                new Vector2(162f, 16f));
            uiRoomName = UIKit.MakeInput(root, RoomName, "My room", v => RoomName = v, 14, 40);
            UIKit.Place((RectTransform)uiRoomName.transform, new Vector2(0f, 1f),
                new Vector2(700f, -176f), new Vector2(162f, 34f));

            uiCreate = UIKit.MakeButton(root, "CREATE ROOM", "play", UIKit.Good, CreateRoom, 13).Button;
            UIKit.Place((RectTransform)uiCreate.transform, new Vector2(0f, 1f),
                new Vector2(700f, -220f), new Vector2(162f, 38f));

            uiJoinLabel = UIKit.Label(root, "DIRECT CONNECT", 11, UIKit.Muted);
            UIKit.Place(uiJoinLabel.rectTransform, new Vector2(0f, 1f), new Vector2(700f, -270f),
                new Vector2(162f, 16f));
            uiJoinAddress = UIKit.MakeInput(root, JoinAddress, "7656119...",
                v => JoinAddress = v, 14, 64);
            UIKit.Place((RectTransform)uiJoinAddress.transform, new Vector2(0f, 1f),
                new Vector2(700f, -288f), new Vector2(162f, 34f));
            uiJoin = UIKit.MakeButton(root, "JOIN", "target", UIKit.Accent,
                () => JoinRoom(JoinAddress), 13).Button;
            UIKit.Place((RectTransform)uiJoin.transform, new Vector2(0f, 1f),
                new Vector2(700f, -330f), new Vector2(162f, 34f));

            Text netHint = UIKit.Label(root,
                "Public rooms appear here automatically. LAN join and connection type are in Settings.",
                11, UIKit.Muted, TextAnchor.UpperLeft);
            netHint.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(netHint.rectTransform, new Vector2(0f, 1f), new Vector2(700f, -380f),
                new Vector2(162f, 60f));
        }

        private void BuildLobbyTab()
        {
            RectTransform root = TabRoot("Lobby");
            uiTabLobby = root.gameObject;

            uiLobbyRole = UIKit.Label(root, "Not in a room", 15, UIKit.Accent,
                TextAnchor.MiddleLeft, true);
            UIKit.Place(uiLobbyRole.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -100f),
                new Vector2(380f, 22f));
            uiLobbyAddress = UIKit.Label(root, "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            uiLobbyAddress.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiLobbyAddress.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiLobbyAddress.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -124f),
                new Vector2(272f, 42f));
            uiCopySteam = UIKit.MakeButton(root, "COPY ID", "info", UIKit.PanelLight, CopySteamId, 12);
            UIKit.Place((RectTransform)uiCopySteam.Button.transform, new Vector2(0f, 1f),
                new Vector2(296f, -126f), new Vector2(102f, 30f));

            Text playersHeader = UIKit.Label(root, "PLAYERS", 11, UIKit.Muted);
            UIKit.Place(playersHeader.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -170f),
                new Vector2(200f, 16f));
            uiLobbyPlayers = UIKit.Label(root, "", 13, UIKit.Text, TextAnchor.UpperLeft);
            uiLobbyPlayers.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiLobbyPlayers.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiLobbyPlayers.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -190f),
                new Vector2(380f, 176f));

            Text steamHeader = UIKit.Label(root, "STEAM LOBBY", 11, UIKit.Muted);
            UIKit.Place(steamHeader.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -368f),
                new Vector2(200f, 16f));
            uiLobbyMembers = UIKit.Label(root, "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            uiLobbyMembers.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiLobbyMembers.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiLobbyMembers.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -386f),
                new Vector2(380f, 42f));

            uiLobbyDisconnect = UIKit.MakeButton(root, "DISCONNECT", "back", UIKit.Bad,
                () => CloseSession("Disconnected"), 13);
            UIKit.Place((RectTransform)uiLobbyDisconnect.Button.transform, new Vector2(0f, 1f),
                new Vector2(18f, -430f), new Vector2(180f, 34f));

            uiLobbyIdle = UIKit.Label(root,
                "Create or join a room in the Online tab.", 13, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Place(uiLobbyIdle.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -180f),
                new Vector2(410f, 60f));

            BuildHostControls(root);
            BuildClientControls(root);
            BuildRespawnControls(root);
        }

        private void BuildHostControls(RectTransform root)
        {
            RectTransform host = UIKit.Node(root, "HostControls");
            UIKit.Fill(host);
            uiHostRoot = host.gameObject;

            Text mapLabel = UIKit.Label(host, "MAP", 11, UIKit.Muted);
            UIKit.Place(mapLabel.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -100f),
                new Vector2(200f, 16f));
            uiMapPrev = UIKit.MakeButton(host, "", "back", UIKit.PanelLight, () => CycleMap(-1), 14);
            UIKit.Place((RectTransform)uiMapPrev.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -118f), new Vector2(44f, 34f));
            uiMapValue = UIKit.Label(host, "", 14, UIKit.Text, TextAnchor.MiddleCenter, true);
            UIKit.Place(uiMapValue.rectTransform, new Vector2(0f, 1f), new Vector2(482f, -118f),
                new Vector2(308f, 34f));
            uiMapNext = UIKit.MakeButton(host, "", "next", UIKit.PanelLight, () => CycleMap(1), 14);
            UIKit.Place((RectTransform)uiMapNext.Button.transform, new Vector2(0f, 1f),
                new Vector2(798f, -118f), new Vector2(44f, 34f));

            Text modeLabel = UIKit.Label(host, "ROOM PLAY", 11, UIKit.Muted);
            UIKit.Place(modeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -160f),
                new Vector2(200f, 16f));
            uiModeKill = UIKit.MakeButton(host, "VERSUS", "target", UIKit.Accent,
                () => SetRoomRules(false), 13);
            UIKit.Place((RectTransform)uiModeKill.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -178f), new Vector2(200f, 34f));
            uiModeCoop = UIKit.MakeButton(host, "CO-OP", "flag", UIKit.Good,
                () => SetRoomRules(true), 13);
            UIKit.Place((RectTransform)uiModeCoop.Button.transform, new Vector2(0f, 1f),
                new Vector2(642f, -178f), new Vector2(200f, 34f));

            Text sideLabel = UIKit.Label(host, "YOUR SIDE", 11, UIKit.Muted);
            UIKit.Place(sideLabel.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -220f),
                new Vector2(200f, 16f));
            uiSideHost[0] = UIKit.MakeButton(host, "ALPHA", "flag", UIKit.Accent,
                () => SendSide(0), 13);
            UIKit.Place((RectTransform)uiSideHost[0].Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -238f), new Vector2(200f, 34f));
            uiSideHost[1] = UIKit.MakeButton(host, "BRAVO", "flag", UIKit.Bad,
                () => SendSide(1), 13);
            UIKit.Place((RectTransform)uiSideHost[1].Button.transform, new Vector2(0f, 1f),
                new Vector2(642f, -238f), new Vector2(200f, 34f));

            uiLoadBattle = UIKit.MakeButton(host, "LOAD BATTLE FOR BOTH", "play", UIKit.Good,
                SendStartBattle, 14);
            UIKit.Place((RectTransform)uiLoadBattle.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -282f), new Vector2(412f, 36f));

            uiStartFight = UIKit.MakeButton(host, "READY TO START", "play", UIKit.Good,
                ToggleLocalReady, 14);
            UIKit.Place((RectTransform)uiStartFight.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -326f), new Vector2(412f, 36f));
            uiReadyHostText = UIKit.Label(host, "", 11, UIKit.Muted);
            UIKit.Place(uiReadyHostText.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -364f),
                new Vector2(412f, 20f));

            uiBackSetup = UIKit.MakeButton(host, "BACK TO SETUP", "back", UIKit.Accent,
                () => { if (Editor != null) Editor.BackToSetup(); }, 12);
            UIKit.Place((RectTransform)uiBackSetup.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -390f), new Vector2(200f, 32f));
            uiResend = UIKit.MakeButton(host, "RESEND MAP", "info", UIKit.Muted,
                () => { SendStartBattle(); SendScenarioNow(); }, 12);
            UIKit.Place((RectTransform)uiResend.Button.transform, new Vector2(0f, 1f),
                new Vector2(642f, -390f), new Vector2(200f, 32f));

            Text respawnLabel = UIKit.Label(host, "RESPAWN DELAY", 11, UIKit.Muted);
            UIKit.Place(respawnLabel.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -428f),
                new Vector2(200f, 16f));
            uiRespawnMinus = UIKit.MakeButton(host, "-", "back", UIKit.PanelLight,
                () => AdjustRespawnDelay(-1), 14);
            UIKit.Place((RectTransform)uiRespawnMinus.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -446f), new Vector2(44f, 30f));
            uiRespawnValue = UIKit.Label(host, "RESPAWN DELAY: 10 s", 12, UIKit.Text,
                TextAnchor.MiddleCenter, true);
            UIKit.Place(uiRespawnValue.rectTransform, new Vector2(0f, 1f),
                new Vector2(482f, -446f), new Vector2(308f, 30f));
            uiRespawnPlus = UIKit.MakeButton(host, "+", "next", UIKit.PanelLight,
                () => AdjustRespawnDelay(1), 14);
            UIKit.Place((RectTransform)uiRespawnPlus.Button.transform, new Vector2(0f, 1f),
                new Vector2(798f, -446f), new Vector2(44f, 30f));
        }

        private void BuildClientControls(RectTransform root)
        {
            RectTransform client = UIKit.Node(root, "ClientControls");
            UIKit.Fill(client);
            uiClientRoot = client.gameObject;

            uiClientHost = UIKit.Label(client, "", 13, UIKit.Text, TextAnchor.UpperLeft);
            uiClientHost.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(uiClientHost.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -100f),
                new Vector2(412f, 36f));

            Text sideLabel = UIKit.Label(client, "YOUR SIDE", 11, UIKit.Muted);
            UIKit.Place(sideLabel.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -142f),
                new Vector2(200f, 16f));
            uiSideClient[0] = UIKit.MakeButton(client, "ALPHA", "flag", UIKit.Accent,
                () => SendSide(0), 13);
            UIKit.Place((RectTransform)uiSideClient[0].Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -160f), new Vector2(200f, 34f));
            uiSideClient[1] = UIKit.MakeButton(client, "BRAVO", "flag", UIKit.Bad,
                () => SendSide(1), 13);
            UIKit.Place((RectTransform)uiSideClient[1].Button.transform, new Vector2(0f, 1f),
                new Vector2(642f, -160f), new Vector2(200f, 34f));

            Text modeLabel = UIKit.Label(client, "ROOM PLAY", 11, UIKit.Muted);
            UIKit.Place(modeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -202f),
                new Vector2(200f, 16f));
            uiClientModeKill = UIKit.MakeButton(client, "VERSUS", "target", UIKit.Accent,
                () => SetRoomRules(false), 13);
            UIKit.Place((RectTransform)uiClientModeKill.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -220f), new Vector2(200f, 34f));
            uiClientModeCoop = UIKit.MakeButton(client, "CO-OP", "flag", UIKit.Good,
                () => SetRoomRules(true), 13);
            UIKit.Place((RectTransform)uiClientModeCoop.Button.transform, new Vector2(0f, 1f),
                new Vector2(642f, -220f), new Vector2(200f, 34f));

            uiReadyClient = UIKit.MakeButton(client, "READY TO START", "play", UIKit.Good,
                ToggleLocalReady, 14);
            UIKit.Place((RectTransform)uiReadyClient.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -266f), new Vector2(412f, 36f));

            // Manual recovery when the client is still in the menu and the
            // automatic StartBattle retries did not load the map.
            uiClientLoadMap = UIKit.MakeButton(client, "LOAD MAP", "play", UIKit.Accent,
                ForceLoadMap, 14);
            UIKit.Place((RectTransform)uiClientLoadMap.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -266f), new Vector2(412f, 36f));
            uiClientReadyText = UIKit.Label(client, "", 11, UIKit.Muted);
            UIKit.Place(uiClientReadyText.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -304f),
                new Vector2(412f, 20f));

            uiClientBattle = UIKit.Label(client, "", 12, UIKit.Text, TextAnchor.UpperLeft);
            uiClientBattle.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(uiClientBattle.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -330f),
                new Vector2(412f, 34f));

            uiPossess = UIKit.MakeButton(client, "POSSESS (F5)", "target", UIKit.Good,
                PossessNextForLocalPlayer, 13);
            UIKit.Place((RectTransform)uiPossess.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -368f), new Vector2(200f, 34f));
            uiRelease = UIKit.MakeButton(client, "RELEASE (F6)", "back", UIKit.Accent,
                () => ReleaseLocalPossession(true), 13);
            UIKit.Place((RectTransform)uiRelease.Button.transform, new Vector2(0f, 1f),
                new Vector2(642f, -368f), new Vector2(200f, 34f));

            uiClientControlling = UIKit.Label(client, "", 11, UIKit.Muted, TextAnchor.MiddleLeft);
            UIKit.Place(uiClientControlling.rectTransform, new Vector2(0f, 1f),
                new Vector2(430f, -406f), new Vector2(412f, 20f));
        }

        private void BuildRespawnControls(RectTransform root)
        {
            RectTransform deploy = UIKit.Node(root, "Respawn");
            UIKit.Fill(deploy);
            uiDeployRoot = deploy.gameObject;

            Text title = UIKit.Label(deploy, "RESPAWN", 15, UIKit.Accent,
                TextAnchor.MiddleLeft, true);
            UIKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -100f),
                new Vector2(412f, 22f));

            Text blurb = UIKit.Label(deploy,
                "You are dead. Press SPAWN; the host's timer starts, then you spawn automatically at your base.",
                12, UIKit.Muted, TextAnchor.UpperLeft);
            blurb.horizontalOverflow = HorizontalWrapMode.Wrap;
            blurb.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(blurb.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -132f),
                new Vector2(412f, 60f));

            uiDeploySpawn = UIKit.MakeButton(deploy, "SPAWN", "play", UIKit.Good,
                StartRespawnCountdown, 14);
            UIKit.Place((RectTransform)uiDeploySpawn.Button.transform, new Vector2(0f, 1f),
                new Vector2(430f, -206f), new Vector2(412f, 44f));

            uiDeployStatus = UIKit.Label(deploy, "", 13, UIKit.Text, TextAnchor.UpperLeft);
            uiDeployStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiDeployStatus.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiDeployStatus.rectTransform, new Vector2(0f, 1f),
                new Vector2(430f, -260f), new Vector2(412f, 48f));

            uiDeployDelay = UIKit.Label(deploy, "Host respawn delay: 10 s", 12, UIKit.Muted);
            UIKit.Place(uiDeployDelay.rectTransform, new Vector2(0f, 1f),
                new Vector2(430f, -318f), new Vector2(412f, 24f));

            Text hint = UIKit.Label(deploy,
                "The host controls the delay. Spawning is confirmed by the host, then the new soldier is synchronized.",
                11, UIKit.Muted, TextAnchor.UpperLeft);
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            hint.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(hint.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -350f),
                new Vector2(412f, 60f));

            deploy.gameObject.SetActive(false);
        }

        private void BuildChatTab()
        {
            RectTransform root = TabRoot("Chat");
            uiTabChat = root.gameObject;
            Text title = UIKit.Label(root, "ROOM CHAT", 15, UIKit.Accent,
                TextAnchor.MiddleLeft, true);
            UIKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -100f),
                new Vector2(400f, 22f));

            uiChatLog = UIKit.Label(root, "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            uiChatLog.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiChatLog.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiChatLog.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -126f),
                new Vector2(844f, 300f));

            uiChatInput = UIKit.MakeInput(root, "", "Message...", v => ChatDraft = v, 13, 240);
            UIKit.Place((RectTransform)uiChatInput.transform, new Vector2(0f, 1f),
                new Vector2(18f, -442f), new Vector2(724f, 36f));
            uiChatInput.onEndEdit.AddListener(v =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    SendChatFromUi();
                }
            });

            uiChatSend = UIKit.MakeButton(root, "SEND", "target", UIKit.Accent,
                SendChatFromUi, 13);
            UIKit.Place((RectTransform)uiChatSend.Button.transform, new Vector2(0f, 1f),
                new Vector2(750f, -442f), new Vector2(112f, 36f));
        }

        private void BuildSettingsTab()
        {
            RectTransform root = TabRoot("Settings");
            uiTabSettings = root.gameObject;
            Text title = UIKit.Label(root, "SETTINGS", 15, UIKit.Accent,
                TextAnchor.MiddleLeft, true);
            UIKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -100f),
                new Vector2(400f, 22f));

            Text nameLabel = UIKit.Label(root, "PLAYER NAME", 11, UIKit.Muted);
            UIKit.Place(nameLabel.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -136f),
                new Vector2(200f, 16f));
            uiName = UIKit.MakeInput(root, PlayerName, "Player name",
                v => { PlayerName = v; Plugin.SaveConfig(); }, 14, 32);
            UIKit.Place((RectTransform)uiName.transform, new Vector2(0f, 1f),
                new Vector2(18f, -154f), new Vector2(380f, 34f));

            Text transportLabel = UIKit.Label(root, "CONNECTION", 11, UIKit.Muted);
            UIKit.Place(transportLabel.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -204f),
                new Vector2(200f, 16f));
            uiTransport = UIKit.MakeButton(root, "STEAM P2P (SPACEWAR 480)", "info",
                UIKit.PanelLight, ToggleTransport, 13);
            UIKit.Place((RectTransform)uiTransport.Button.transform, new Vector2(0f, 1f),
                new Vector2(18f, -222f), new Vector2(380f, 34f));

            Text idLabel = UIKit.Label(root, "YOUR STEAMID64", 11, UIKit.Muted);
            UIKit.Place(idLabel.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -272f),
                new Vector2(200f, 16f));
            uiSteamIdText = UIKit.Label(root, "", 13, UIKit.Text, TextAnchor.MiddleLeft);
            UIKit.Place(uiSteamIdText.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -290f),
                new Vector2(260f, 24f));
            uiCopySettings = UIKit.MakeButton(root, "COPY ID", "info", UIKit.Accent, CopySteamId, 12);
            UIKit.Place((RectTransform)uiCopySettings.Button.transform, new Vector2(0f, 1f),
                new Vector2(286f, -290f), new Vector2(112f, 30f));

            Text voiceLabel = UIKit.Label(root, "VOICE CHAT", 11, UIKit.Muted);
            UIKit.Place(voiceLabel.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -340f),
                new Vector2(200f, 16f));
            uiVoice = UIKit.MakeButton(root, "VOICE CHAT: ON (HOLD N)", "info",
                UIKit.PanelLight, ToggleVoice, 13);
            UIKit.Place((RectTransform)uiVoice.Button.transform, new Vector2(0f, 1f),
                new Vector2(18f, -358f), new Vector2(380f, 34f));
            uiVoiceHint = UIKit.Label(root, "", 11, UIKit.Muted, TextAnchor.UpperLeft);
            uiVoiceHint.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiVoiceHint.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiVoiceHint.rectTransform, new Vector2(0f, 1f),
                new Vector2(18f, -400f), new Vector2(380f, 58f));

            Text help = UIKit.Label(root,
                "Steam: launch Steam and Spacewar (app 480), keep the mod's steam_appid.txt next to the game, then use Online to create or join a room. LAN: switch Connection to LAN (TCP), the host shares its IP, the client enters it in Direct Connect. Hotkeys: F7 panel, F5 possess, F6 release, N voice.",
                12, UIKit.Muted, TextAnchor.UpperLeft);
            help.horizontalOverflow = HorizontalWrapMode.Wrap;
            help.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(help.rectTransform, new Vector2(0f, 1f), new Vector2(436f, -136f),
                new Vector2(426f, 230f));

            uiSettingsStatus = UIKit.Label(root, "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            uiSettingsStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(uiSettingsStatus.rectTransform, new Vector2(0f, 1f),
                new Vector2(436f, -382f), new Vector2(426f, 80f));
        }

        private void SetTab(int index)
        {
            uiTabIndex = Mathf.Clamp(index, 0, 3);
            if (uiTabOnline != null) uiTabOnline.SetActive(uiTabIndex == 0);
            if (uiTabLobby != null) uiTabLobby.SetActive(uiTabIndex == 1);
            if (uiTabChat != null) uiTabChat.SetActive(uiTabIndex == 2);
            if (uiTabSettings != null) uiTabSettings.SetActive(uiTabIndex == 3);
            for (int i = 0; i < uiTabs.Length; i++)
            {
                if (uiTabs[i] == null) continue;
                uiTabs[i].Back.color = i == uiTabIndex ? UIKit.Accent : UIKit.PanelLight;
            }
            RefreshUi();
        }

        private void RefreshServers()
        {
            if (!UseSteam)
            {
                SetStatus("Switch Connection to Steam in Settings to browse public servers.");
                return;
            }
            if (Role != NetRole.None)
            {
                SetStatus("Leave the current room before browsing other servers.");
                return;
            }
            if (!SteamLobby.Init())
            {
                SetStatus(SteamLobby.Status);
                return;
            }
            if (!SteamLobby.RequestList())
            {
                SetStatus(SteamLobby.Status);
            }
        }

        private void JoinLobbyIndex(int index)
        {
            if (Role != NetRole.None)
            {
                SetStatus("Leave the current room first.");
                return;
            }
            if (index < 0 || index >= SteamLobby.Lobbies.Count)
            {
                return;
            }
            LobbyInfo info = SteamLobby.Lobbies[index];
            if (info.Full)
            {
                SetStatus("That server is full.");
                return;
            }
            if (!SteamLobby.Join(info.Id))
            {
                SetStatus(SteamLobby.Status);
            }
        }

        private void SendChatFromUi()
        {
            if (uiChatInput == null)
            {
                return;
            }
            string text = uiChatInput.text;
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            SendChat(text);
            uiChatInput.SetTextWithoutNotify("");
            ChatDraft = "";
            uiChatInput.ActivateInputField();
        }

        private string BuildPlayerListText()
        {
            StringBuilder sb = new StringBuilder();
            if (IsHost)
            {
                sb.Append("You — ").Append(SideName(LocalSide));
                if (HostReady) sb.Append(" ✓");
                sb.AppendLine();
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession c = Clients[i];
                    if (c == null) continue;
                    sb.Append(c.Name).Append(" — ").Append(SideName(c.Side));
                    if (c.Ready) sb.Append(" ✓");
                    if (c.ControlledId > 0) sb.Append(" · unit ").Append(c.ControlledId);
                    sb.AppendLine();
                }
                if (Clients.Count == 0)
                {
                    sb.Append("Waiting for players...");
                }
            }
            else if (IsClient)
            {
                if (ClientPlayers.Count == 0)
                {
                    sb.Append("Waiting for players...");
                }
                int localIndex = -1;
                for (int i = 0; i < ClientPlayers.Count; i++)
                {
                    if (ClientPlayers[i].Id == LocalSessionId)
                    {
                        localIndex = i;
                        break;
                    }
                }
                if (localIndex < 0)
                {
                    for (int i = 0; i < ClientPlayers.Count; i++)
                    {
                        if (!ClientPlayers[i].IsHost)
                        {
                            localIndex = i;
                            break;
                        }
                    }
                }
                for (int i = 0; i < ClientPlayers.Count; i++)
                {
                    PlayerInfo p = ClientPlayers[i];
                    sb.Append(p.Name);
                    if (i == localIndex) sb.Append(" (you)");
                    sb.Append(" — ").Append(SideName(p.Side));
                    if (p.Ready) sb.Append(" ✓");
                    sb.AppendLine();
                }
            }
            return sb.ToString();
        }

        private void RefreshUi()
        {
            if (!uiBuilt)
            {
                return;
            }
            bool open = PanelOpen;
            if (uiCanvas != null)
            {
                uiCanvas.enabled = true;
            }
            if (uiPanel != null)
            {
                uiPanel.gameObject.SetActive(open);
            }
            if (!open)
            {
                return;
            }
            if (uiUpdate != null)
            {
                bool update = UpdateChecker.UpdateAvailable;
                uiUpdate.Button.gameObject.SetActive(update);
                if (update)
                {
                    uiUpdate.Label.text = "UPDATE " + UpdateChecker.LatestVersion;
                }
            }
            if (uiStatus != null)
            {
                uiStatus.text = Status;
            }

            int role = IsHost ? 1 : (IsClient ? 2 : 0);
            if (role != uiLastRole)
            {
                uiLastRole = role;
                if (role != 0 && uiTabIndex == 0)
                {
                    SetTab(1);
                }
                else if (role == 0 && uiTabIndex == 1)
                {
                    SetTab(0);
                }
            }

            bool offline = Role == NetRole.None;
            bool host = IsHost;
            bool client = IsClient;
            bool inRoom = host || client;

            RefreshOnlineTab(offline);
            RefreshLobbyTab(host, client, inRoom);
            RefreshChatTab(inRoom);
            RefreshSettingsTab();
        }

        private void RefreshOnlineTab(bool offline)
        {
            if (uiOnlineAccount != null)
            {
                string name = DisplayPlayerName();
                uiOnlineAccount.text = name + (SteamTransport.LocalSteamId != 0
                    ? "\n" + SteamTransport.LocalSteamId : "");
            }
            if (uiOnlineCount != null)
            {
                if (!UseSteam)
                {
                    uiOnlineCount.text = "Steam is off";
                }
                else if (SteamPresence.OnlineCount > 0)
                {
                    uiOnlineCount.text = SteamPresence.OnlineCount + " online";
                }
                else if (SteamLobby.Searching || SteamPresence.Searching)
                {
                    uiOnlineCount.text = "Searching...";
                }
                else
                {
                    uiOnlineCount.text = "0 online";
                }
            }
            if (uiOnlineSteamStatus != null)
            {
                string text = SteamLobby.Status;
                if (!UseSteam)
                {
                    text = "Connection type: LAN. Switch to Steam in Settings.";
                }
                if (!string.IsNullOrEmpty(SteamLobby.GetLobbyMembersText()))
                {
                    text += "\nLobby: " + SteamLobby.GetLobbyMembersText();
                }
                uiOnlineSteamStatus.text = text;
            }
            if (uiServerEmpty != null)
            {
                bool showEmpty = !UseSteam || SteamLobby.InLobby
                    || SteamLobby.Lobbies.Count == 0;
                uiServerEmpty.gameObject.SetActive(showEmpty);
                if (!UseSteam)
                {
                    uiServerEmpty.text = "Switch Connection to Steam in Settings\nto browse public servers.";
                }
                else if (SteamLobby.InLobby)
                {
                    uiServerEmpty.text = "You are in a room.\nLeave it to browse other servers.";
                }
                else if (SteamLobby.Searching)
                {
                    uiServerEmpty.text = "Searching for public servers...";
                }
                else
                {
                    uiServerEmpty.text = "No public rooms yet.\nCreate one or press Refresh.";
                }
            }
            for (int i = 0; i < uiServerButtons.Length; i++)
            {
                bool present = UseSteam && i < SteamLobby.Lobbies.Count;
                if (uiServerButtons[i] != null)
                {
                    uiServerButtons[i].Button.gameObject.SetActive(present);
                }
                if (!present)
                {
                    continue;
                }
                LobbyInfo info = SteamLobby.Lobbies[i];
                string map = string.IsNullOrEmpty(info.Map) ? "?" : MapName(info.Map);
                string mode = string.IsNullOrEmpty(info.Mode) ? "" : " · " + info.Mode;
                string password = info.Password ? " · password" : "";
                string players = info.Players + "/" + (info.Max > 0 ? info.Max : 6);
                uiServerLabels[i].text = info.Name + "   ·   " + map + "   ·   " + players
                    + mode + password;
                uiServerButtons[i].Button.interactable = offline && !info.Full;
                uiServerButtons[i].Back.color = info.Full
                    ? new Color(0.11f, 0.125f, 0.14f, 0.92f)
                    : UIKit.PanelLight;
            }
            if (uiRefreshServers != null)
            {
                uiRefreshServers.Button.interactable = offline && UseSteam
                    && !SteamLobby.InLobby && !SteamLobby.Searching;
            }
            if (uiCreate != null)
            {
                uiCreate.interactable = offline && !SteamLobby.Creating && !SteamLobby.InLobby;
            }
            if (uiJoin != null)
            {
                uiJoin.interactable = offline;
            }
            if (uiRoomName != null && !uiRoomName.isFocused && uiRoomName.text != RoomName)
            {
                uiRoomName.SetTextWithoutNotify(RoomName ?? "");
            }
            if (uiJoinAddress != null && !uiJoinAddress.isFocused && uiJoinAddress.text != JoinAddress)
            {
                uiJoinAddress.SetTextWithoutNotify(JoinAddress ?? "");
            }
            if (uiJoinLabel != null)
            {
                uiJoinLabel.text = UseSteam
                    ? "DIRECT CONNECT · STEAMID64" : "DIRECT CONNECT · HOST IP";
            }
        }

        private string DisplayPlayerName()
        {
            return string.IsNullOrEmpty(PlayerName) || PlayerName == "Player"
                ? SteamLobby.GetPersonaName()
                : PlayerName;
        }

        private void RefreshLobbyTab(bool host, bool client, bool inRoom)
        {
            bool respawn = LocalDeployAvailable && battleActive;
            if (uiDeployRoot != null) uiDeployRoot.SetActive(respawn);
            if (uiHostRoot != null) uiHostRoot.SetActive(host && !respawn);
            if (uiClientRoot != null) uiClientRoot.SetActive(client && !respawn);
            if (uiLobbyIdle != null) uiLobbyIdle.gameObject.SetActive(!inRoom);
            if (uiLobbyDisconnect != null) uiLobbyDisconnect.Button.gameObject.SetActive(inRoom);
            if (uiLobbyPlayers != null) uiLobbyPlayers.text = BuildPlayerListText();
            if (uiLobbyMembers != null)
            {
                string members = SteamLobby.GetLobbyMembersText();
                uiLobbyMembers.text = string.IsNullOrEmpty(members) ? "Not in a Steam lobby" : members;
            }
            if (uiLobbyRole != null)
            {
                if (respawn)
                {
                    uiLobbyRole.text = "RESPAWN · you are dead";
                }
                else if (host)
                {
                    uiLobbyRole.text = "HOST · " + (string.IsNullOrEmpty(RoomName) ? "room" : RoomName);
                }
                else if (client)
                {
                    uiLobbyRole.text = "CLIENT · " + (Connected ? RemoteName : "connecting...");
                }
                else
                {
                    uiLobbyRole.text = "Not in a room";
                }
            }
            if (uiLobbyAddress != null)
            {
                if (respawn)
                {
                    uiLobbyAddress.text = "Spawning at your base after the host's timer.";
                }
                else if (host)
                {
                    uiLobbyAddress.text = UseSteam
                        ? "SteamID64 " + SteamTransport.LocalSteamId
                        : string.Join(" / ", LocalAddresses()) + ":" + Plugin.Port;
                }
                else if (client)
                {
                    uiLobbyAddress.text = UseSteam
                        ? "Steam P2P host: " + RemoteName
                        : "LAN host: " + RemoteName;
                }
                else
                {
                    uiLobbyAddress.text = "Public Steam rooms are listed in Online.";
                }
            }
            if (uiCopySteam != null)
            {
                uiCopySteam.Button.gameObject.SetActive(host && UseSteam && !respawn);
                uiCopySteam.Button.interactable = SteamTransport.LocalSteamId != 0;
            }

            if (respawn)
            {
                if (uiDeploySpawn != null)
                {
                    uiDeploySpawn.Button.interactable = !SpawnPending;
                    uiDeploySpawn.Label.text = SpawnPending ? "SPAWNING..." : "SPAWN";
                }
                if (uiDeployStatus != null)
                {
                    uiDeployStatus.text = DeployStatus ?? "";
                }
                if (uiDeployDelay != null)
                {
                    uiDeployDelay.text = "Host respawn delay: "
                        + Mathf.RoundToInt(RespawnDelay) + " s";
                }
            }

            if (host && !respawn)
            {
                bool inEditor = Editor != null && IsBattleMap(CurrentScene);
                if (uiMapValue != null) uiMapValue.text = MapName(SelectedMap);
                if (uiMapPrev != null) uiMapPrev.Button.gameObject.SetActive(!inEditor);
                if (uiMapNext != null) uiMapNext.Button.gameObject.SetActive(!inEditor);
                if (uiLoadBattle != null) uiLoadBattle.Button.gameObject.SetActive(!inEditor);
                bool modes = !battleActive;
                if (uiModeKill != null) uiModeKill.Button.gameObject.SetActive(modes);
                if (uiModeCoop != null) uiModeCoop.Button.gameObject.SetActive(modes);
                if (uiModeKill != null)
                {
                    uiModeKill.Back.color = !Cooperative
                        ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                }
                if (uiModeCoop != null)
                {
                    uiModeCoop.Back.color = Cooperative
                        ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                }
                UpdateSideButton(uiSideHost[0], 0);
                UpdateSideButton(uiSideHost[1], 1);
                if (uiStartFight != null)
                {
                    uiStartFight.Button.gameObject.SetActive(inEditor && !battleActive);
                    uiStartFight.Button.interactable = !battleActive;
                    uiStartFight.Label.text = HostReady ? "READY ✓ (WAITING)" : "READY TO START";
                }
                if (uiReadyHostText != null)
                {
                    uiReadyHostText.text = ReadyText();
                    uiReadyHostText.gameObject.SetActive(inEditor && !battleActive);
                }
                if (uiBackSetup != null)
                {
                    uiBackSetup.Button.gameObject.SetActive(inEditor && battleActive);
                }
                if (uiResend != null)
                {
                    uiResend.Button.gameObject.SetActive(inEditor);
                }
                if (uiRespawnValue != null)
                {
                    uiRespawnValue.text = "RESPAWN DELAY: "
                        + Mathf.RoundToInt(RespawnDelay) + " s";
                }
                if (uiRespawnMinus != null)
                {
                    uiRespawnMinus.Button.interactable = RespawnDelay > 3f;
                }
                if (uiRespawnPlus != null)
                {
                    uiRespawnPlus.Button.interactable = RespawnDelay < 30f;
                }
            }

            if (client && !respawn)
            {
                if (uiClientHost != null)
                {
                    uiClientHost.text = "Host: "
                        + (Connected ? RemoteName : "connecting...")
                        + " · " + ClientPlayers.Count + " players";
                }
                UpdateSideButton(uiSideClient[0], 0);
                UpdateSideButton(uiSideClient[1], 1);
                if (uiClientModeKill != null)
                {
                    uiClientModeKill.Button.gameObject.SetActive(!battleActive);
                    uiClientModeKill.Button.interactable = false;
                    uiClientModeKill.Back.color = !Cooperative
                        ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                }
                if (uiClientModeCoop != null)
                {
                    uiClientModeCoop.Button.gameObject.SetActive(!battleActive);
                    uiClientModeCoop.Button.interactable = false;
                    uiClientModeCoop.Back.color = Cooperative
                        ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                }
                bool inEditor = Editor != null && !battleActive;
                if (uiReadyClient != null)
                {
                    uiReadyClient.Button.gameObject.SetActive(inEditor);
                    uiReadyClient.Button.interactable = inEditor;
                    uiReadyClient.Label.text = ClientReady
                        ? "READY ✓ (WAITING)" : "READY TO START";
                }
                if (uiClientLoadMap != null)
                {
                    uiClientLoadMap.Button.gameObject.SetActive(
                        !inEditor && !battleActive && Connected);
                    uiClientLoadMap.Button.interactable = Connected;
                }
                if (uiClientReadyText != null)
                {
                    uiClientReadyText.text = ReadyText();
                    uiClientReadyText.gameObject.SetActive(!battleActive);
                }
                if (uiClientBattle != null)
                {
                    uiClientBattle.text = battleActive
                        ? (replicasReady ? "Battle synchronized."
                            : "Synchronizing the battle...")
                        : (Editor != null ? "Waiting for the host. The editor is synchronized."
                            : "Waiting for the host...");
                    uiClientBattle.color = battleActive && !replicasReady ? UIKit.Accent : UIKit.Muted;
                }
                if (uiPossess != null)
                {
                    uiPossess.Button.gameObject.SetActive(battleActive);
                    uiPossess.Button.interactable = replicasReady;
                }
                if (uiRelease != null)
                {
                    uiRelease.Button.gameObject.SetActive(battleActive);
                }
                if (uiClientControlling != null)
                {
                    uiClientControlling.text = Director != null && Director.Possessed != null
                        ? "Controlling: " + Director.Possessed.name : "Spectating";
                }
            }
        }

        private void RefreshChatTab(bool inRoom)
        {
            if (uiChatLog != null)
            {
                if (!inRoom)
                {
                    uiChatLog.text = "Join a room to chat.";
                }
                else
                {
                    uiChatLog.text = string.Join("\n", ChatLog);
                }
            }
            if (uiChatInput != null && !uiChatInput.isFocused && uiChatInput.text != ChatDraft)
            {
                uiChatInput.SetTextWithoutNotify(ChatDraft ?? "");
            }
            if (uiChatSend != null)
            {
                uiChatSend.Button.interactable = inRoom;
            }
        }

        private void RefreshSettingsTab()
        {
            if (uiName != null && !uiName.isFocused && uiName.text != PlayerName)
            {
                uiName.SetTextWithoutNotify(PlayerName ?? "");
            }
            if (uiTransport != null)
            {
                uiTransport.Label.text = UseSteam
                    ? "STEAM P2P (SPACEWAR 480)" : "LAN (TCP)";
                uiTransport.Back.color = UseSteam
                    ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                uiTransport.Button.interactable = Role == NetRole.None;
            }
            if (uiSteamIdText != null)
            {
                uiSteamIdText.text = SteamTransport.LocalSteamId != 0
                    ? SteamTransport.LocalSteamId.ToString() : "Steam is not connected";
            }
            if (uiCopySettings != null)
            {
                uiCopySettings.Button.interactable = SteamTransport.LocalSteamId != 0;
            }
            if (uiVoice != null)
            {
                uiVoice.Label.text = VoiceChat.Enabled
                    ? "VOICE CHAT: ON (HOLD N)" : "VOICE CHAT: OFF";
                uiVoice.Back.color = VoiceChat.Enabled
                    ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
            }
            if (uiVoiceHint != null)
            {
                uiVoiceHint.text = UseSteam
                    ? "Hold N during a battle. Steam captures the microphone; only soldiers near you hear you, and volume falls off with distance."
                    : "Voice chat requires Steam mode. LAN mode has no voice yet.";
            }
            if (uiSettingsStatus != null)
            {
                uiSettingsStatus.text = UseSteam
                    ? "Steam: " + SteamLobby.Status
                    : "LAN mode: direct TCP connection on port " + Plugin.Port + ".";
            }
        }

        private static string ModeName(SessionGameMode mode)
        {
            return mode == SessionGameMode.CapturePoints ? "capture points" : "kill all";
        }

        private string ReadyText()
        {
            int ready;
            int need;
            bool me = IsHost ? HostReady : ClientReady;
            if (IsHost)
            {
                ready = (HostReady ? 1 : 0);
                for (int i = 0; i < Clients.Count; i++)
                {
                    if (Clients[i] != null && Clients[i].Ready) ready++;
                }
                need = 1 + Clients.Count;
            }
            else if (ClientPlayers.Count > 0)
            {
                ready = 0;
                for (int i = 0; i < ClientPlayers.Count; i++)
                {
                    if (ClientPlayers[i] != null && ClientPlayers[i].Ready) ready++;
                }
                need = ClientPlayers.Count;
            }
            else
            {
                ready = (HostReady ? 1 : 0) + (ClientReady ? 1 : 0);
                need = 1 + (Connected ? 1 : 0);
            }
            return "READY: " + ready + " / " + need
                + (me ? "   · you are ready" : "");
        }

        private void UpdateSideButton(UIKit.ButtonParts button, int side)
        {
            if (button == null)
            {
                return;
            }
            bool active = Cooperative && battleActive && Director != null && Director.Possessed
                ? Director.Possessed.Team == side : LocalSide == side;
            button.Label.text = (side == 0 ? "ALPHA" : "BRAVO") + (active ? "  ✓" : "");
            button.Back.color = active
                ? new Color(0.22f, 0.42f, 0.24f, 0.95f)
                : new Color(0.11f, 0.125f, 0.14f, 0.92f);
            button.Button.interactable = !(battleActive && !Cooperative);
        }

        private void ToggleVoice()
        {
            VoiceChat.SetEnabled(!VoiceChat.Enabled);
            Plugin.VoiceChat = VoiceChat.Enabled;
            Plugin.SaveConfig();
            SetStatus(VoiceChat.Enabled
                ? "Voice chat on. Hold N during a battle."
                : "Voice chat off.");
        }

        private void OpenUpdate()
        {
            try
            {
                Application.OpenURL(UpdateChecker.DownloadUrl);
                SetStatus("Открыл ссылку на обновление. Скачай latest.zip и замени мод.");
                Notice("Скачай DWMP-Steam-Mod-latest.zip и обнови мод.");
            }
            catch (Exception ex)
            {
                Plugin.Warn("Open update URL failed: " + ex.Message);
            }
        }

        private void CopySteamId()
        {
            if (!UseSteam || SteamTransport.LocalSteamId == 0)
            {
                SetStatus("Steam ID is not available. Create a Steam room first.");
                return;
            }
            string id = SteamTransport.LocalSteamId.ToString();
            try
            {
                GUIUtility.systemCopyBuffer = id;
                SetStatus("SteamID64 copied: " + id);
                Notice("SteamID64 copied: " + id);
            }
            catch (Exception ex)
            {
                Plugin.Warn("Copy SteamID failed: " + ex.Message);
                SetStatus("Could not copy the SteamID64.");
            }
        }

        private void CycleMap(int delta)
        {
            int count = SceneFlow.Maps.Length;
            if (count <= 0)
            {
                return;
            }
            int index = 0;
            for (int i = 0; i < count; i++)
            {
                if (SceneFlow.Maps[i].Scene == SelectedMap)
                {
                    index = i;
                    break;
                }
            }
            index = (index + delta + count) % count;
            SelectedMap = SceneFlow.Maps[index].Scene;
            SteamLobby.UpdateHostData();
        }

        private void UpdateUi()
        {
            if (!uiBuilt)
            {
                if (PanelOpen)
                {
                    BuildUi();
                }
                return;
            }
            if (PanelOpen)
            {
                if (uiDirty)
                {
                    uiDirty = false;
                }
                RefreshUi();
            }
            else if (uiPanel != null && uiPanel.gameObject.activeSelf)
            {
                uiPanel.gameObject.SetActive(false);
            }
        }
    }
}
