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

        private GameObject uiOffline;
        private InputField uiName;
        private InputField uiJoinAddress;
        private Button uiCreate;
        private UIKit.ButtonParts uiCreateParts;
        private Text uiJoinLabel;
        private UIKit.ButtonParts uiTransport;
        private Button uiJoin;

        private GameObject uiHost;
        private Text uiHostAddress;
        private UIKit.ButtonParts uiCopySteam;
        private Text uiHostRemote;
        private Text uiHostSideLabel;
        private Text uiMapValue;
        private UIKit.ButtonParts[] uiSideHost = new UIKit.ButtonParts[2];
        private UIKit.ButtonParts uiMapPrev;
        private UIKit.ButtonParts uiMapNext;
        private UIKit.ButtonParts uiLoadBattle;
        private UIKit.ButtonParts uiStartFight;
        private UIKit.ButtonParts uiBackSetup;
        private UIKit.ButtonParts uiResend;
        private UIKit.ButtonParts uiHostDisconnect;
        private UIKit.ButtonParts uiModeKill;
        private UIKit.ButtonParts uiModeCapture;
        private Text uiReadyHostText;

        private GameObject uiClient;
        private Text uiClientHost;
        private UIKit.ButtonParts[] uiSideClient = new UIKit.ButtonParts[2];
        private Text uiClientBattle;
        private UIKit.ButtonParts uiPossess;
        private UIKit.ButtonParts uiRelease;
        private Text uiClientControlling;
        private UIKit.ButtonParts uiClientDisconnect;
        private Text uiClientMode;
        private UIKit.ButtonParts uiClientModeKill;
        private UIKit.ButtonParts uiClientModeCapture;
        private UIKit.ButtonParts uiReadyClient;
        private Text uiClientReadyText;

        private RectTransform uiLobbyPanel;
        private Text uiPlayersLabel;
        private Text uiChatLog;
        private InputField uiChatInput;
        private Button uiChatSend;

        private bool uiBuilt;
        private bool uiDirty = true;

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
                Image panel = UIKit.Box(uiCanvas.transform, "DWMP Panel", new Color(0.045f, 0.052f, 0.06f, 0.97f));
                panel.raycastTarget = true;
                uiPanel = panel.rectTransform;
                UIKit.Place(uiPanel, new Vector2(1f, 1f), new Vector2(-16f, -16f), new Vector2(460f, 660f));

                uiTitle = UIKit.Label(uiPanel, ModText.T("DUMMYWAR MULTIPLAYER"), 24, UIKit.Accent, TextAnchor.MiddleLeft, true);
                UIKit.Place(uiTitle.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -14f), new Vector2(420f, 30f));
                uiHint = UIKit.Label(uiPanel, ModText.T("LAN co-op / PvP · mod ") + Plugin.PluginVersion, 12, UIKit.Muted);
                UIKit.Place(uiHint.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -42f), new Vector2(420f, 18f));
                uiStatus = UIKit.Label(uiPanel, ModText.T("Multiplayer is off"), 13, UIKit.Text, TextAnchor.UpperLeft);
                uiStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
                uiStatus.verticalOverflow = VerticalWrapMode.Truncate;
                UIKit.Place(uiStatus.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -62f), new Vector2(420f, 38f));

                BuildOfflineSection();
                BuildHostSection();
                BuildClientSection();
                BuildLobbyPanel();
                BuildFooter();
            }
            finally
            {
                UIKit.EndBuild();
            }
            uiBuilt = true;
            uiDirty = true;
            RefreshUi();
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

        private void BuildOfflineSection()
        {
            RectTransform offlineRoot = UIKit.Node(uiPanel, "Offline");
            UIKit.Fill(offlineRoot);
            uiOffline = offlineRoot.gameObject;
            Text nameLabel = UIKit.Label(uiOffline.transform, ModText.T("Your name"), 13, UIKit.Muted);
            UIKit.Place(nameLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -110f), new Vector2(100f, 20f));
            uiName = UIKit.MakeInput(uiOffline.transform, PlayerName, ModText.T("Player name"), v => { PlayerName = v; Plugin.SaveConfig(); }, 16, 32);
            UIKit.Place(((RectTransform)uiName.transform), new Vector2(0f, 1f), new Vector2(20f, -132f), new Vector2(420f, 34f));

            uiCreateParts = UIKit.MakeButton(uiOffline.transform, ModText.T("CREATE ROOM (HOST)"), "flag", UIKit.Accent, CreateRoom, 16);
            uiCreate = uiCreateParts.Button;
            UIKit.Place((RectTransform)uiCreate.transform, new Vector2(0f, 1f), new Vector2(20f, -178f), new Vector2(420f, 38f));

            uiJoinLabel = UIKit.Label(uiOffline.transform, ModText.T("Host LAN address"), 13, UIKit.Muted);
            UIKit.Place(uiJoinLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -230f), new Vector2(200f, 20f));
            uiJoinAddress = UIKit.MakeInput(uiOffline.transform, JoinAddress, "192.168.1.50", v => JoinAddress = v, 16, 64);
            UIKit.Place((RectTransform)uiJoinAddress.transform, new Vector2(0f, 1f), new Vector2(20f, -252f), new Vector2(420f, 34f));

            uiJoin = UIKit.MakeButton(uiOffline.transform, ModText.T("JOIN ROOM"), "target", UIKit.Good, () => JoinRoom(JoinAddress), 16).Button;
            UIKit.Place((RectTransform)uiJoin.transform, new Vector2(0f, 1f), new Vector2(20f, -298f), new Vector2(420f, 38f));

            Text transportLabel = UIKit.Label(uiOffline.transform, ModText.T("Connection"), 13, UIKit.Muted);
            UIKit.Place(transportLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -344f), new Vector2(200f, 20f));
            uiTransport = UIKit.MakeButton(uiOffline.transform, ModText.T("LAN (TCP)"), "info", UIKit.PanelLight, ToggleTransport, 14);
            UIKit.Place((RectTransform)uiTransport.Button.transform, new Vector2(0f, 1f), new Vector2(20f, -366f), new Vector2(420f, 34f));

            Text help = UIKit.Label(uiOffline.transform,
                ModText.T("LAN: share the host IP. Steam: start Steam + Spacewar 480, switch to STEAM P2P, host creates a room and shares SteamID64. All players build their own side and press READY. F7 panel, F5 possess, F6 release."), 12, UIKit.Muted, TextAnchor.UpperLeft);
            help.horizontalOverflow = HorizontalWrapMode.Wrap;
            help.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(help.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -412f), new Vector2(420f, 96f));
        }

        private void BuildHostSection()
        {
            RectTransform hostRoot = UIKit.Node(uiPanel, "Host");
            UIKit.Fill(hostRoot);
            uiHost = hostRoot.gameObject;
            float y = -108f;
            uiHostAddress = UIKit.Label(uiHost.transform, "", 13, UIKit.Muted);
            uiHostAddress.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(uiHostAddress.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 16f), new Vector2(290f, 36f));
            uiCopySteam = UIKit.MakeButton(uiHost.transform, ModText.T("COPY ID"), "info", UIKit.Accent, CopySteamId, 13);
            UIKit.Place((RectTransform)uiCopySteam.Button.transform, new Vector2(0f, 1f), new Vector2(320f, y - 16f), new Vector2(120f, 32f));
            uiHostRemote = UIKit.Label(uiHost.transform, "", 14, UIKit.Text);
            UIKit.Place(uiHostRemote.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 56f), new Vector2(420f, 24f));
            uiHostSideLabel = UIKit.Label(uiHost.transform, ModText.T("Your side"), 13, UIKit.Muted);
            UIKit.Place(uiHostSideLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 88f), new Vector2(200f, 20f));
            uiSideHost[0] = UIKit.MakeButton(uiHost.transform, ModText.T("Alpha"), "flag", UIKit.Accent, () => SendSide(0), 15);
            UIKit.Place((RectTransform)uiSideHost[0].Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 112f), new Vector2(200f, 34f));
            uiSideHost[1] = UIKit.MakeButton(uiHost.transform, ModText.T("Bravo"), "flag", UIKit.Bad, () => SendSide(1), 15);
            UIKit.Place((RectTransform)uiSideHost[1].Button.transform, new Vector2(0f, 1f), new Vector2(240f, y - 112f), new Vector2(200f, 34f));

            Text mapLabel = UIKit.Label(uiHost.transform, ModText.T("Map"), 13, UIKit.Muted);
            UIKit.Place(mapLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 158f), new Vector2(100f, 20f));
            uiMapValue = UIKit.Label(uiHost.transform, "", 15, UIKit.Text, TextAnchor.MiddleCenter, true);
            UIKit.Place(uiMapValue.rectTransform, new Vector2(0f, 1f), new Vector2(110f, y - 182f), new Vector2(240f, 36f));
            uiMapPrev = UIKit.MakeButton(uiHost.transform, "", "back", UIKit.PanelLight, () => CycleMap(-1), 16);
            UIKit.Place((RectTransform)uiMapPrev.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 182f), new Vector2(44f, 36f));
            uiMapNext = UIKit.MakeButton(uiHost.transform, "", "next", UIKit.PanelLight, () => CycleMap(1), 16);
            UIKit.Place((RectTransform)uiMapNext.Button.transform, new Vector2(0f, 1f), new Vector2(396f, y - 182f), new Vector2(44f, 36f));

            Text modeLabel = UIKit.Label(uiHost.transform, ModText.T("Room play"), 13, UIKit.Muted);
            UIKit.Place(modeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 228f), new Vector2(200f, 20f));
            uiModeKill = UIKit.MakeButton(uiHost.transform, ModText.T("VERSUS"), "target", UIKit.Accent, () => SetRoomRules(false), 14);
            UIKit.Place((RectTransform)uiModeKill.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 252f), new Vector2(200f, 34f));
            uiModeCapture = UIKit.MakeButton(uiHost.transform, ModText.T("CO-OP"), "flag", UIKit.Good, () => SetRoomRules(true), 14);
            UIKit.Place((RectTransform)uiModeCapture.Button.transform, new Vector2(0f, 1f), new Vector2(240f, y - 252f), new Vector2(200f, 34f));

            uiLoadBattle = UIKit.MakeButton(uiHost.transform, ModText.T("LOAD BATTLE FOR BOTH"), "play", UIKit.Good, SendStartBattle, 16);
            UIKit.Place((RectTransform)uiLoadBattle.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 298f), new Vector2(420f, 38f));

            uiStartFight = UIKit.MakeButton(uiHost.transform, ModText.T("READY TO START"), "play", UIKit.Good, ToggleLocalReady, 16);
            UIKit.Place((RectTransform)uiStartFight.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 344f), new Vector2(420f, 38f));
            uiReadyHostText = UIKit.Label(uiHost.transform, "", 12, UIKit.Muted);
            UIKit.Place(uiReadyHostText.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 388f), new Vector2(420f, 22f));

            uiBackSetup = UIKit.MakeButton(uiHost.transform, ModText.T("BACK TO SETUP"), "back", UIKit.Accent, () => { if (Editor != null) Editor.BackToSetup(); }, 15);
            UIKit.Place((RectTransform)uiBackSetup.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 416f), new Vector2(420f, 36f));
            uiResend = UIKit.MakeButton(uiHost.transform, ModText.T("RESEND SCENARIO"), "info", UIKit.Muted, SendScenarioNow, 14);
            UIKit.Place((RectTransform)uiResend.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 458f), new Vector2(420f, 30f));

            uiHostDisconnect = UIKit.MakeButton(uiHost.transform, ModText.T("DISCONNECT / CLOSE ROOM"), "back", UIKit.Bad, () => CloseSession("Disconnected"), 14);
            UIKit.Place((RectTransform)uiHostDisconnect.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 498f), new Vector2(420f, 32f));
        }

        private void BuildClientSection()
        {
            RectTransform clientRoot = UIKit.Node(uiPanel, "Client");
            UIKit.Fill(clientRoot);
            uiClient = clientRoot.gameObject;
            float y = -108f;
            uiClientHost = UIKit.Label(uiClient.transform, "", 14, UIKit.Text);
            uiClientHost.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(uiClientHost.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 18f), new Vector2(420f, 40f));
            Text sideLabel = UIKit.Label(uiClient.transform, ModText.T("Your side"), 13, UIKit.Muted);
            UIKit.Place(sideLabel.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 62f), new Vector2(200f, 20f));
            uiSideClient[0] = UIKit.MakeButton(uiClient.transform, ModText.T("Alpha"), "flag", UIKit.Accent, () => SendSide(0), 15);
            UIKit.Place((RectTransform)uiSideClient[0].Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 86f), new Vector2(200f, 34f));
            uiSideClient[1] = UIKit.MakeButton(uiClient.transform, ModText.T("Bravo"), "flag", UIKit.Bad, () => SendSide(1), 15);
            UIKit.Place((RectTransform)uiSideClient[1].Button.transform, new Vector2(0f, 1f), new Vector2(240f, y - 86f), new Vector2(200f, 34f));

            uiClientMode = UIKit.Label(uiClient.transform, ModText.T("Room play"), 13, UIKit.Muted);
            UIKit.Place(uiClientMode.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 132f), new Vector2(420f, 20f));
            uiClientModeKill = UIKit.MakeButton(uiClient.transform, ModText.T("VERSUS"), "target", UIKit.Accent, () => SetRoomRules(false), 14);
            UIKit.Place((RectTransform)uiClientModeKill.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 154f), new Vector2(200f, 32f));
            uiClientModeCapture = UIKit.MakeButton(uiClient.transform, ModText.T("CO-OP"), "flag", UIKit.Good, () => SetRoomRules(true), 14);
            UIKit.Place((RectTransform)uiClientModeCapture.Button.transform, new Vector2(0f, 1f), new Vector2(240f, y - 154f), new Vector2(200f, 32f));

            uiReadyClient = UIKit.MakeButton(uiClient.transform, ModText.T("READY TO START"), "play", UIKit.Good, ToggleLocalReady, 16);
            UIKit.Place((RectTransform)uiReadyClient.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 198f), new Vector2(420f, 38f));
            uiClientReadyText = UIKit.Label(uiClient.transform, "", 12, UIKit.Muted);
            UIKit.Place(uiClientReadyText.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 242f), new Vector2(420f, 22f));

            uiClientBattle = UIKit.Label(uiClient.transform, "", 13, UIKit.Text, TextAnchor.UpperLeft);
            uiClientBattle.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(uiClientBattle.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 270f), new Vector2(420f, 36f));
            uiPossess = UIKit.MakeButton(uiClient.transform, ModText.T("POSSESS (F5)"), "target", UIKit.Good, PossessNextForLocalPlayer, 16);
            UIKit.Place((RectTransform)uiPossess.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 314f), new Vector2(200f, 38f));
            uiRelease = UIKit.MakeButton(uiClient.transform, ModText.T("RELEASE (F6)"), "back", UIKit.Accent, () => ReleaseLocalPossession(true), 16);
            UIKit.Place((RectTransform)uiRelease.Button.transform, new Vector2(0f, 1f), new Vector2(240f, y - 314f), new Vector2(200f, 38f));
            uiClientControlling = UIKit.Label(uiClient.transform, "", 13, UIKit.Muted);
            UIKit.Place(uiClientControlling.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y - 360f), new Vector2(420f, 24f));

            uiClientDisconnect = UIKit.MakeButton(uiClient.transform, ModText.T("DISCONNECT"), "back", UIKit.Bad, () => CloseSession("Disconnected"), 15);
            UIKit.Place((RectTransform)uiClientDisconnect.Button.transform, new Vector2(0f, 1f), new Vector2(20f, y - 398f), new Vector2(420f, 36f));
        }

        private void BuildLobbyPanel()
        {
            Image panel = UIKit.Box(uiCanvas.transform, "DWMP Lobby", new Color(0.045f, 0.052f, 0.06f, 0.97f));
            panel.raycastTarget = true;
            uiLobbyPanel = panel.rectTransform;
            UIKit.Place(uiLobbyPanel, new Vector2(1f, 1f), new Vector2(-492f, -16f), new Vector2(380f, 520f));

            Text title = UIKit.Label(uiLobbyPanel, ModText.T("PLAYERS & CHAT"), 18, UIKit.Accent, TextAnchor.MiddleLeft, true);
            UIKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(348f, 26f));

            uiPlayersLabel = UIKit.Label(uiLobbyPanel, "", 12, UIKit.Text, TextAnchor.UpperLeft);
            uiPlayersLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiPlayersLabel.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiPlayersLabel.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -46f), new Vector2(348f, 150f));

            uiChatLog = UIKit.Label(uiLobbyPanel, "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            uiChatLog.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiChatLog.verticalOverflow = VerticalWrapMode.Truncate;
            UIKit.Place(uiChatLog.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -204f), new Vector2(348f, 238f));

            uiChatInput = UIKit.MakeInput(uiLobbyPanel, "", ModText.T("Message..."), v => ChatDraft = v, 13, 240);
            UIKit.Place((RectTransform)uiChatInput.transform, new Vector2(0f, 1f), new Vector2(16f, -456f), new Vector2(270f, 32f));
            uiChatInput.onEndEdit.AddListener(v =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    SendChatFromUi();
                }
            });

            UIKit.ButtonParts send = UIKit.MakeButton(uiLobbyPanel, ModText.T("SEND"), "target", UIKit.Accent, SendChatFromUi, 13);
            uiChatSend = send.Button;
            UIKit.Place((RectTransform)uiChatSend.transform, new Vector2(0f, 1f), new Vector2(294f, -456f), new Vector2(70f, 32f));

            uiLobbyPanel.gameObject.SetActive(false);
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
                    sb.Append(ModText.T("Waiting for players..."));
                }
            }
            else if (IsClient)
            {
                if (ClientPlayers.Count == 0)
                {
                    sb.Append(ModText.T("Waiting for players..."));
                }
                for (int i = 0; i < ClientPlayers.Count; i++)
                {
                    PlayerInfo p = ClientPlayers[i];
                    sb.Append(p.Name);
                    if (p.Id == LocalSessionId) sb.Append(ModText.T(" (you)"));
                    sb.Append(" — ").Append(SideName(p.Side));
                    if (p.Ready) sb.Append(" ✓");
                    sb.AppendLine();
                }
            }
            return sb.ToString();
        }

        private void BuildFooter()
        {            Text footer = UIKit.Label(uiPanel, ModText.T("F7 close · F5 possess · F6 release · Esc menu"), 11, new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleLeft);
            UIKit.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(20f, 12f), new Vector2(420f, 18f));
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
                float top = (Editor != null && IsBattleMap(CurrentScene)) ? -80f : -16f;
                uiPanel.anchoredPosition = new Vector2(-16f, top);
                uiPanel.gameObject.SetActive(open);
            }
            if (!open)
            {
                return;
            }
            if (uiStatus != null)
            {
                uiStatus.text = Status;
            }
            bool offline = Role == NetRole.None;
            bool host = IsHost;
            bool client = IsClient;
            uiOffline.SetActive(offline);
            uiHost.SetActive(host);
            uiClient.SetActive(client);

            bool inRoom = host || client;
            if (uiLobbyPanel != null)
            {
                uiLobbyPanel.gameObject.SetActive(open && inRoom);
                if (open && inRoom)
                {
                    if (uiPlayersLabel != null) uiPlayersLabel.text = BuildPlayerListText();
                    if (uiChatLog != null) uiChatLog.text = string.Join("\n", ChatLog);
                    if (uiChatInput != null && !uiChatInput.isFocused && uiChatInput.text != ChatDraft)
                    {
                        uiChatInput.SetTextWithoutNotify(ChatDraft ?? "");
                    }
                }
            }

            if (offline)
            {
                uiCreate.gameObject.SetActive(true);
                uiJoin.gameObject.SetActive(true);
                if (uiCreateParts != null)
                {
                    uiCreateParts.Label.text = UseSteam ? ModText.T("CREATE STEAM ROOM (HOST)") : ModText.T("CREATE ROOM (HOST)");
                }
                if (uiJoinLabel != null)
                {
                    uiJoinLabel.text = UseSteam ? ModText.T("Host SteamID64") : ModText.T("Host LAN address");
                }
                if (uiJoinAddress != null && uiJoinAddress.placeholder is Text placeholder)
                {
                    placeholder.text = UseSteam ? "7656119..." : "192.168.1.50";
                }
                if (uiTransport != null)
                {
                    uiTransport.Label.text = UseSteam ? ModText.T("STEAM P2P (SPACEWAR 480)") : ModText.T("LAN (TCP)");
                    uiTransport.Back.color = UseSteam ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                }
                if (uiName.text != PlayerName)
                {
                    uiName.SetTextWithoutNotify(PlayerName ?? "");
                }
                if (uiJoinAddress.text != JoinAddress)
                {
                    uiJoinAddress.SetTextWithoutNotify(JoinAddress ?? "");
                }
            }
            else if (host)
            {
                bool inEditor = Editor != null && IsBattleMap(CurrentScene);
                uiHostAddress.text = UseSteam
                    ? ModText.T("SteamID64: ") + SteamTransport.LocalSteamId + ModText.T(" (share with your friend)")
                    : ModText.T("Your address: ") + string.Join(ModText.T(" / "), LocalAddresses()) + ":" + Plugin.Port;
                if (uiCopySteam != null)
                {
                    uiCopySteam.Button.gameObject.SetActive(UseSteam);
                    uiCopySteam.Button.interactable = UseSteam && SteamTransport.LocalSteamId != 0;
                }
                uiHostRemote.text = (1 + Clients.Count) + " / " + (MaxClients + 1) + ModText.T(" players");
                uiHostRemote.color = Clients.Count > 0 ? UIKit.Good : UIKit.Accent;
                UpdateSideButton(uiSideHost[0], 0);
                UpdateSideButton(uiSideHost[1], 1);
                uiMapValue.text = MapName(SelectedMap);
                uiMapPrev.Button.gameObject.SetActive(!inEditor);
                uiMapNext.Button.gameObject.SetActive(!inEditor);
                uiLoadBattle.Button.gameObject.SetActive(!inEditor);
                bool modes = !battleActive;
                uiModeKill.Button.gameObject.SetActive(modes);
                uiModeCapture.Button.gameObject.SetActive(modes);
                uiModeKill.Back.color = !Cooperative ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                uiModeCapture.Back.color = Cooperative ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                uiStartFight.Button.gameObject.SetActive(inEditor && !battleActive);
                uiStartFight.Button.interactable = !battleActive;
                uiStartFight.Label.text = HostReady ? ModText.T("READY ✓ (WAITING)") : ModText.T("READY TO START");
                uiReadyHostText.text = ReadyText();
                uiReadyHostText.gameObject.SetActive(inEditor && !battleActive);
                uiBackSetup.Button.gameObject.SetActive(inEditor && battleActive);
                uiResend.Button.gameObject.SetActive(inEditor);
                uiHostDisconnect.Button.gameObject.SetActive(true);
            }
            else if (client)
            {
                uiClientHost.text = ModText.T("Host: ") + (Connected ? RemoteName : ModText.T("connecting..."))
                    + " · " + ClientPlayers.Count + ModText.T(" players");
                UpdateSideButton(uiSideClient[0], 0);
                UpdateSideButton(uiSideClient[1], 1);
                uiClientMode.text = ModText.T("Room play");
                uiClientModeKill.Button.gameObject.SetActive(!battleActive);
                uiClientModeCapture.Button.gameObject.SetActive(!battleActive);
                uiClientModeKill.Back.color = !Cooperative ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                uiClientModeCapture.Back.color = Cooperative ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : UIKit.PanelLight;
                uiClientModeKill.Button.interactable = false;
                uiClientModeCapture.Button.interactable = false;
                bool inEditor = Editor != null && !battleActive;
                uiReadyClient.Button.gameObject.SetActive(inEditor);
                uiReadyClient.Button.interactable = inEditor;
                uiReadyClient.Label.text = ClientReady ? ModText.T("READY ✓ (WAITING)") : ModText.T("READY TO START");
                uiClientReadyText.text = ReadyText();
                uiClientMode.gameObject.SetActive(!battleActive);
                uiClientReadyText.gameObject.SetActive(!battleActive);
                uiClientBattle.text = battleActive
                    ? (replicasReady ? ModText.T("Battle synchronized.") : ModText.T("Synchronizing the battle..."))
                    : (Editor != null ? ModText.T("Waiting for the host. The editor is synchronized.") : ModText.T("Waiting for the host..."));
                uiClientBattle.color = battleActive && !replicasReady ? UIKit.Accent : UIKit.Muted;
                uiPossess.Button.gameObject.SetActive(battleActive);
                uiRelease.Button.gameObject.SetActive(battleActive);
                uiPossess.Button.interactable = replicasReady;
                uiClientControlling.text = Director != null && Director.Possessed != null ? ModText.T("Controlling: ") + Director.Possessed.name : ModText.T("Spectating");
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
            return ModText.T("READY: ") + ready + ModText.T(" / ") + need + (me ? ModText.T("   · you are ready") : "");
        }

        private void UpdateSideButton(UIKit.ButtonParts button, int side)
        {
            if (button == null)
            {
                return;
            }
            bool active = Cooperative && battleActive && Director != null && Director.Possessed ? Director.Possessed.Team == side : LocalSide == side;
            button.Label.text = (side == 0 ? ModText.T("Alpha") : ModText.T("Bravo")) + (active ? ModText.T("  ✓") : "");
            button.Back.color = active ? new Color(0.22f, 0.42f, 0.24f, 0.95f) : new Color(0.11f, 0.125f, 0.14f, 0.92f);
            button.Button.interactable = !(battleActive && !Cooperative);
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
        {            int count = SceneFlow.Maps.Length;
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
