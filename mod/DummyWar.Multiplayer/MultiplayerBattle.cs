using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DummyWar.Multiplayer
{
    internal sealed partial class MultiplayerManager
    {
        private int lastBroadcastHostPossess = -1;
        private bool hostPossessDirty;
        internal bool ManualRelease;
        private bool hasPendingFight;
        private byte[] pendingFightScenario;
        private int pendingFightRevision;
        private int pendingFightMax;
        private int pendingFightHostSide;
        private int pendingFightMode;
        private int announcedFightRevision;
        private int appliedFightRevision;
        private int confirmedClientUnitId = -1;
        private bool hadLivingPossession;
        private float giveUpHeld;
        private float giveUpRetryAt;
        private int giveUpAttempts;
        private float lastSnapshotTime;
        private UnitDesc lastLocalUnitDesc;
        private float nextClientBattleReadyAt;
        private float nextFightResendAt;
        private float nextSceneResendAt;
        private float battleReadyDeadline;
        private bool snapshotTimeoutLogged;
        private byte[] lastFightContent;
        private int lastFightMax;
        private int lastFightHostSide;
        private int lastFightMode;

        // Reused snapshot scratch buffers. The wire payload itself is still copied
        // once per snapshot because the transport keeps the byte[] until its send
        // thread has written it; everything else here is allocation-free per tick.
        private MemoryStream snapshotStream;
        private BinaryWriter snapshotWriter;
        private MemoryStream objectBlockStream;
        private BinaryWriter objectBlockWriter;
        // Start/length of each successfully serialized unit/vehicle block in
        // objectBlockStream. A failed object's partial bytes are abandoned and
        // overwritten by the next object; only these ranges are copied out.
        private int[] blockStarts = new int[128];
        private int[] blockLengths = new int[128];
        private readonly List<CombatBrain> snapshotBrains = new List<CombatBrain>(64);
        private readonly List<Vehicle> snapshotVehicles = new List<Vehicle>(16);

        // Client-side receive pools. UnitState is safe to refill in place because
        // ReplicaUnit copies part poses; only HostArmPose is retained, and it is
        // intentionally updated in place to the newest snapshot.
        private readonly List<UnitState> snapshotStates = new List<UnitState>(64);
        private readonly List<VehicleState> snapshotCars = new List<VehicleState>(16);
        private readonly Dictionary<int, UnitState> unitStatePool = new Dictionary<int, UnitState>(64);
        private byte[] weaponIdBytes = new byte[128];
        private char[] weaponIdChars = new char[128];

        internal void PollGameTransitions()
        {
            if ((!IsHost && !IsClient) || Editor == null || Director == null)
            {
                return;
            }
            bool editing = GameAccess.Editing(Editor);
            if (IsHost)
            {
                bool allReady = ClientsAll(c => c.Ready);
                if (lastPolledEditing && !editing && !battleActive)
                {
                    if (Connected && !allowFightStart && !(HostReady && allReady))
                    {
                        if (allReady && !HostReady)
                        {
                            HostReady = true;
                            NextReadyCheckAt = 0f;
                            SendReadyState();
                        }
                        else
                        {
                            suppressNetwork = true;
                            applyingRemote = true;
                            try { Editor.BackToSetup(); } catch { }
                            finally { applyingRemote = false; suppressNetwork = false; }
                            if (!HostReady)
                            {
                                HostReady = true;
                            }
                            NextReadyCheckAt = 0f;
                            SendReadyState();
                            Notice(allReady ? "READY registered. Starting..." : "READY registered. Waiting for the other players.");
                            lastPolledEditing = editing;
                            return;
                        }
                    }
                    OnHostFightStarted();
                }
                else if (!lastPolledEditing && editing && battleActive)
                {
                    OnHostBackToSetup();
                }
            }
            else if (IsClient)
            {
                if (lastPolledEditing && !editing && !battleActive && !applyingRemote)
                {
                    suppressNetwork = true;
                    applyingRemote = true;
                    try { Editor.BackToSetup(); } catch { }
                    finally { applyingRemote = false; suppressNetwork = false; }
                    if (!ClientReady)
                    {
                        ClientReady = true;
                        Send(MsgType.Ready, w => w.Write(true));
                    }
                    Notice("READY registered. The host starts when all players are ready.");
                    lastPolledEditing = editing;
                    return;
                }
            }
            lastPolledEditing = editing;

            CombatBrain current = Director.Possessed;
            if (current != lastPolledPossessed)
            {
                if (current != null)
                {
                    string reason;
                    if (!CanPossess(current, out reason))
                    {
                        suppressNextRelease = true;
                        suppressNetwork = true;
                        try { Director.Release(); } finally { suppressNetwork = false; }
                        Notice("Cannot take that soldier: " + reason);
                        lastPolledPossessed = null;
                        return;
                    }
                    ResetPossessionView(current);
                    OnPossessed(current);
                    lastPolledPossessed = current;
                }
                else
                {
                    if (lastPolledPossessed != null && !suppressNextRelease)
                    {
                        OnReleased();
                    }
                    suppressNextRelease = false;
                    lastPolledPossessed = null;
                }
            }
        }


        internal void ToggleLocalReady()
        {
            if (battleActive)
            {
                return;
            }
            if (Editor == null || !GameAccess.Editing(Editor))
            {
                Notice("Load the battle scene first.");
                return;
            }
            NextReadyCheckAt = 0f;
            if (IsHost)
            {
                HostReady = !HostReady;
                Plugin.Info("Host ready: " + HostReady);
                SendReadyState();
                BroadcastPlayerList();
                MaybeStartReadyFight();
            }
            else if (IsClient)
            {
                ClientReady = !ClientReady;
                Plugin.Info("Client ready: " + ClientReady);
                Send(MsgType.Ready, w => w.Write(ClientReady));
            }
        }

        internal void ResetReadiness(bool notify)
        {
            HostReady = false;
            ClientReady = false;
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] != null) Clients[i].Ready = false;
            }
            NextReadyCheckAt = 0f;
            if (notify && IsHost && Clients.Count > 0)
            {
                SendReadyState();
                BroadcastPlayerList();
            }
        }

        internal void SendReadyState()
        {
            if (!IsHost) return;
            bool allReady = ClientsAll(c => c.Ready);
            for (int i = 0; i < Clients.Count; i++)
            {
                SendReadyState(Clients[i], allReady);
            }
        }

        internal void SendReadyState(ClientSession to)
        {
            SendReadyState(to, ClientsAll(c => c.Ready));
        }

        private void SendReadyState(ClientSession to, bool allReady)
        {
            if (to == null) return;
            SendTo(to, MsgType.ReadyState, w =>
            {
                w.Write(HostReady);
                w.Write(allReady);
            });
        }

        private void HandleReady(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            from.Ready = r.ReadBoolean();
            if (from.Ready)
            {
                // READY can only be pressed inside the loaded sandbox, so it also
                // confirms the scene even if the separate SceneReady packet was lost.
                from.SceneReady = true;
            }
            NextReadyCheckAt = 0f;
            SyncPrimaryClient();
            Plugin.Info("Client ready state: " + from.Name + " = " + from.Ready);
            SendReadyState();
            BroadcastPlayerList();
            MaybeStartReadyFight();
        }

        private void HandleReadyState(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            HostReady = r.ReadBoolean();
            bool allReady = r.ReadBoolean();
            if (allReady)
            {
                ClientReady = true;
            }
        }

        internal void MaybeStartReadyFight()
        {
            if (!IsHost || battleActive || Editor == null || !GameAccess.Editing(Editor))
            {
                return;
            }
            if (!HostReady)
            {
                return;
            }
            if (!ClientsAll(c => c.Ready && c.SceneReady))
            {
                return;
            }
            if (Time.unscaledTime < NextReadyCheckAt)
            {
                return;
            }
            NextReadyCheckAt = Time.unscaledTime + 0.5f;
            allowFightStart = true;
            try
            {
                Editor.StartFight();
            }
            catch (Exception ex)
            {
                Plugin.Error("Ready start failed: " + ex);
            }
            finally
            {
                allowFightStart = false;
            }
            if (Editor != null && GameAccess.Editing(Editor))
            {
                ResetReadiness(true);
                Notice("Could not start the battle. Reset READY and try again.");
            }
        }

        internal void CheckKillAllWin()
        {
            if (!IsHost || !battleActive || ModeChoice != SessionGameMode.KillAll || MatchWinner >= 0)
            {
                return;
            }
            if (Time.time - MatchStartedAt < 2f)
            {
                return;
            }
            if (Time.time < NextReadyCheckAt)
            {
                return;
            }
            NextReadyCheckAt = Time.time + 0.5f;
            int alive0 = 0;
            int alive1 = 0;
            for (int i = 0; i < CombatBrain.All.Count; i++)
            {
                CombatBrain b = CombatBrain.All[i];
                if (!b || !b.Alive || b.Body == null || b.Body.Body == null)
                {
                    continue;
                }
                if (b.Team == 0) alive0++;
                else if (b.Team == 1) alive1++;
            }
            int winner = -1;
            if (alive0 == 0 && alive1 == 0) winner = -2;
            else if (alive0 == 0) winner = 1;
            else if (alive1 == 0) winner = 0;
            if (winner == -1)
            {
                return;
            }
            MatchWinner = winner;
            if (Connected)
            {
                Send(MsgType.MatchWin, w => w.Write(winner));
            }
            if (winner == -2)
            {
                Notice("Both sides are down - draw.");
                SetStatus("Draw - both sides are down.");
            }
            else
            {
                Notice(MultiplayerManager.SideName(winner) + " eliminated the enemy - VICTORY!");
                SetStatus(MultiplayerManager.SideName(winner) + " wins by elimination.");
            }
            Plugin.Info("Kill-all winner: " + winner);
        }

        private void HandleMatchWin(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            int winner = r.ReadInt32();
            MatchWinner = winner;
            if (winner == -2)
            {
                Notice("Both sides are down - draw.");
            }
            else
            {
                Notice(MultiplayerManager.SideName(winner) + " eliminated the enemy - VICTORY!");
            }
        }

        internal void SetMode(SessionGameMode mode)
        {
            if (battleActive)
            {
                Notice("The win condition is fixed during a battle.");
                return;
            }
            if (IsClient)
            {
                if (ModeChoice == mode)
                {
                    return;
                }
                Send(MsgType.Mode, w => w.Write((int)mode));
                Notice("Requested win condition: " + (mode == SessionGameMode.CapturePoints ? "capture points" : "kill all"));
                return;
            }
            if (!IsHost || ModeChoice == mode)
            {
                return;
            }
            ModeChoice = mode;
            ApplyModeWin();
            ResetReadiness(true);
            SendMode();
            if (Editor != null && Connected)
            {
                SendScenarioNow();
            }
            else
            {
                RefreshScenarioBaseline();
                ForceScenarioAt = Time.unscaledTime + 0.25f;
            }
            Notice("Win condition: " + (mode == SessionGameMode.CapturePoints ? "capture points" : "kill all"));
            Plugin.Info("Mode set to " + mode);
            SteamLobby.UpdateHostData();
        }

        internal void ApplyModeWin()
        {
            if (Role == NetRole.None || Editor == null)
            {
                return;
            }
            RememberEditorSettings();
            Editor.Win = ModeChoice == SessionGameMode.KillAll
                ? SandboxEditor.WinRule.KillAll
                : SandboxEditor.WinRule.None;
        }

        internal void RefreshScenarioBaseline()
        {
            if (Editor == null)
            {
                return;
            }
            byte[] content = SerializeScenarioContent(BuildScenario());
            LocalScenarioHash = Hash64(content);
            LastLocalScenarioBytes = content;
        }

        internal void SendMode()
        {
            if (IsHost && Clients.Count > 0)
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    SendMode(Clients[i]);
                }
            }
        }

        internal void SendMode(ClientSession to)
        {
            if (to != null)
            {
                SendTo(to, MsgType.Mode, w => w.Write((int)ModeChoice));
            }
        }

        private void HandleMode(BinaryReader r)
        {
            SessionGameMode mode = (SessionGameMode)r.ReadInt32();
            if (mode != SessionGameMode.KillAll) return;
            if (IsClient)
            {
                ModeChoice = mode;
                ApplyModeWin();
                RefreshScenarioBaseline();
                Plugin.Info("Host mode: " + ModeChoice);
                return;
            }
            if (!IsHost || battleActive || ModeChoice == mode)
            {
                return;
            }
            ModeChoice = mode;
            ApplyModeWin();
            ResetReadiness(true);
            SendMode();
            if (Editor != null)
            {
                SendScenarioNow();
            }
            Notice("Other player selected win condition: " + (mode == SessionGameMode.CapturePoints ? "capture points" : "kill all"));
            Plugin.Info("Client requested mode: " + mode);
        }

        private void HandleCaptureState(BinaryReader r)
        {
            if (!IsClient || CapturePoints == null)
            {
                return;
            }
            CapturePoints.ApplyState(r);
        }

        private void HandleCaptureWin(BinaryReader r)
        {
            if (!IsClient || CapturePoints == null)
            {
                return;
            }
            int team = r.ReadInt32();
            CapturePoints.ApplyWinner(team);
        }

        internal void EnforceEditorSide()
        {
            if (!Connected || Editor == null || battleActive || !GameAccess.Editing(Editor))
            {
                return;
            }
            int side = Mathf.Clamp(EditorLocalSide, 0, 1);
            RememberEditorSettings();
            GameAccess.RestrictEditorTeam(Editor, side);
            editorTeamRestricted = true;
            List<SandboxEditor.Entry> selected = GameAccess.Selected(Editor);
            if (selected != null)
            {
                selected.RemoveAll(e => e == null || e.Team != side);
            }
        }

        internal void RemoveUnauthorizedClientSpawns()
        {
            if (!IsClient || !battleActive || !Connected || RemoteSpawning)
            {
                return;
            }
            CombatBrain[] all = CombatBrain.All.ToArray();
            for (int i = 0; i < all.Length; i++)
            {
                CombatBrain b = all[i];
                if (!b || GetBrainId(b) > 0)
                {
                    continue;
                }
                if (b.Body && Director != null && Director.Host != null)
                {
                    Director.Host.Unregister(b.Body);
                }
                try
                {
                    b.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(b.gameObject);
                }
                catch
                {
                }
                Notice("Reinforcements are controlled by the host.");
                Plugin.Info("Removed local-only brain " + b.name);
            }
        }

        // ---------------------------------------------------------------- editor sync

        private void UpdateEditorSync()
        {
            if (Editor == null || Director == null)
            {
                return;
            }
            if (battleActive || !GameAccess.Editing(Editor))
            {
                return;
            }
            float now = Time.unscaledTime;
            if (now < NextScenarioPollAt)
            {
                return;
            }
            NextScenarioPollAt = now + 0.22f;

            ApplyForceScenarioIfDue(now);

            ScenarioData data = BuildScenario();
            byte[] content = SerializeScenarioContent(data);
            ulong hash = Hash64(content);
            if (hash != LocalScenarioHash)
            {
                LocalScenarioHash = hash;
                LastLocalScenarioBytes = content;
                LastScenarioChangeAt = now;
                if (Connected)
                {
                    SendScenario(content, false);
                    Plugin.VerboseInfo("Scenario changed locally, sent " + data.Entries.Count + " entries");
                }
            }
        }

        private void ApplyForceScenarioIfDue(float now)
        {
            if (ForceScenarioAt > 0f && now >= ForceScenarioAt)
            {
                ForceScenarioAt = 0f;
                if (Connected)
                {
                    SendScenarioNow();
                }
            }
        }

        internal ScenarioData BuildScenario()
        {
            ScenarioData d = new ScenarioData
            {
                NextId = GameAccess.NextId(Editor),
                NextGroup = GameAccess.NextGroup(Editor),
                MissionName = Editor.MissionName ?? "",
                Briefing = Editor.Briefing ?? "",
                Objective = Editor.Objective ?? "",
                Win = (int)Editor.Win,
                PlayerId = Editor.PlayerId,
                Roster0 = GameAccess.RosterJson(0),
                Roster1 = GameAccess.RosterJson(1)
            };
            List<SandboxEditor.Entry> list = GameAccess.Entries(Editor);
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null)
                    {
                        d.Entries.Add(EntryData.From(list[i]));
                    }
                }
            }
            return d;
        }

        internal static byte[] SerializeScenarioContent(ScenarioData data)
        {
            using (MemoryStream ms = new MemoryStream(4096))
            {
                using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, true))
                {
                    data.Write(w, false, 0);
                }
                return ms.ToArray();
            }
        }

        internal void SendScenarioNow()
        {
            if (!Connected)
            {
                return;
            }
            ScenarioData data = BuildScenario();
            byte[] content = SerializeScenarioContent(data);
            ulong hash = Hash64(content);
            LocalScenarioHash = hash;
            LastLocalScenarioBytes = content;
            SendScenario(content, true);
            Plugin.Info("Sent scenario now: " + data.Entries.Count + " entries");
        }

        private void SendScenario(byte[] content, bool force)
        {
            ScenarioRevision++;
            int rev = ScenarioRevision;
            Send(MsgType.Scenario, w =>
            {
                w.Write(rev);
                w.Write(content.Length);
                w.Write(content);
            });
            if (force)
            {
                Plugin.Info("Scenario revision " + rev + " (" + content.Length + " bytes)");
            }
        }

        private void HandleScenario(ClientSession from, BinaryReader r)
        {
            int rev = r.ReadInt32();
            int length = r.ReadInt32();
            byte[] content = r.ReadBytes(length);
            if (Editor == null)
            {
                return;
            }
            if (battleActive || !GameAccess.Editing(Editor))
            {
                Plugin.VerboseInfo("Scenario ignored during battle");
                return;
            }
            ScenarioData data;
            using (MemoryStream ms = new MemoryStream(content))
            using (BinaryReader cr = new BinaryReader(ms, Encoding.UTF8))
            {
                data = ScenarioData.Read(cr, rev);
            }
            int remoteSide = IsHost ? (from != null ? from.Side : Mathf.Clamp(RemoteSide, 0, 1)) : -1;
            if (IsHost && from != null)
            {
                from.SceneReady = true;
            }
            ApplyScenarioData(data, true, remoteSide);
            if (IsHost)
            {
                // Merge the client's side into the host scenario and send the combined
                // scenario to every client, so all editors see the full battlefield.
                ForceScenarioAt = Time.unscaledTime + 0.15f;
            }
            byte[] canonical = SerializeScenarioContent(BuildScenario());
            ulong hash = Hash64(canonical);
            LocalScenarioHash = hash;
            LastLocalScenarioBytes = canonical;
            LastRemoteScenarioHash = hash;
            string first = data.Entries.Count > 0 ? (" first=" + data.Entries[0].Id + "@" + data.Entries[0].At) : "";
            int rs = Mathf.Clamp(RemoteSide, 0, 1);
            int rc = 0;
            string rf = "";
            List<SandboxEditor.Entry> after = GameAccess.Entries(Editor);
            if (after != null)
            {
                for (int i = 0; i < after.Count; i++)
                {
                    SandboxEditor.Entry e = after[i];
                    if (e != null && e.Team == rs)
                    {
                        rc++;
                        if (rf.Length == 0) rf = " remoteFirst=" + e.Id + "@" + e.At;
                    }
                }
            }
            Plugin.Info("Applied scenario revision " + rev + ", entries " + data.Entries.Count + first + " after remote=" + rc + rf);
        }

        internal void ApplyScenarioData(ScenarioData data, bool fromNetwork, int remoteSide = -1)
        {
            if (Editor == null || data == null)
            {
                return;
            }
            List<SandboxEditor.Entry> list = GameAccess.Entries(Editor);
            if (list == null)
            {
                return;
            }
            applyingRemote = true;
            try
            {
                int localSide = Mathf.Clamp(EditorLocalSide, 0, 1);
                bool acceptAllRemote = remoteSide < 0;
                int forcedRemoteSide = Mathf.Clamp(remoteSide, -1, 1);
                int localCount = 0;
                Dictionary<int, SandboxEditor.Entry> current = new Dictionary<int, SandboxEditor.Entry>();
                for (int i = 0; i < list.Count; i++)
                {
                    SandboxEditor.Entry e = list[i];
                    if (e == null)
                    {
                        continue;
                    }
                    current[e.Id] = e;
                    if (e.Team == localSide)
                    {
                        localCount++;
                    }
                }
                bool takeLocalIncoming = IsClient && localCount == 0;
                bool mergeOnly = IsHost && fromNetwork && forcedRemoteSide >= 0;
                bool IncomingTeam(int team)
                {
                    return (team != localSide && (acceptAllRemote || team == forcedRemoteSide)) ||
                           (takeLocalIncoming && team == localSide);
                }

                HashSet<int> handled = new HashSet<int>();
                List<SandboxEditor.Entry> newList = new List<SandboxEditor.Entry>(list.Count + data.Entries.Count);
                List<SandboxEditor.Entry> needLive = new List<SandboxEditor.Entry>();

                for (int i = 0; i < list.Count; i++)
                {
                    SandboxEditor.Entry old = list[i];
                    if (old == null)
                    {
                        continue;
                    }
                    if (mergeOnly && old.Team != forcedRemoteSide)
                    {
                        // A client owns only one side; every other side (the host's
                        // and other clients') must stay untouched.
                        newList.Add(old);
                        continue;
                    }
                    if (old.Team == localSide && !takeLocalIncoming)
                    {
                        newList.Add(old);
                        continue;
                    }
                    EntryData incoming = null;
                    for (int j = 0; j < data.Entries.Count; j++)
                    {
                        EntryData candidate = data.Entries[j];
                        if (candidate.Id == old.Id && IncomingTeam(candidate.Team))
                        {
                            incoming = candidate;
                            break;
                        }
                    }
                    if (incoming == null)
                    {
                        if (mergeOnly && old.Team == forcedRemoteSide)
                        {
                            // Several clients can share a side. Joining with an empty
                            // editor must not erase units another client already placed.
                            newList.Add(old);
                            continue;
                        }                        GameAccess.Kill(Editor, old);
                        continue;
                    }
                    EntryData oldData = EntryData.From(old);
                    bool dirty = incoming.SpawnDirty(oldData);
                    incoming.ApplyTo(old);
                    newList.Add(old);
                    handled.Add(old.Id);
                    if (dirty)
                    {
                        if (old.Inside)
                        {
                            GameAccess.Kill(Editor, old);
                        }
                        else
                        {
                            needLive.Add(old);
                        }
                    }
                }

                for (int i = 0; i < data.Entries.Count; i++)
                {
                    EntryData incoming = data.Entries[i];
                    if (handled.Contains(incoming.Id))
                    {
                        continue;
                    }
                    if (!IncomingTeam(incoming.Team))
                    {
                        continue;
                    }
                    SandboxEditor.Entry entry = new SandboxEditor.Entry();
                    incoming.ApplyTo(entry);
                    newList.Add(entry);
                    handled.Add(entry.Id);
                    if (entry.Inside)
                    {
                        GameAccess.Kill(Editor, entry);
                    }
                    else
                    {
                        needLive.Add(entry);
                    }
                }

                newList.Sort((a, b) =>
                {
                    int team = a.Team.CompareTo(b.Team);
                    return team != 0 ? team : a.Id.CompareTo(b.Id);
                });
                list.Clear();
                list.AddRange(newList);

                List<SandboxEditor.Entry> selected = GameAccess.Selected(Editor);
                if (selected != null)
                {
                    selected.RemoveAll(e => e == null || !newList.Contains(e));
                }

                if (!IsHost)
                {
                    RememberEditorSettings();
                    Editor.MissionName = data.MissionName ?? "";
                    Editor.Briefing = data.Briefing ?? "";
                    Editor.Objective = data.Objective ?? "";
                    Editor.Win = (SandboxEditor.WinRule)data.Win;
                    Editor.PlayerId = data.PlayerId;
                }
                ApplyRemoteRoster(data.Roster0, data.Roster1, localSide, forcedRemoteSide, acceptAllRemote, takeLocalIncoming);
                GameAccess.SetNextIds(Editor, data.NextId, data.NextGroup);

                if (GameAccess.Editing(Editor))
                {
                    for (int i = 0; i < needLive.Count; i++)
                    {
                        GameAccess.Live(Editor, needLive[i], false);
                    }
                }
                ApplyModeWin();
            }
            finally
            {
                applyingRemote = false;
            }
        }

        // ---------------------------------------------------------------- fight start / stop

        internal bool HostMayStartFight()
        {
            if (!IsHost || Clients.Count == 0)
            {
                return true;
            }
            if (!AllClientsSceneReady())
            {
                Notice("Waiting for the other players to load the map.");
                return false;
            }
            return true;
        }

        internal bool ClientMayStartFight()
        {
            if (!IsClient)
            {
                return true;
            }
            if (!Connected)
            {
                return true;
            }
            if (applyingRemote)
            {
                return true;
            }
            Notice("Only the host starts the battle.");
            return false;
        }

        internal bool ClientMayGoBack()
        {
            if (!IsClient || !Connected)
            {
                return true;
            }
            if (applyingRemote)
            {
                return true;
            }
            Notice("Only the host ends the battle.");
            return false;
        }

        internal void OnHostFightStarted()
        {
            if (!IsHost)
            {
                return;
            }
            battleActive = true;
            clientBattleReady = false;
            replicasReady = false;
            PanelOpen = false;
            allowFightStart = false;
            MatchStartedAt = Time.time;
            testBattleAt = Time.unscaledTime;
            MatchWinner = -1;
            LastKillCount = 0;
            ApplyModeWin();
            HostReady = false;
            ClientReady = false;
            for (int i = 0; i < Clients.Count; i++)
            {
                Clients[i].BattleReady = false;
                Clients[i].Ready = false;
            }
            NextReadyCheckAt = 0f;
            if (Clients.Count > 0)
            {
                SendReadyState();
                BroadcastPlayerList();
            }
            if (ModeChoice == SessionGameMode.CapturePoints)
            {
                if (CapturePoints != null) CapturePoints.Begin(true);
            }
            else if (CapturePoints != null)
            {
                CapturePoints.Stop();
            }
            ApplyShotHook();
            ScheduleAutoPossess(1.2f);
            AssignStartingUnits();
            if (Clients.Count > 0 && AllClientsSceneReady())
            {
                SendFightStartedNow(false);
            }
            else if (Clients.Count > 0)
            {
                Plugin.Info("Fight started before all client scenes were ready; waiting for SceneReady");
            }
            SetStatus(Clients.Count > 0 ? "Fight started. Synchronizing..." : "Fight started.");
            Notice("The fight is on.");
        }

        private void AssignStartingUnits()
        {
            if (!IsHost || Director == null)
            {
                return;
            }
            try
            {
                EnsureBrainIds();
                CombatBrain hostPick = Plugin.AutoPossess
                    ? Director.Possessed ?? ChooseTeamUnit(LocalSide)
                    : null;
                if (hostPick != null)
                {
                    Director.Possess(hostPick);
                    HostPossessedId = GetBrainId(hostPick);
                    hostPossessDirty = true;
                    Plugin.Info("Assigned host unit " + HostPossessedId);
                }
                if (Clients.Count > 0)
                {
                    HashSet<CombatBrain> taken = new HashSet<CombatBrain>();
                    if (hostPick != null) taken.Add(hostPick);
                    for (int i = 0; i < Clients.Count; i++)
                    {
                        ClientSession c = Clients[i];
                        if (c == null || !c.AutoPossess) continue;
                        CombatBrain clientPick = ChooseTeamUnit(c.Side, taken);
                        if (clientPick != null)
                        {
                            int id = GetBrainId(clientPick);
                            if (id > 0)
                            {
                                c.ControlledBrain = clientPick;
                                c.ControlledId = id;
                                c.LastUnitId = id;
                                c.LastRosterIndex = clientPick.RosterIndex;
                                c.LastSide = clientPick.Team;
                                taken.Add(clientPick);
                                clientPick.PlayerControlled = true;
                                clientPick.Input = NeutralInput(clientPick);
                                Plugin.Info("Assigned client unit " + id + " to " + c.Name);
                            }
                        }
                    }
                    SyncPrimaryClient();
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("AssignStartingUnits failed: " + ex.Message);
            }
        }

        private static CombatBrain ChooseTeamUnit(int team, CombatBrain taken = null)
        {
            return ChooseTeamUnit(team, taken != null ? new HashSet<CombatBrain> { taken } : null);
        }

        private static CombatBrain ChooseTeamUnit(int team, HashSet<CombatBrain> taken)
        {
            for (int i = 0; i < CombatBrain.All.Count; i++)
            {
                CombatBrain b = CombatBrain.All[i];
                if (b && (taken == null || !taken.Contains(b)) && b.Team == team && b.Alive && b.Body != null && b.Body.Body != null)
                {
                    if (b.Captive == CombatBrain.Captivity.None)
                    {
                        return b;
                    }
                }
            }
            return null;
        }

        private void TryPossessAssignedUnit()
        {
            if (!IsClient || !Plugin.AutoPossess || ManualRelease || !replicasReady ||
                AssignedClientUnitId <= 0 || Director == null || Director.Possessed != null)
            {
                return;
            }
            CombatBrain brain;
            if (!BrainsById.TryGetValue(AssignedClientUnitId, out brain) || !brain || !brain.Alive)
            {
                return;
            }
            if (TakeLocalSoldier(brain))
            {
                Plugin.Info("Client took assigned unit " + AssignedClientUnitId);
            }
        }

        internal void OnHostBackToSetup()
        {
            if (!IsHost)
            {
                return;
            }
            battleActive = false;
            clientBattleReady = false;
            replicasReady = false;
            MatchWinner = -1;
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] == null) continue;
                Clients[i].BattleReady = false;
                Clients[i].Ready = false;
                Clients[i].ControlledBrain = null;
                Clients[i].ControlledId = -1;
                Clients[i].ResetInput();
            }
            SyncPrimaryClient();
            ResetReadiness(true);
            if (CapturePoints != null) CapturePoints.Stop();
            if (hostPossessDirty || HostPossessedId >= 0)
            {
                HostPossessedId = -1;
                hostPossessDirty = true;
            }
            if (Connected)
            {
                Send(MsgType.BackToSetup, w => { });
                ForceScenarioAt = Time.unscaledTime + 0.6f;
            }
            RemoveShotHook();
            if (Director != null) Director.Kills.Clear();
            LastKillCount = 0;
            if (Connected)
            {
                ClearRoundOrdnance();
            }
            ClearBattleMaps();
            PanelOpen = true;
            SetStatus("Back in the sandbox.");
        }

        internal void SendFightStartedNow(bool midBattle)
        {
            if (Clients.Count == 0)
            {
                return;
            }
            ScenarioData data = BuildScenario();
            byte[] content = SerializeScenarioContent(data);
            ScenarioRevision++;
            int rev = ScenarioRevision;
            int max = Director != null ? Director.MaxSoldiers : 36;
            announcedFightRevision = rev;
            lastFightContent = content;
            lastFightMax = max;
            lastFightHostSide = LocalSide;
            lastFightMode = (int)ModeChoice;
            nextFightResendAt = Time.unscaledTime + 5f;
            battleReadyDeadline = Time.unscaledTime + 5f;
            snapshotTimeoutLogged = false;
            for (int i = 0; i < Clients.Count; i++)
            {
                ClientSession c = Clients[i];
                if (c == null) continue;
                SendYourSide(c);
                c.BattleReady = false;
            }
            bool queued = Send(MsgType.FightStarted, w =>
            {
                w.Write(rev);
                w.Write(max);
                w.Write(LocalSide);
                w.Write((int)ModeChoice);
                w.Write(content.Length);
                w.Write(content);
            });
            PendingUnitDescs.Clear();
            PendingVehicleDescs.Clear();
            EnsureBrainIds(queueExisting: true);
            EnsureVehicleIds(queueExisting: true);
            SentUnitDescs.Clear();
            SentVehicleDescs.Clear();
            lastBroadcastHostPossess = -1;
            hostPossessDirty = true;
            clientBattleReady = false;
            NextSnapshotAt = 0f;
            Plugin.Info("FightStarted -> " + Clients.Count + " client(s) (" + data.Entries.Count +
                " entries, mid=" + midBattle + ", rev=" + rev + ", bytes=" + content.Length +
                ", queued=" + queued + ")");
        }

        private void ResendFightStarted(ClientSession to)
        {
            if (!IsHost || to == null || lastFightContent == null)
            {
                return;
            }
            bool sentFight = SendTo(to, MsgType.FightStarted, w =>
            {
                w.Write(announcedFightRevision);
                w.Write(lastFightMax);
                w.Write(lastFightHostSide);
                w.Write(lastFightMode);
                w.Write(lastFightContent.Length);
                w.Write(lastFightContent);
            });
            // The client may already have applied this revision, in which case
            // FightStarted is ignored. Resync asks it to acknowledge anyway.
            bool sentResync = SendTo(to, MsgType.Resync, w => { });
            Plugin.Info("Resent fight start revision " + announcedFightRevision +
                " to " + to.Name + " (fight=" + sentFight + ", resync=" + sentResync +
                ", bytes=" + lastFightContent.Length + ")");
        }

        internal void UpdateBattleSyncRetry()
        {
            if (!battleActive)
            {
                nextClientBattleReadyAt = 0f;
                nextFightResendAt = 0f;
                return;
            }
            if (IsClient)
            {
                if (replicasReady)
                {
                    nextClientBattleReadyAt = 0f;
                    return;
                }
                if (nextClientBattleReadyAt <= 0f)
                {
                    nextClientBattleReadyAt = Time.unscaledTime + 2f;
                    return;
                }
                if (Time.unscaledTime >= nextClientBattleReadyAt)
                {
                    nextClientBattleReadyAt = Time.unscaledTime + 2f;
                    Send(MsgType.BattleReady, w => w.Write(appliedFightRevision));
                    Plugin.Info("Retrying BattleReady revision " + appliedFightRevision);
                }
                return;
            }
            if (IsHost && Clients.Count > 0 && !AllClientsBattleReady())
            {
                if (nextFightResendAt <= 0f)
                {
                    nextFightResendAt = Time.unscaledTime + 5f;
                    return;
                }
                if (Time.unscaledTime < nextFightResendAt)
                {
                    return;
                }
                nextFightResendAt = Time.unscaledTime + 5f;
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession c = Clients[i];
                    if (c != null && !c.BattleReady && c.SceneReady)
                    {
                        ResendFightStarted(c);
                    }
                }
            }
            else
            {
                nextFightResendAt = 0f;
            }
        }

        internal void UpdateSceneSyncRetry()
        {
            if (!IsHost || !Connected || Clients.Count == 0 ||
                Editor == null || !IsBattleMap(CurrentScene))
            {
                nextSceneResendAt = 0f;
                return;
            }
            bool waiting = false;
            for (int i = 0; i < Clients.Count; i++)
            {
                ClientSession c = Clients[i];
                if (c != null && !c.SceneReady)
                {
                    waiting = true;
                    break;
                }
            }
            if (!waiting)
            {
                nextSceneResendAt = 0f;
                return;
            }
            if (nextSceneResendAt <= 0f)
            {
                nextSceneResendAt = Time.unscaledTime + 3f;
                return;
            }
            if (Time.unscaledTime < nextSceneResendAt)
            {
                return;
            }
            nextSceneResendAt = Time.unscaledTime + 3f;
            for (int i = 0; i < Clients.Count; i++)
            {
                ClientSession c = Clients[i];
                if (c == null || c.SceneReady)
                {
                    continue;
                }
                try
                {
                    Plugin.Warn("Client " + c.Name +
                        " is not scene-ready; resending StartBattle");
                    SendStartBattle(c);
                }
                catch (Exception ex)
                {
                    Plugin.Error("Resend StartBattle for " + c.Name + " failed: " + ex);
                }
            }
        }

        private void HandleResync()
        {
            Plugin.Info("Resync received: client battleActive=" + battleActive +
                " applied=" + appliedFightRevision);
            if (!IsClient || !battleActive)
            {
                return;
            }
            bool sent = Send(MsgType.BattleReady, w => w.Write(appliedFightRevision));
            Plugin.Info("Resync: sent BattleReady revision " + appliedFightRevision +
                " result=" + sent);
        }

        private void HandleFightStarted(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            int rev = r.ReadInt32();
            int max = r.ReadInt32();
            int hostSide = r.ReadInt32();
            int mode = r.ReadInt32();
            int length = r.ReadInt32();
            byte[] content = r.ReadBytes(length);
            Plugin.Info("HandleFightStarted rev=" + rev + " max=" + max + " len=" + length +
                " received=" + content.Length + " battleActive=" + battleActive +
                " applied=" + appliedFightRevision + " editor=" + (Editor != null));
            ModeChoice = (SessionGameMode)mode;
            if (Editor == null)
            {
                hasPendingFight = true;
                pendingFightScenario = content;
                pendingFightRevision = rev;
                pendingFightMax = max;
                pendingFightHostSide = hostSide;
                pendingFightMode = mode;
                Plugin.Info("FightStarted buffered until the sandbox is ready");
                return;
            }
            ApplyFightStarted(content, rev, max, hostSide, mode);
        }

        internal void ProcessPendingFightIfAny()
        {
            if (!hasPendingFight || Editor == null)
            {
                return;
            }
            hasPendingFight = false;
            byte[] content = pendingFightScenario;
            int rev = pendingFightRevision;
            int max = pendingFightMax;
            int side = pendingFightHostSide;
            int mode = pendingFightMode;
            pendingFightScenario = null;
            Plugin.Info("Applying buffered FightStarted");
            ApplyFightStarted(content, rev, max, side, mode);
        }

        private void ApplyFightStarted(byte[] content, int rev, int max, int hostSide, int mode)
        {
            ModeChoice = (SessionGameMode)mode;
            ScenarioData data;
            using (MemoryStream ms = new MemoryStream(content))
            using (BinaryReader cr = new BinaryReader(ms, Encoding.UTF8))
            {
                data = ScenarioData.Read(cr, rev);
            }
            if (GameAccess.Editing(Editor))
            {
                ApplyScenarioData(data, true, -1);
                byte[] canonical = SerializeScenarioContent(BuildScenario());
                LocalScenarioHash = Hash64(canonical);
                LastLocalScenarioBytes = canonical;
            }
            RemoteSide = Mathf.Clamp(hostSide, 0, 1);
            if (Director != null)
            {
                Director.MaxSoldiers = Mathf.Max(Director.MaxSoldiers, max);
            }
            if (battleActive && rev <= appliedFightRevision)
            {
                return;
            }
            appliedFightRevision = rev;
            StartClientBattle(rev);
        }

        internal void ForceLoadMap()
        {
            if (!IsClient || !Connected)
            {
                return;
            }
            string map = string.IsNullOrEmpty(SelectedMap) ? "CombatZone" : SelectedMap;
            loading = false;
            loadingAt = 0f;
            SetStatus("Loading " + MapName(map) + "...");
            Plugin.Info("Client force-loading map " + map);
            LoadingScreen.Load(map, true);
        }

        private void StartClientBattle(int revision)
        {
            if (Editor == null)
            {
                return;
            }
            battleActive = true;
            replicasReady = false;
            clientBattleReady = false;
            nextClientBattleReadyAt = Time.unscaledTime + 2f;
            // A new host session can have a lower unscaled time; stale values
            // would silently drop every incoming snapshot.
            lastSnapshotTime = 0f;
            // Starting a battle removes the local objects; that is not a death.
            // Without this reset the deploy panel opens and requests a spawn.
            hadLivingPossession = false;
            LocalDeployAvailable = false;
            deployPanelOpened = false;
            spawnPending = false;
            hostSpawnAt = -1f;
            clientSpawnAt = -1f;
            pendingDeployId = -1;
            DeployStatus = "";
            PanelOpen = false;
            MatchWinner = -1;
            LastKillCount = 0;
            if (Director != null)
            {
                Director.Kills.Clear();
            }
            hostSceneReady = true;
            HostReady = false;
            ClientReady = false;
            NextReadyCheckAt = 0f;
            if (CapturePoints != null)
            {
                if (ModeChoice == SessionGameMode.CapturePoints) CapturePoints.Begin(false);
                else CapturePoints.Stop();
            }
            HostPossessedId = -1;
            AssignedClientUnitId = -1;
            confirmedClientUnitId = -1;
            lastChosenSoldierId = -1;
            lastBroadcastHostPossess = -1;
            AutoPossessDone = false;
            ManualRelease = false;
            if (GameAccess.Editing(Editor))
            {
                applyingRemote = true;
                try
                {
                    Editor.StartFight();
                }
                catch (Exception ex)
                {
                    Plugin.Error("Client StartFight failed: " + ex);
                }
                finally
                {
                    applyingRemote = false;
                }
            }
            RebuildClientBattleObjects();
            if (Director != null)
            {
                Director.ShowStart();
            }
            if (Editor != null)
            {
                GameAccess.HideEditorCanvas(Editor);
                Editor.enabled = false;
            }
            Send(MsgType.BattleReady, w => w.Write(revision));
            ScheduleAutoPossess(2.5f);
            SetStatus("Battle started. Waiting for the host's state...");
            Notice("The fight is on.");
            Plugin.Info("Client battle started; local objects removed, waiting for replicas");
        }

        private void RebuildClientBattleObjects()
        {
            try
            {
                List<SandboxEditor.Entry> entries = GameAccess.Entries(Editor);
                CombatBrain[] oldBrains = CombatBrain.All.ToArray();
                foreach (CombatBrain brain in oldBrains)
                {
                    if (!brain)
                    {
                        continue;
                    }
                    if (brain.Body && Director != null && Director.Host != null)
                    {
                        Director.Host.Unregister(brain.Body);
                    }
                    if (entries != null)
                    {
                        for (int e = 0; e < entries.Count; e++)
                        {
                            if (entries[e] != null && entries[e].Brain == brain)
                            {
                                entries[e].Brain = null;
                            }
                        }
                    }
                    brain.gameObject.SetActive(false);
                    Object.Destroy(brain.gameObject);
                }
                CombatBrain.All.Clear();

                Vehicle[] cars = Vehicle.All.ToArray();
                for (int i = 0; i < cars.Length; i++)
                {
                    Vehicle car = cars[i];
                    if (!car)
                    {
                        continue;
                    }
                    if (entries != null)
                    {
                        for (int e = 0; e < entries.Count; e++)
                        {
                            if (entries[e] != null && entries[e].Car == car)
                            {
                                entries[e].Car = null;
                            }
                        }
                    }
                    car.gameObject.SetActive(false);
                    Object.Destroy(car.gameObject);
                }
                Vehicle.All.Clear();
                BrainsById.Clear();
                IdsByBrain.Clear();
                VehiclesById.Clear();
                IdsByVehicle.Clear();
                Replicas.Clear();
                SentUnitDescs.Clear();
                SentVehicleDescs.Clear();
                PendingUnitDescs.Clear();
                PendingVehicleDescs.Clear();
                ClientControlledBrain = null;
                ClientControlledId = -1;
                LocalPossessedId = -1;
                Plugin.Info("Client cleared local battle objects");
            }
            catch (Exception ex)
            {
                Plugin.Error("RebuildClientBattleObjects failed: " + ex);
            }
        }

        private void HandleBackToSetup(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            hasPendingFight = false;
            pendingFightScenario = null;
            if (Editor != null)
            {
                Editor.enabled = true;
                GameAccess.ShowEditorCanvas(Editor);
            }
            if (Editor != null && battleActive)
            {
                suppressNetwork = true;
                applyingRemote = true;
                try
                {
                    Editor.BackToSetup();
                }
                catch (Exception ex)
                {
                    Plugin.Error("Client BackToSetup failed: " + ex);
                }
                finally
                {
                    applyingRemote = false;
                    suppressNetwork = false;
                }
            }
            battleActive = false;
            replicasReady = false;
            clientBattleReady = false;
            LocalPossessedId = -1;
            HostPossessedId = -1;
            ResetReadiness(false);
            if (CapturePoints != null) CapturePoints.Stop();
            ClearRoundOrdnance();
            ClearBattleMaps();
            PanelOpen = true;
            SetStatus("Back in the sandbox. You can edit again.");
            Notice("Back to the setup.");
            ForceScenarioAt = Time.unscaledTime + 0.5f;
        }

        private void ClearRoundOrdnance()
        {
            if (!Editor)
            {
                return;
            }

            // Native sandbox leaves these alive while it pauses time in setup.
            UnityEngine.SceneManagement.Scene scene = Editor.gameObject.scene;
            int removed = ClearRoundObjects<FireMissions>(scene) + ClearRoundObjects<HandGrenade>(scene) +
                ClearRoundObjects<Grenade>(scene) + ClearRoundObjects<Rocket>(scene) + ClearRoundObjects<Vog>(scene) +
                ClearRoundObjects<SmokeScreen>(scene) + ClearRoundObjects<AirDrone>(scene);
            if (removed > 0)
            {
                Plugin.Info("Cleared " + removed + " live combat objects from the previous round.");
            }
        }

        private static int ClearRoundObjects<T>(UnityEngine.SceneManagement.Scene scene) where T : MonoBehaviour
        {
            int removed = 0;
            foreach (T item in Object.FindObjectsByType<T>(FindObjectsSortMode.None))
            {
                if (item && item.gameObject.scene.Equals(scene))
                {
                    item.gameObject.SetActive(false);
                    Object.Destroy(item.gameObject);
                    removed++;
                }
            }
            return removed;
        }

        // ---------------------------------------------------------------- possession

        internal bool CanPossess(CombatBrain brain, out string reason)
        {
            reason = null;
            if (!battleActive || !Connected)
            {
                return true;
            }
            if (brain == null)
            {
                return true;
            }
            if (IsClient)
            {
                if (!replicasReady)
                {
                    reason = "the battle is still synchronizing";
                    return false;
                }
                if (!Cooperative && brain.Team != LocalSide)
                {
                    reason = "you command " + SideName(LocalSide) + " only";
                    return false;
                }
                int id = GetBrainId(brain);
                if (id > 0 && id == HostPossessedId)
                {
                    reason = "the host is controlling that soldier";
                    return false;
                }
            }
            else if (IsHost)
            {
                if (!Cooperative && brain.Team != LocalSide)
                {
                    reason = "you command " + SideName(LocalSide) + " only";
                    return false;
                }
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession c = Clients[i];
                    if (c != null && c.ControlledBrain == brain)
                    {
                        reason = c.Name + " is controlling that soldier";
                        return false;
                    }
                }
            }
            return true;
        }

        internal bool IsControlledByClient(CombatBrain brain)
        {
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] != null && Clients[i].ControlledBrain == brain)
                {
                    return true;
                }
            }
            return false;
        }

        internal void OnPossessed(CombatBrain brain)
        {
            if (!Connected || !battleActive || brain == null)
            {
                return;
            }
            int id = GetBrainId(brain);
            lastChosenSoldierId = id;
            if (Cooperative && LocalSide != brain.Team)
            {
                LocalSide = brain.Team;
                SendRoomRules();
                BroadcastPlayerList();
            }
            if (IsClient)
            {
                if (LocalPossessedId != id && Replicas.TryGetValue(LocalPossessedId, out ReplicaUnit previous))
                {
                    previous.SetLocalControl(false);
                }
                LocalPossessedId = id;
                confirmedClientUnitId = -1;
                if (id > 0)
                {
                    Send(MsgType.ClientPossess, w =>
                    {
                        w.Write(id);
                        w.Write(LocalSide);
                    });
                    Plugin.Info("Client requested possession of net id " + id + " (" + brain.name + ")");
                }
                else
                {
                    Plugin.Warn("Possessed a brain without net id yet");
                }
            }
            else if (IsHost)
            {
                HostPossessedId = id;
                hostPossessDirty = true;
                lastLocalUnitDesc = GameAccess.DescribeBrain(brain);
                Plugin.Info("Host possessed net id " + id + " (" + brain.name + ")");
            }
        }

        internal void OnReleased()
        {
            if (!Connected || !battleActive)
            {
                return;
            }
            if (suppressNetwork)
            {
                return;
            }
            if (IsClient)
            {
                if (LocalPossessedId > 0)
                {
                    ReplicaUnit replica;
                    if (Replicas.TryGetValue(LocalPossessedId, out replica) && replica != null)
                    {
                        replica.SetLocalControl(false);
                    }
                    Send(MsgType.ClientRelease, w => w.Write(LocalPossessedId));
                    Plugin.Info("Client released net id " + LocalPossessedId);
                }
                LocalPossessedId = -1;
                confirmedClientUnitId = -1;
            }
            else if (IsHost)
            {
                if (HostPossessedId > 0 || hostPossessDirty)
                {
                    HostPossessedId = -1;
                    hostPossessDirty = true;
                    Send(MsgType.HostRelease, w => { });
                    Plugin.Info("Host released possession");
                }
            }
        }

        private void HandleClientPossess(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            int id = r.ReadInt32();
            int side = r.ReadInt32();
            CombatBrain brain;
            if (!BrainsById.TryGetValue(id, out brain) || !brain)
            {
                SendTo(from, MsgType.PossessDenied, w => Wire.WriteString(w, "that soldier does not exist"));
                return;
            }
            if (!brain.Alive)
            {
                SendTo(from, MsgType.PossessDenied, w => Wire.WriteString(w, "that soldier is dead"));
                return;
            }
            if (!Cooperative && brain.Team != Mathf.Clamp(from.Side, 0, 1))
            {
                SendTo(from, MsgType.PossessDenied, w => Wire.WriteString(w, "not your side"));
                return;
            }
            if (brain == Director?.Possessed)
            {
                SendTo(from, MsgType.PossessDenied, w => Wire.WriteString(w, "the host is controlling that soldier"));
                return;
            }
            for (int i = 0; i < Clients.Count; i++)
            {
                ClientSession other = Clients[i];
                if (other != null && other != from && other.ControlledBrain == brain)
                {
                    SendTo(from, MsgType.PossessDenied, w => Wire.WriteString(w, other.Name + " is controlling that soldier"));
                    return;
                }
            }
            if (from.ControlledBrain && from.ControlledBrain != brain)
            {
                ReleaseClientBrain(from);
            }
            from.ControlledBrain = brain;
            from.ControlledId = id;
            from.LastUnitId = id;
            from.LastUnitDesc = GameAccess.DescribeBrain(brain);
            from.LastRosterIndex = brain.RosterIndex;
            from.LastSide = brain.Team;
            brain.PlayerControlled = true;
            brain.Input = NeutralInput(brain);
            from.ResetInput();
            SendTo(from, MsgType.ClientPossessConfirmed, w => w.Write(id));
            Plugin.Info("Client " + from.Name + " now controls net id " + id + " (" + brain.name + ", side " + side + ")");
            Notice(from.Name + " controls " + brain.name);
        }

        private void HandleClientRelease(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            int id = r.ReadInt32();
            if (from.ControlledBrain && (from.ControlledId == id || id <= 0))
            {
                ReleaseClientBrain(from);
            }
        }

        internal void ReleaseClientBrain(ClientSession session)
        {
            if (session == null) return;
            if (session.ControlledBrain)
            {
                session.ControlledBrain.PlayerControlled = false;
                session.ControlledBrain.Input = NeutralInput(session.ControlledBrain);
                try { session.ControlledBrain.LeftAtWheel(); } catch { }
                Plugin.Info("Released client brain for " + session.Name);
            }
            session.ControlledBrain = null;
            session.ControlledId = -1;
            session.ResetInput();
        }

        internal static PlayerInput NeutralInput(CombatBrain brain)
        {
            Transform chest = brain != null && brain.Body != null && brain.Body.Body != null && brain.Body.Body.Chest != null
                ? brain.Body.Body.Chest.transform : null;
            return new PlayerInput
            {
                AimPoint = chest != null ? chest.position + chest.forward * 20f : Vector3.zero,
                Brake = true,
                UseAt = -10f, SeatAt = -10f, BandageAt = -10f, InjectAt = -10f, MedicAt = -10f, RestAt = -10f
            };
        }

        internal void ReleaseClientBrain()
        {
            for (int i = 0; i < Clients.Count; i++)
            {
                ReleaseClientBrain(Clients[i]);
            }
            EndRemoteDrone();
        }

        private void ResetClientInput(ClientSession session)
        {
            session?.ResetInput();
        }

        private void PossessNextForLocalPlayer() => PossessNextForLocalPlayer(Cooperative ? -1 : LocalSide);

        private void PossessNextForLocalPlayer(int requiredSide)
        {
            if (!battleActive || Director == null)
            {
                Notice("Start a battle first.");
                return;
            }
            if (IsClient && !replicasReady)
            {
                Notice("The battle is still synchronizing.");
                return;
            }
            CombatBrain current = Director.Possessed;
            int currentId = current != null ? GetBrainId(current) : -1;
            if (currentId <= 0) currentId = lastChosenSoldierId;
            CombatBrain first = null;
            CombatBrain next = null;
            int firstId = int.MaxValue;
            int nextId = int.MaxValue;
            foreach (CombatBrain brain in CombatBrain.All)
            {
                if (!brain || brain == current || (requiredSide >= 0 && brain.Team != requiredSide) || !brain.Alive ||
                    brain.Captive != CombatBrain.Captivity.None || !brain.Body || !brain.Body.Body ||
                    !CanPossess(brain, out _)) continue;

                int id = GetBrainId(brain);
                if (id <= 0) continue;
                if (id < firstId)
                {
                    first = brain;
                    firstId = id;
                }
                if (id > currentId && id < nextId)
                {
                    next = brain;
                    nextId = id;
                }
            }
            CombatBrain pick = next ?? first;
            if (pick == null)
            {
                Notice("No free soldiers of your side.");
                return;
            }
            if (TakeLocalSoldier(pick))
                Notice("Controlling: " + pick.name + " (" + SideName(pick.Team) + ")");
        }

        private int lastChosenSoldierId = -1;

        private bool TakeLocalSoldier(CombatBrain brain)
        {
            if (Director == null || !brain || Director.Possessed == brain) return false;
            if (IsClient && localDrone != null) SetLocalDrone(null);
            Director.Possess(brain);
            if (Director.Possessed != brain) return false;
            PanelOpen = false;
            ResetPossessionView(brain);
            AutoPossessScheduled = false;
            AutoPossessDone = true;
            OnPossessed(brain);
            lastPolledPossessed = brain;
            return true;
        }

        internal void ReleaseLocalPossession(bool manual)
        {
            if (Director == null || Director.Possessed == null) return;
            if (manual)
            {
                AutoPossessScheduled = false;
                AutoPossessDone = true;
                hadLivingPossession = false;
            }
            ManualRelease = manual;
            if (IsClient && localDrone != null) SetLocalDrone(null);
            suppressNextRelease = !manual;
            Director.Release();
            ManualRelease = false;
        }

        private void HandleHostPossess(BinaryReader r)
        {
            HostPossessedId = r.ReadInt32();
            Plugin.VerboseInfo("Host possessed net id " + HostPossessedId);
            if (IsClient && LocalPossessedId == HostPossessedId && LocalPossessedId > 0)
            {
                ReleaseLocalPossession(true);
                Notice("The host took that soldier.");
            }
        }

        private void HandleHostRelease(BinaryReader r)
        {
            HostPossessedId = -1;
        }

        // ---------------------------------------------------------------- battle tick / input

        private void UpdateBattleNet()
        {
            if (!Connected)
            {
                return;
            }
            if (IsHost)
            {
                if (!CanSendLocalControls && Director != null && Director.Possessed)
                {
                    Director.Possessed.Input = NeutralInput(Director.Possessed);
                    Director.Possessed.TriggerPulled = -10f;
                }
                for (int i = 0; i < Clients.Count; i++)
                {
                    ApplyClientInput(Clients[i]);
                }
                UpdateRemoteDrone();
            }
            else if (IsClient)
            {
                UpdateClientDrone();
                SendClientInput();
            }
        }

        private void CaptureBattleSnapshot()
        {
            if (!IsHost || Clients.Count == 0 || !battleActive) return;
            if (!AllClientsBattleReady())
            {
                if (Time.unscaledTime < battleReadyDeadline) return;
                if (!snapshotTimeoutLogged)
                {
                    snapshotTimeoutLogged = true;
                    Plugin.Warn("Starting snapshots before all clients acknowledged BattleReady");
                }
            }
            float now = Time.unscaledTime;
            if (now < NextSnapshotAt) return;
            float interval = 1f / Mathf.Clamp(Plugin.SnapshotHz, 5, 30);
            // Called once from LateUpdate, so there is at most one snapshot per
            // frame and no catch-up loop. After a frame hitch the deadline is
            // now + interval/2 instead of NextSnapshotAt + interval, which would
            // otherwise queue a burst of back-to-back snapshots until the host
            // caught up with the missed ticks.
            NextSnapshotAt = Mathf.Max(NextSnapshotAt + interval, now + interval * 0.5f);
            SendDescriptorsAndSnapshot();
        }

        private void UpdateAutoPossession()
        {
            if (!battleActive)
            {
                hadLivingPossession = false;
                ClearDeployAvailability();
                return;
            }
            if (Director != null)
            {
                CombatBrain possessed = Director.Possessed;
                if (possessed != null && possessed.Alive)
                {
                    hadLivingPossession = true;
                    lastLocalRosterIndex = possessed.RosterIndex;
                    lastLocalSide = possessed.Team;
                    if (LocalDeployAvailable)
                    {
                        ClearDeployAvailability();
                    }
                }
                else if (hadLivingPossession && !DeathScreenActive())
                {
                    hadLivingPossession = false;
                    if (Plugin.DeployOnDeath)
                    {
                        AutoPossessScheduled = false;
                        if (!LocalDeployAvailable)
                        {
                            LocalDeployAvailable = true;
                            localDeathAt = Time.unscaledTime;
                            deployPanelOpened = false;
                            spawnPending = false;
                            hostSpawnAt = -1f;
                            clientSpawnAt = -1f;
                            pendingDeployId = -1;
                            DeployStatus = "Press SPAWN. Host delay: "
                                + Mathf.RoundToInt(RespawnDelay) + " s.";
                            Plugin.Info("Local soldier dead; respawn available.");
                        }
                    }
                    else if (Plugin.AutoPossess && !ManualRelease && !AutoPossessScheduled)
                    {
                        Plugin.Info("Local soldier is down; scheduling auto-possession.");
                        ScheduleAutoPossess(1.2f);
                    }
                }
            }
            if (!AutoPossessScheduled)
            {
                return;
            }
            if (Time.unscaledTime > AutoPossessDeadline)
            {
                AutoPossessScheduled = false;
                return;
            }
            if (!AutoPossessDone && Time.unscaledTime >= NextAutoPossessAt)
            {
                bool enabled = Plugin.AutoPossess;
                if (!enabled)
                {
                    AutoPossessScheduled = false;
                    return;
                }
                if (IsClient && !replicasReady)
                {
                    NextAutoPossessAt = Time.unscaledTime + 0.5f;
                    return;
                }
                if (TryAutoPossess())
                {
                    AutoPossessDone = true;
                    AutoPossessScheduled = false;
                }
                else
                {
                    NextAutoPossessAt = Time.unscaledTime + 1f;
                }
            }
        }

        private bool DeathScreenActive()
        {
            DeathScreen screen = DeathScreen.Instance;
            return screen != null && screen.Playing && screen.Remaining > 0f;
        }

        private const float GiveUpHoldSeconds = 1.5f;
        private const float GiveUpRetrySeconds = 0.6f;

        private void UpdateGiveUp()
        {
            // The stock prompt does not know about the mod panel, so keep
            // processing the held key while it is open. Only chat typing must
            // not trigger a give-up request.
            if (!IsClient || !battleActive || (uiChatInput != null && uiChatInput.isFocused))
            {
                giveUpHeld = 0f;
                giveUpRetryAt = 0f;
                giveUpAttempts = 0;
                return;
            }
            CombatBrain possessed = Director != null ? Director.Possessed : null;
            bool canGiveUp = possessed != null && possessed.Alive && Mortal(possessed) &&
                GameMenu.Current == GameMenu.State.Playing &&
                !TreatmentScreen.Active && !DroneView.Busy;
            if (!canGiveUp)
            {
                giveUpHeld = 0f;
                giveUpRetryAt = 0f;
                giveUpAttempts = 0;
                return;
            }
            if (Keys.Held(Keys.Act.Jump))
            {
                giveUpHeld += Time.unscaledDeltaTime;
                // The client replica does not simulate SupportStrength, so its
                // Mortal() verdict can differ from the host's. Keep asking
                // until the authoritative soldier actually dies instead of
                // sending one request that the host may reject.
                if (giveUpHeld >= GiveUpHoldSeconds && Time.unscaledTime >= giveUpRetryAt)
                {
                    giveUpRetryAt = Time.unscaledTime + GiveUpRetrySeconds;
                    int id = LocalPossessedId;
                    Send(MsgType.GiveUp, w => w.Write(id));
                    giveUpAttempts++;
                    if (giveUpAttempts == 1)
                    {
                        Notice("Give up requested...");
                        Plugin.Info("GiveUp sent: net id " + id + " after " +
                            giveUpHeld.ToString("0.0") + " s");
                    }
                    else
                    {
                        Plugin.VerboseInfo("GiveUp retry " + giveUpAttempts + ": net id " + id);
                    }
                }
            }
            else
            {
                giveUpHeld = Mathf.Max(0f, giveUpHeld - Time.unscaledDeltaTime * 1.5f);
                if (giveUpHeld <= 0f)
                {
                    giveUpRetryAt = 0f;
                    giveUpAttempts = 0;
                }
            }
        }

        // Matches the stock GiveUpPrompt: only a soldier who is actually
        // downed and unable to keep fighting can be finished off.
        private static bool Mortal(CombatBrain brain)
        {
            if (brain == null)
            {
                return false;
            }
            ArenaTarget body = brain.Body;
            if (body == null)
            {
                return false;
            }
            ActiveRagdollPhase phase = body.Phase;
            if (phase != ActiveRagdollPhase.OnGround &&
                phase != ActiveRagdollPhase.Falling &&
                phase != ActiveRagdollPhase.Collapsing)
            {
                return false;
            }
            if (brain.Severity < 0.6f &&
                body.Vitals.Consciousness >= 0.6f &&
                !body.Vitals.LegsParalyzed)
            {
                return body.SupportStrength < 0.42f;
            }
            return true;
        }

        private void HandleGiveUp(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null || !battleActive)
            {
                return;
            }
            int id = r.ReadInt32();
            Plugin.VerboseInfo("GiveUp from " + from.Name + ": id=" + id +
                " controlled=" + from.ControlledId + " last=" + from.LastUnitId);
            CombatBrain brain = null;
            if (id > 0)
            {
                BrainsById.TryGetValue(id, out brain);
                if (brain == null)
                {
                    if (id == from.ControlledId) brain = from.ControlledBrain;
                    if (brain == null)
                    {
                        Plugin.Warn("GiveUp rejected: unknown net id " + id + " from " + from.Name);
                        return;
                    }
                }
                if (id != from.ControlledId && id != from.LastUnitId)
                {
                    Plugin.Warn("GiveUp rejected: net id " + id + " does not belong to " + from.Name);
                    return;
                }
                for (int i = 0; i < Clients.Count; i++)
                {
                    ClientSession other = Clients[i];
                    if (other != null && other != from && other.ControlledId == id)
                    {
                        Plugin.Warn("GiveUp rejected: net id " + id + " is controlled by " + other.Name);
                        return;
                    }
                }
            }
            else
            {
                brain = from.ControlledBrain;
            }
            if (brain == null || brain.Body == null)
            {
                Plugin.VerboseInfo("GiveUp ignored: " + from.Name + " has no living owned unit");
                return;
            }
            if (!brain.Alive)
            {
                Plugin.VerboseInfo("GiveUp ignored: net " + GetBrainId(brain) + " is already dead");
                return;
            }
            // The requesting client only shows the stock give-up prompt when
            // its own replica looks downed. Replica bodies are frozen and do
            // not simulate SupportStrength, so the host's Mortal() test can
            // disagree (OnGround with support >= 0.42). The player owns this
            // soldier, so honour the explicit request and kill it here; the
            // snapshot then hides the prompt on the client.
            brain.Body.Vitals.Kill(DeathCause.BloodLoss);
            Plugin.Info("Give up: " + from.Name + " killed net " + GetBrainId(brain) +
                " (phase " + brain.Body.Phase + ", support " +
                brain.Body.SupportStrength.ToString("0.00") + ")");
        }

        private void ClearDeployAvailability()
        {
            LocalDeployAvailable = false;
            deployPanelOpened = false;
            spawnPending = false;
            hostSpawnAt = -1f;
            clientSpawnAt = -1f;
            pendingDeployId = -1;
            DeployStatus = "";
        }

        private void FinishDeploy()
        {
            ClearDeployAvailability();
            PanelOpen = false;
        }

        private void UpdateDeploy()
        {
            if (!battleActive)
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    if (Clients[i] != null) Clients[i].SpawnAt = -1f;
                }
                return;
            }
            if (LocalDeployAvailable && !deployPanelOpened &&
                Time.unscaledTime >= localDeathAt + 0.5f)
            {
                deployPanelOpened = true;
                PanelOpen = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                SetTab(1);
            }
            if (IsHost)
            {
                UpdateHostSpawns();
            }
            if (spawnPending && IsHost && hostSpawnAt > 0f)
            {
                float left = hostSpawnAt - Time.unscaledTime;
                DeployStatus = left > 0f
                    ? "Spawning in " + Mathf.CeilToInt(left) + " s..."
                    : "Spawning...";
            }
            if (spawnPending && !IsHost && clientSpawnAt > 0f)
            {
                float left = clientSpawnAt - Time.unscaledTime;
                DeployStatus = left > 0f
                    ? "Spawning in " + Mathf.CeilToInt(left) + " s..."
                    : "Spawning...";
            }
            if (pendingDeployId <= 0 || Time.unscaledTime < nextPendingDeployCheck)
            {
                return;
            }
            nextPendingDeployCheck = Time.unscaledTime + 0.2f;
            if (Time.unscaledTime > pendingDeployUntil)
            {
                pendingDeployId = -1;
                spawnPending = false;
                DeployStatus = "Spawn timed out. Press SPAWN to try again.";
                PanelOpen = true;
                SetTab(1);
                return;
            }
            if (Director == null)
            {
                return;
            }
            CombatBrain brain;
            if (!BrainsById.TryGetValue(pendingDeployId, out brain) || brain == null || !brain.Alive)
            {
                return;
            }
            Director.Possess(brain);
            if (Director.Possessed == brain)
            {
                int id = pendingDeployId;
                FinishDeploy();
                DeployStatus = "Spawned unit " + id + ".";
                Plugin.Info("Respawned and possessed net id " + id);
            }
        }

        private void UpdateHostSpawns()
        {
            if (hostSpawnAt > 0f && Time.unscaledTime >= hostSpawnAt)
            {
                hostSpawnAt = -1f;
                spawnPending = false;
                CombatBrain brain = SpawnRespawnUnit(
                    lastLocalSide >= 0 ? lastLocalSide : LocalSide,
                    lastLocalRosterIndex,
                    lastLocalUnitDesc,
                    BaseDeployPoint(lastLocalSide >= 0 ? lastLocalSide : LocalSide));
                if (brain == null)
                {
                    DeployStatus = "Spawn failed. Press SPAWN to try again.";
                    PanelOpen = true;
                    SetTab(1);
                }
                else
                {
                    EnsureBrainIds();
                    int id = GetBrainId(brain);
                    SendDescriptorsAndSnapshot();
                    Director.Possess(brain);
                    DeployStatus = "Spawned " + brain.name + ".";
                    SetStatus("Spawned " + brain.name + ".");
                    Plugin.Info("Host respawned as " + brain.name + " net " + id);
                    FinishDeploy();
                }
            }
            for (int i = 0; i < Clients.Count; i++)
            {
                ClientSession client = Clients[i];
                if (client == null || client.SpawnAt <= 0f ||
                    Time.unscaledTime < client.SpawnAt)
                {
                    continue;
                }
                client.SpawnAt = -1f;
                int team = client.LastSide >= 0 ? client.LastSide : client.Side;
                CombatBrain brain = SpawnRespawnUnit(
                    team, client.LastRosterIndex, client.LastUnitDesc,
                    BaseDeployPoint(team));
                if (brain == null)
                {
                    SendDeployResult(client, false, -1, "Spawn failed or soldier limit reached.");
                    continue;
                }
                EnsureBrainIds();
                int id = GetBrainId(brain);
                client.LastUnitId = id;
                client.LastSide = team;
                SendDescriptorsAndSnapshot();
                SendDeployResult(client, true, id, brain.name);
                Plugin.Info("Respawn: " + client.Name + " spawned " + brain.name + " net " + id);
            }
        }

        private Vector3 BaseDeployPoint(int team)
        {
            BattleDirector director = Director;
            return director != null ? director.BasePoint(team) : Vector3.zero;
        }

        private CombatBrain SpawnRespawnUnit(
            int team, int rosterIndex, UnitDesc desc, Vector3 point)
        {
            BattleDirector director = Director;
            if (director == null)
            {
                return null;
            }
            if (desc != null)
            {
                // The sandbox fight path does not fill RosterIndex, so use the
                // saved description to bring back the same soldier identity.
                CombatBrain described = director.Spawn(
                    team, point, (CombatBrain.Role)desc.Role);
                if (described != null)
                {
                    desc.Team = team;
                    GameAccess.RefreshBrainEquipment(described, desc);
                    Plugin.Info("Respawn from saved loadout -> " + described.name);
                    return described;
                }
            }
            TeamRoster roster = director.RosterOf(team);
            if (roster != null && roster.Units != null && roster.Units.Count > 0)
            {
                int index = rosterIndex >= 0 && rosterIndex < roster.Units.Count
                    ? rosterIndex : 0;
                CombatBrain brain = director.SpawnUnit(team, index, point);
                if (brain != null)
                {
                    // SpawnUnit does not assign the roster slot; without it the
                    // next respawn would fall back to slot 0 and a different soldier.
                    brain.RosterIndex = index;
                    Plugin.Info("Respawn slot " + index + " (requested " + rosterIndex +
                        ") -> " + brain.name);
                }
                return brain;
            }
            return director.Spawn(team, point);
        }

        internal void StartRespawnCountdown()
        {
            if (!LocalDeployAvailable || spawnPending || !battleActive)
            {
                return;
            }
            if (IsHost)
            {
                hostSpawnAt = Time.unscaledTime + RespawnDelay;
                spawnPending = true;
                DeployStatus = "Spawning in " + Mathf.CeilToInt(RespawnDelay) + " s...";
                return;
            }
            if (IsClient)
            {
                spawnPending = true;
                DeployStatus = "Requesting spawn...";
                bool sent = Send(MsgType.Deploy, w => { });
                if (!sent)
                {
                    spawnPending = false;
                    DeployStatus = "Could not send the spawn request.";
                }
            }
        }

        private void HandleDeployPending(BinaryReader r)
        {
            RespawnDelay = Mathf.Clamp(r.ReadSingle(), 3f, 30f);
            clientSpawnAt = Time.unscaledTime + RespawnDelay;
            spawnPending = true;
            DeployStatus = "Spawning in " + Mathf.CeilToInt(RespawnDelay) + " s...";
        }

        private void HandleDeployResult(BinaryReader r)
        {
            bool success = r.ReadBoolean();
            int id = r.ReadInt32();
            string message = r.ReadString();
            spawnPending = false;
            clientSpawnAt = -1f;
            if (!success)
            {
                DeployStatus = message;
                SetStatus("Spawn failed: " + message);
                PanelOpen = true;
                SetTab(1);
                return;
            }
            pendingDeployId = id;
            pendingDeployUntil = Time.unscaledTime + 8f;
            nextPendingDeployCheck = 0f;
            DeployStatus = "Spawned " + message + "; syncing...";
            SetStatus("Spawned " + message + "; syncing...");
        }

        private void HandleDeployRequest(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            if (from.SpawnAt > 0f)
            {
                SendDeployResult(from, false, -1, "A spawn is already pending.");
                return;
            }
            if (from.ControlledId > 0)
            {
                CombatBrain current;
                if (BrainsById.TryGetValue(from.ControlledId, out current) &&
                    current != null && current.Alive)
                {
                    SendDeployResult(from, false, -1, "You are still alive.");
                    return;
                }
            }
            from.SpawnAt = Time.unscaledTime + RespawnDelay;
            SendTo(from, MsgType.DeployPending, w => w.Write(RespawnDelay));
            Plugin.Info("Respawn pending for " + from.Name + " in " + RespawnDelay + " s");
        }

        private void SendDeployResult(ClientSession to, bool success, int id, string message)
        {
            SendTo(to, MsgType.DeployResult, w =>
            {
                w.Write(success);
                w.Write(id);
                Wire.WriteString(w, message);
            });
        }

        private void BroadcastRespawnConfig()
        {
            if (!IsHost)
            {
                return;
            }
            for (int i = 0; i < Clients.Count; i++)
            {
                ClientSession client = Clients[i];
                if (client != null)
                {
                    SendTo(client, MsgType.RespawnConfig, w => w.Write(RespawnDelay));
                }
            }
        }

        internal void AdjustRespawnDelay(int delta)
        {
            if (!IsHost)
            {
                return;
            }
            RespawnDelay = Mathf.Clamp(RespawnDelay + delta, 3f, 30f);
            Plugin.RespawnDelay = Mathf.RoundToInt(RespawnDelay);
            Plugin.SaveConfig();
            BroadcastRespawnConfig();
            SetStatus("Respawn delay: " + Mathf.RoundToInt(RespawnDelay) + " s.");
        }
        private void ScheduleAutoPossess(float delay)
        {
            AutoPossessScheduled = true;
            AutoPossessDone = false;
            AutoPossessDeadline = Time.unscaledTime + 20f;
            NextAutoPossessAt = Time.unscaledTime + delay;
        }

        private bool TryAutoPossess()
        {
            if (Director == null)
            {
                return false;
            }
            if (Director.Possessed != null && Director.Possessed.Alive)
            {
                return true;
            }
            if (IsClient && AssignedClientUnitId > 0)
            {
                CombatBrain assigned;
                if (BrainsById.TryGetValue(AssignedClientUnitId, out assigned) && assigned && assigned.Alive)
                {
                    Director.Possess(assigned);
                    Notice("You are " + assigned.name + " (" + SideName(assigned.Team) + ")");
                    Plugin.Info("Auto possessed assigned unit " + AssignedClientUnitId);
                    return true;
                }
            }
            List<CombatBrain> candidates = new List<CombatBrain>();
            for (int i = 0; i < CombatBrain.All.Count; i++)
            {
                CombatBrain b = CombatBrain.All[i];
                if (!b || b.Team != LocalSide || !b.Alive || !b.Body || !b.Body.Body)
                {
                    continue;
                }
                int id = GetBrainId(b);
                if (IsClient && (id <= 0 || id == HostPossessedId || IsControlledByOtherClient(id)))
                {
                    continue;
                }
                if (IsHost && IsControlledByClient(b))
                {
                    continue;
                }
                candidates.Add(b);
            }
            if (candidates.Count == 0)
            {
                return false;
            }
            candidates.Sort((a, b) =>
            {
                Vector3 eye = Director.View != null ? Director.View.transform.position : Vector3.zero;
                float da = (a.Body.Body.Chest.Body.position - eye).sqrMagnitude;
                float db = (b.Body.Body.Chest.Body.position - eye).sqrMagnitude;
                return da.CompareTo(db);
            });
            CombatBrain pick = candidates[0];
            Director.Possess(pick);
            Notice("You are " + pick.name + " (" + SideName(pick.Team) + ")");
            Plugin.Info("Auto possessed " + pick.name + " net " + GetBrainId(pick));
            return true;
        }

        private bool IsControlledByOtherClient(int unitId)
        {
            if (!IsClient || unitId <= 0)
            {
                return false;
            }
            for (int i = 0; i < ClientPlayers.Count; i++)
            {
                PlayerInfo player = ClientPlayers[i];
                if (player != null && player.Id != LocalSessionId && player.ControlledId == unitId)
                {
                    return true;
                }
            }
            return false;
        }

        private void SendDescriptorsAndSnapshot()
        {
            if (!IsHost || Clients.Count == 0 || Director == null)
            {
                return;
            }
            EnsureVehicleIds();
            EnsureBrainIds();

            while (PendingVehicleDescs.Count > 0)
            {
                VehicleDesc copy = PendingVehicleDescs[0];
                PendingVehicleDescs.RemoveAt(0);
                Send(MsgType.VehicleSpawn, w => copy.Write(w));
                SentVehicleDescs.Add(copy);
            }
            while (PendingUnitDescs.Count > 0)
            {
                UnitDesc copy = PendingUnitDescs[0];
                PendingUnitDescs.RemoveAt(0);
                Send(MsgType.UnitSpawn, w => copy.Write(w));
                SentUnitDescs.Add(copy);
            }

            if (hostPossessDirty)
            {
                hostPossessDirty = false;
                if (Director.Possessed != null)
                {
                    int id = GetBrainId(Director.Possessed);
                    if (id > 0 && id != lastBroadcastHostPossess)
                    {
                        lastBroadcastHostPossess = id;
                        Send(MsgType.HostPossess, w => w.Write(id));
                    }
                }
                else if (lastBroadcastHostPossess > 0)
                {
                    lastBroadcastHostPossess = -1;
                    Send(MsgType.HostRelease, w => { });
                }
            }

            EnsureSnapshotBuffers();

            // Collect live objects into reusable lists. Objects that disappear
            // between EnsureBrainIds and here are simply omitted.
            snapshotBrains.Clear();
            for (int i = 0; i < CombatBrain.All.Count; i++)
            {
                CombatBrain b = CombatBrain.All[i];
                if (b && b.Body && b.Body.Body)
                {
                    snapshotBrains.Add(b);
                }
            }
            snapshotVehicles.Clear();
            for (int i = 0; i < Vehicle.All.Count; i++)
            {
                Vehicle v = Vehicle.All[i];
                if (v && GetVehicleId(v) > 0)
                {
                    snapshotVehicles.Add(v);
                }
            }

            snapshotStream.Position = 0;
            BinaryWriter w = snapshotWriter;
            w.Write(Time.unscaledTime);
            w.Write(1f / Mathf.Clamp(Plugin.SnapshotHz, 5, 30));

            // Keep the per-object isolation from 0.9.10, but serialize into one
            // reusable block buffer. A failing object's partial bytes are
            // abandoned and overwritten by the next object; only successful
            // ranges are copied out, so the wire layout stays identical.
            BeginObjectBlock();
            int unitCount = 0;
            for (int i = 0; i < snapshotBrains.Count; i++)
            {
                int start = (int)objectBlockStream.Position;
                try
                {
                    WriteUnitState(objectBlockWriter, snapshotBrains[i]);
                    RecordObjectBlock(unitCount++, start);
                }
                catch (Exception ex)
                {
                    objectBlockWriter.Flush();
                    objectBlockStream.Position = start;
                    Plugin.Error("Unit snapshot " + snapshotBrains[i].name + " failed: " + ex);
                }
            }
            WriteObjectBlock(w, unitCount);

            BeginObjectBlock();
            int vehicleCount = 0;
            for (int i = 0; i < snapshotVehicles.Count; i++)
            {
                int start = (int)objectBlockStream.Position;
                try
                {
                    WriteVehicleState(objectBlockWriter, snapshotVehicles[i]);
                    RecordObjectBlock(vehicleCount++, start);
                }
                catch (Exception ex)
                {
                    objectBlockWriter.Flush();
                    objectBlockStream.Position = start;
                    Plugin.Error("Vehicle snapshot failed: " + ex);
                }
            }
            WriteObjectBlock(w, vehicleCount);

            // The world block is raw (no outer length prefix). Isolate it the
            // same way as before so a broken world object cannot corrupt the
            // rest of the snapshot; the fallback payload is a zero count.
            objectBlockStream.Position = 0;
            try
            {
                WriteWorldObjects(objectBlockWriter);
                objectBlockWriter.Flush();
                w.Write(objectBlockStream.GetBuffer(), 0, (int)objectBlockStream.Position);
            }
            catch (Exception ex)
            {
                objectBlockStream.Position = 0;
                objectBlockWriter.Flush();
                w.Write(0); // zero world objects
                Plugin.Error("World object snapshot failed: " + ex);
            }

            w.Flush();
            // The transport owns the byte[] until its send thread writes it, so
            // this one exact-size copy per tick cannot be pooled safely here.
            int length = (int)snapshotStream.Position;
            byte[] snapshotBytes = new byte[length];
            Buffer.BlockCopy(snapshotStream.GetBuffer(), 0, snapshotBytes, 0, length);
            Send(MsgType.Snapshot, snapshotBytes);
            SendKillEvents();
            SnapshotCount++;
            LastSnapshotAt = Time.unscaledTime;
            if (Plugin.Verbose && SnapshotCount % 100 == 0)
            {
                ClientSession first = Clients.Count > 0 ? Clients[0] : null;
                if (first != null && first.ControlledBrain && first.ControlledBrain.Body != null)
                {
                    Plugin.Info("Client brain pos " + first.ControlledBrain.Body.Body.Pelvis.Body.position + " input=" + first.HasInput);
                }
            }
            if (Plugin.Verbose && SnapshotCount % 100 == 0)
            {
                Plugin.Info("Snapshots sent: " + SnapshotCount + ", units " + BrainsById.Count + ", bytes " + snapshotBytes.Length);
            }
        }

        private void EnsureSnapshotBuffers()
        {
            if (snapshotStream != null)
            {
                return;
            }
            snapshotStream = new MemoryStream(64 * 1024);
            snapshotWriter = new BinaryWriter(snapshotStream, Encoding.UTF8, true);
            objectBlockStream = new MemoryStream(8 * 1024);
            objectBlockWriter = new BinaryWriter(objectBlockStream, Encoding.UTF8, true);
        }

        private void BeginObjectBlock()
        {
            objectBlockStream.Position = 0;
        }

        private void RecordObjectBlock(int index, int start)
        {
            // BinaryWriter writes primitives straight to the stream, but flush
            // before measuring so an encoder buffer can never leave bytes out
            // of the recorded range.
            objectBlockWriter.Flush();
            if (index >= blockStarts.Length)
            {
                int size = blockStarts.Length * 2;
                Array.Resize(ref blockStarts, size);
                Array.Resize(ref blockLengths, size);
            }
            blockStarts[index] = start;
            blockLengths[index] = (int)objectBlockStream.Position - start;
        }

        private void WriteObjectBlock(BinaryWriter destination, int count)
        {
            objectBlockWriter.Flush();
            destination.Write(count);
            byte[] buffer = objectBlockStream.GetBuffer();
            for (int i = 0; i < count; i++)
            {
                destination.Write(buffer, blockStarts[i], blockLengths[i]);
            }
        }

        private void WriteVehicleState(BinaryWriter vw, Vehicle v)
        {
            vw.Write(GetVehicleId(v));
            Wire.WriteVector3(vw, v.transform.position);
            Wire.WriteQuaternion(vw, v.transform.rotation);
            Wire.WriteVector3(vw, v.Body ? v.Body.velocity : Vector3.zero);
            vw.Write(v.Wrecked);
            GunMount gun = v.Gun;
            bool hasGun = gun != null;
            vw.Write(hasGun);
            if (hasGun)
            {
                vw.Write(gun.Yaw);
                vw.Write(gun.Pitch);
                vw.Write(gun.Kick);
            }
            Transform[] wheels = GameAccess.GetWheels(v);
            int wheelCount = Mathf.Min(255, wheels.Length);
            vw.Write((byte)wheelCount);
            for (int k = 0; k < wheelCount; k++)
            {
                Transform wheel = wheels[k];
                Wire.WriteVector3(vw, wheel ? wheel.localPosition : Vector3.zero);
                Wire.WriteQuaternion(vw, wheel ? wheel.localRotation : Quaternion.identity);
            }
            Transform steering = GameAccess.GetSteering(v);
            vw.Write(steering != null);
            if (steering != null)
            {
                Wire.WriteQuaternion(vw, steering.localRotation);
            }
        }

        private void SendKillEvents()
        {
            if (!IsHost || Director == null)
            {
                return;
            }
            int count = Director.Kills.Count;
            if (count == LastKillCount)
            {
                return;
            }
            int start = Mathf.Max(0, LastKillCount);
            if (LastKillCount == 0 && count > 8)
            {
                start = count - 8;
            }
            for (int i = start; i < count; i++)
            {
                BattleDirector.Kill kill = Director.Kills[i];
                Send(MsgType.KillEvent, w =>
                {
                    Wire.WriteString(w, kill.Killer ?? "");
                    Wire.WriteString(w, kill.Victim ?? "");
                    Wire.WriteString(w, kill.Cause ?? "");
                    Wire.WriteString(w, kill.Text ?? "");
                    w.Write(kill.KillerTeam);
                    w.Write(kill.VictimTeam);
                    w.Write(kill.IsEvent);
                });
            }
            LastKillCount = count;
        }

        private void HandleKillEvent(BinaryReader r)
        {
            if (!IsClient || Director == null)
            {
                return;
            }
            string killer = Wire.ReadString(r);
            string victim = Wire.ReadString(r);
            string cause = Wire.ReadString(r);
            string text = Wire.ReadString(r);
            int killerTeam = r.ReadInt32();
            int victimTeam = r.ReadInt32();
            bool isEvent = r.ReadBoolean();
            Director.Kills.Add(new BattleDirector.Kill
            {
                Killer = killer,
                Victim = victim,
                Cause = cause,
                Text = text,
                KillerTeam = killerTeam,
                VictimTeam = victimTeam,
                IsEvent = isEvent,
                Time = Time.unscaledTime
            });
            while (Director.Kills.Count > 40)
            {
                Director.Kills.RemoveAt(0);
            }
        }

        private void EnsureBrainIds(bool queueExisting = false)
        {
            for (int i = 0; i < CombatBrain.All.Count; i++)
            {
                CombatBrain b = CombatBrain.All[i];
                if (!b || !b.Body || !b.Body.Body)
                {
                    continue;
                }
                int id = GetBrainId(b);
                if (id > 0 && BrainsById.ContainsKey(id) && !queueExisting)
                {
                    continue;
                }
                if (id <= 0)
                {
                    id = NextNetId++;
                    NetIdentity ident = b.gameObject.AddComponent<NetIdentity>();
                    ident.Id = id;
                    IdsByBrain[b] = ident;
                }
                BrainsById[id] = b;
                UnitDesc desc = GameAccess.DescribeBrain(b);
                if (desc != null)
                {
                    desc.Id = id;
                    PendingUnitDescs.Add(desc);
                    Plugin.VerboseInfo("Unit " + id + ": " + desc.Name + " team " + desc.Team + " role " + desc.Role);
                }
            }
        }

        private void EnsureVehicleIds(bool queueExisting = false)
        {
            for (int i = 0; i < Vehicle.All.Count; i++)
            {
                Vehicle v = Vehicle.All[i];
                if (!v)
                {
                    continue;
                }
                int id = GetVehicleId(v);
                if (id > 0 && VehiclesById.ContainsKey(id) && !queueExisting)
                {
                    continue;
                }
                if (id <= 0)
                {
                    id = NextNetId++;
                    NetIdentity ident = v.gameObject.AddComponent<NetIdentity>();
                    ident.Id = id;
                    IdsByVehicle[v] = ident;
                }
                VehiclesById[id] = v;
                VehicleDesc desc = new VehicleDesc
                {
                    Id = id,
                    Kind = v.GetType().FullName,
                    Team = v.Team,
                    Position = v.transform.position,
                    Rotation = v.transform.rotation
                };
                PendingVehicleDescs.Add(desc);
                Plugin.VerboseInfo("Vehicle " + id + ": " + desc.Kind + " team " + desc.Team);
            }
        }

        private void WriteUnitState(BinaryWriter w, CombatBrain brain)
        {
            ArenaTarget target = brain.Body;
            RagdollBody body = target != null ? target.Body : null;
            int id = GetBrainId(brain);
            w.Write(id);
            w.Write(!brain.Alive);
            w.Write(brain == ClientControlledBrain);
            w.Write(brain.Alive);
            ActiveRagdollPhase phase = target != null ? target.Phase : ActiveRagdollPhase.Dead;
            bool downed = !brain.Alive || brain.Current == CombatBrain.Mode.Down || phase == ActiveRagdollPhase.Falling || phase == ActiveRagdollPhase.OnGround || phase == ActiveRagdollPhase.Collapsing || phase == ActiveRagdollPhase.Tucking || phase == ActiveRagdollPhase.Kneeling || phase == ActiveRagdollPhase.Standing || phase == ActiveRagdollPhase.Dead;
            w.Write(downed);
            w.Write((byte)phase);
            w.Write(target != null ? target.Health : 0f);
            WriteWoundSnapshot(w, target);
            WriteTreatmentSnapshot(w, brain);
            Vehicle car = target != null ? target.Vehicle : null;
            w.Write(car != null ? GetVehicleId(car) : -1);
            w.Write(car != null ? target.VehicleSeat : -1);
            w.Write((byte)GameAccess.GetRideStage(target));
            CarriedRifle held = target != null ? target.Rifle : null;
            int heldSlot = SlotOf(brain, held);
            w.Write(heldSlot);
            w.Write(held != null ? held.Rounds : -1);
            w.Write(held != null ? held.Spare.Count : -1);
            float reload = held != null ? held.ReloadProgress : 0f;
            w.Write(reload);
            w.Write(reload > 0f ? GameAccess.GetReloadDuration(held) : 0f);
            w.Write(brain.Rockets);
            w.Write(brain.Grenades);

            int count = body != null && body.Parts != null ? body.Parts.Count : 0;
            w.Write((byte)Mathf.Clamp(count, 0, 255));
            for (int i = 0; i < count; i++)
            {
                HitZone part = body.Parts[i];
                if (part == null)
                {
                    Wire.WriteVector3(w, Vector3.zero);
                    Wire.WriteQuaternion(w, Quaternion.identity);
                }
                else
                {
                    Wire.WriteVector3(w, part.transform.position);
                    Wire.WriteQuaternion(w, part.transform.rotation);
                }
            }
            WriteHostArmPose(w, body, brain == Director.Possessed && held && held.Held);
            for (int i = 0; i < 4; i++)
            {
                CarriedRifle rifle = i == 0 ? brain.Primary
                    : i == 1 ? brain.Sidearm
                    : i == 2 ? brain.Shotgun
                    : brain.Launcher;
                bool has = rifle != null && rifle.gameObject != null;
                w.Write(has);
                if (has)
                {
                    Wire.WriteString(w, rifle.Def != null ? rifle.Def.Id : "");
                    w.Write((byte)((rifle.Held ? 1 : 0) | (rifle.Stowed ? 2 : 0) | (rifle.Holstered ? 4 : 0)));
                    Wire.WriteVector3(w, rifle.transform.position);
                    Wire.WriteQuaternion(w, rifle.transform.rotation);
                }
            }
        }

        private static void WriteHostArmPose(BinaryWriter writer, RagdollBody body, bool include)
        {
            writer.Write(include && body != null);
            if (!include || body == null) return;
            for (int i = 0; i < ReplicaUnit.DrawnArmBoneCount; i++)
            {
                Transform bone = ReplicaUnit.FindDrawnArmBone(body, i);
                writer.Write(bone != null);
                if (!bone) continue;
                Wire.WriteVector3(writer, bone.localPosition);
                Wire.WriteQuaternion(writer, bone.localRotation);
            }
        }

        private string ReadWeaponId(BinaryReader r, string cached)
        {
            int length = Read7BitEncodedInt(r);
            if (length < 0 || length > 4096)
            {
                throw new IOException("Invalid weapon id length");
            }
            if (length == 0)
            {
                return cached != null && cached.Length == 0 ? cached : string.Empty;
            }
            if (weaponIdBytes.Length < length)
            {
                weaponIdBytes = new byte[length];
                weaponIdChars = new char[length];
            }
            int offset = 0;
            while (offset < length)
            {
                int read = r.Read(weaponIdBytes, offset, length - offset);
                if (read <= 0)
                {
                    throw new EndOfStreamException();
                }
                offset += read;
            }
            int charCount = Encoding.UTF8.GetChars(weaponIdBytes, 0, length, weaponIdChars, 0);
            if (cached != null && cached.Length == charCount)
            {
                bool same = true;
                for (int i = 0; i < charCount; i++)
                {
                    if (cached[i] != weaponIdChars[i])
                    {
                        same = false;
                        break;
                    }
                }
                if (same)
                {
                    return cached;
                }
            }
            return new string(weaponIdChars, 0, charCount);
        }

        // BinaryReader.ReadString's 7-bit byte-length prefix, without the
        // per-call string allocation.
        private static int Read7BitEncodedInt(BinaryReader r)
        {
            uint result = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte b = r.ReadByte();
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    return (int)result;
                }
            }
            throw new IOException("Invalid string length");
        }

        private static void ReadHostArmPose(BinaryReader reader, UnitState state)
        {
            if (!reader.ReadBoolean())
            {
                state.HostArmPose = null;
                return;
            }
            PartState[] pose = state.HostArmPose;
            if (pose == null || pose.Length != ReplicaUnit.DrawnArmBoneCount)
            {
                pose = new PartState[ReplicaUnit.DrawnArmBoneCount];
                state.HostArmPose = pose;
            }
            for (int i = 0; i < pose.Length; i++)
            {
                if (!reader.ReadBoolean())
                {
                    pose[i] = null;
                    continue;
                }
                PartState part = pose[i];
                if (part == null)
                {
                    part = new PartState();
                    pose[i] = part;
                }
                part.Position = Wire.ReadVector3(reader);
                part.Rotation = Wire.ReadQuaternion(reader);
            }
        }

        private static int SlotOf(CombatBrain brain, CarriedRifle rifle)
        {
            if (rifle == null)
            {
                return -1;
            }
            if (rifle == brain.Primary) return 0;
            if (rifle == brain.Sidearm) return 1;
            if (rifle == brain.Shotgun) return 2;
            if (rifle == brain.Launcher) return 3;
            return -1;
        }

        private void HandleSnapshot(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            float capturedAt = r.ReadSingle();
            float interval = r.ReadSingle();
            if (capturedAt < lastSnapshotTime)
            {
                return;
            }
            lastSnapshotTime = capturedAt;
            int unitCount = r.ReadInt32();
            if (unitCount < 0 || unitCount > 4096) throw new IOException("Invalid snapshot unit count");
            List<UnitState> states = snapshotStates;
            states.Clear();
            if (states.Capacity < unitCount)
            {
                states.Capacity = unitCount;
            }
            for (int i = 0; i < unitCount; i++)
            {
                int id = r.ReadInt32();
                UnitState s;
                if (!unitStatePool.TryGetValue(id, out s))
                {
                    s = new UnitState();
                    unitStatePool[id] = s;
                }
                s.Id = id;
                s.Dead = r.ReadBoolean();
                s.ClientControlled = r.ReadBoolean();
                s.Alive = r.ReadBoolean();
                s.Downed = r.ReadBoolean();
                s.Phase = (ActiveRagdollPhase)r.ReadByte();
                s.Health = r.ReadSingle();
                // Wounds are still a fresh array per snapshot: ReplicaWounds
                // keeps the previous array for change detection.
                s.Wounds = Array.Empty<SyncWound>();
                ReadWoundSnapshot(r, s);
                s.Treatment = TreatmentState.Read(r);
                s.VehicleId = r.ReadInt32();
                s.VehicleSeat = r.ReadInt32();
                s.RideStage = r.ReadByte();
                s.HeldWeapon = r.ReadInt32();
                s.Rounds = r.ReadInt32();
                s.Spare = r.ReadInt32();
                s.ReloadProgress = r.ReadSingle();
                s.ReloadDuration = r.ReadSingle();
                s.Rockets = r.ReadInt32();
                s.Grenades = r.ReadInt32();
                int parts = r.ReadByte();
                List<PartState> partList = s.Parts;
                for (int p = 0; p < parts; p++)
                {
                    PartState part = p < partList.Count ? partList[p] : null;
                    if (part == null)
                    {
                        part = new PartState();
                        if (p < partList.Count) partList[p] = part;
                        else partList.Add(part);
                    }
                    part.Position = Wire.ReadVector3(r);
                    part.Rotation = Wire.ReadQuaternion(r);
                }
                if (partList.Count > parts)
                {
                    partList.RemoveRange(parts, partList.Count - parts);
                }
                ReadHostArmPose(r, s);
                for (int slot = 0; slot < 4; slot++)
                {
                    bool has = r.ReadBoolean();
                    s.HasRifle[slot] = has;
                    if (has)
                    {
                        // Weapon ids rarely change; compare into the existing
                        // string and only allocate a new one when it differs.
                        s.WeaponIds[slot] = ReadWeaponId(r, s.WeaponIds[slot]);
                        s.WeaponFlags[slot] = r.ReadByte();
                        PartState rifle = s.Rifles[slot];
                        if (rifle == null)
                        {
                            rifle = new PartState();
                            s.Rifles[slot] = rifle;
                        }
                        rifle.Position = Wire.ReadVector3(r);
                        rifle.Rotation = Wire.ReadQuaternion(r);
                    }
                }
                states.Add(s);
            }
            int vehicleCount = r.ReadInt32();
            if (vehicleCount < 0 || vehicleCount > 4096) throw new IOException("Invalid snapshot vehicle count");
            // ReplicaVehicle keeps every VehicleState in its interpolation
            // sample buffer, so those objects must stay immutable per snapshot;
            // only the list itself is reused.
            List<VehicleState> cars = snapshotCars;
            cars.Clear();
            if (cars.Capacity < vehicleCount)
            {
                cars.Capacity = vehicleCount;
            }
            for (int i = 0; i < vehicleCount; i++)
            {
                VehicleState vstate = new VehicleState
                {
                    Id = r.ReadInt32(),
                    Position = Wire.ReadVector3(r),
                    Rotation = Wire.ReadQuaternion(r),
                    Velocity = Wire.ReadVector3(r),
                    Wrecked = r.ReadBoolean()
                };
                vstate.HasGun = r.ReadBoolean();
                if (vstate.HasGun)
                {
                    vstate.GunYaw = r.ReadSingle();
                    vstate.GunPitch = r.ReadSingle();
                    vstate.GunKick = r.ReadSingle();
                }
                int wheelCount = r.ReadByte();
                vstate.Wheels = new PartState[wheelCount];
                for (int k = 0; k < wheelCount; k++)
                {
                    vstate.Wheels[k] = new PartState
                    {
                        Position = Wire.ReadVector3(r),
                        Rotation = Wire.ReadQuaternion(r)
                    };
                }
                vstate.HasSteering = r.ReadBoolean();
                if (vstate.HasSteering)
                {
                    vstate.Steering = Wire.ReadQuaternion(r);
                }
                cars.Add(vstate);
            }
            try
            {
                ReadWorldObjects(r);
            }
            catch (Exception ex)
            {
                Plugin.Error("ReadWorldObjects failed: " + ex);
            }

            ApplyVehicleSnapshots(cars, capturedAt, interval);
            for (int i = 0; i < states.Count; i++)
            {
                UnitState s = states[i];
                CombatBrain brain;
                if (!BrainsById.TryGetValue(s.Id, out brain) || !brain)
                {
                    continue;
                }
                try
                {
                    ReplicaUnit replica;
                    if (!Replicas.TryGetValue(s.Id, out replica) || replica == null)
                    {
                        replica = brain.gameObject.GetComponent<ReplicaUnit>();
                        if (replica == null)
                        {
                            replica = brain.gameObject.AddComponent<ReplicaUnit>();
                            replica.Init(brain);
                        }
                        Replicas[s.Id] = replica;
                    }
                    replica.SetLocalControl(s.Id == LocalPossessedId && s.Alive);
                    replica.Apply(s);
                }
                catch (Exception ex)
                {
                    Plugin.Error("Apply unit " + s.Id + " (" + brain.name + ") failed: " + ex);
                }
            }
            LastSnapshotAt = Time.unscaledTime;
            SnapshotCount++;
            if (IsClient && Plugin.Verbose && SnapshotCount % 100 == 0 && Director != null && Director.View != null)
            {
                CombatBrain cp = Director.Possessed;
                if (cp != null && cp.Body != null && cp.Body.Body != null)
                {
                    Plugin.Info("CLIENT CAM " + Director.View.transform.position + " rot " + Director.View.transform.eulerAngles + " soldier " + cp.name + " pos " + cp.Body.Body.Chest.Body.position + " dead " + cp.Body.Body.Dead + " health " + cp.Body.Health);
                }
                else
                {
                    Plugin.Info("CLIENT CAM " + Director.View.transform.position + " rot " + Director.View.transform.eulerAngles + " possessed none");
                }
            }
            if (!replicasReady && (BrainsById.Count > 0 || states.Count == 0))
            {
                replicasReady = true;
                OnReplicasReady();
            }
        }

        private void ApplyVehicleSnapshots(List<VehicleState> cars, float capturedAt, float interval)
        {
            foreach (VehicleState state in cars)
            {
                try
                {
                    if (VehiclesById.TryGetValue(state.Id, out Vehicle car) && car &&
                        car.TryGetComponent(out ReplicaVehicle replica))
                    {
                        replica.Apply(state, capturedAt, interval);
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Error("Apply vehicle " + state.Id + " failed: " + ex);
                }
            }
        }

        private void OnReplicasReady()
        {
            SetStatus("Battle synchronized.");
            Plugin.Info("Client replicas ready: " + BrainsById.Count + " units, " + VehiclesById.Count + " vehicles");
            TryPossessAssignedUnit();
            if (Plugin.AutoPossess)
            {
                ScheduleAutoPossess(1.5f);
            }
        }

        private void SendClientInput()
        {
            if (!battleActive || !replicasReady || Director == null)
            {
                return;
            }
            CombatBrain p = Director.Possessed;
            if (p == null)
            {
                return;
            }
            int id = GetBrainId(p);
            if (id <= 0 || id != confirmedClientUnitId)
            {
                return;
            }
            float now = Time.unscaledTime;
            PlayerInput current = CanSendLocalControls ? p.Input : NeutralInput(p);
            float trigger = CanSendLocalControls && localDrone == null ? p.TriggerPulled : -10f;
            bool immediate = current.Weapon != 0 || current.Throw || current.Reload ||
                current.Jump || current.PickUp || current.Drag;
            if (now < NextInputSendAt && !immediate)
            {
                return;
            }
            NextInputSendAt = now + 1f / 60f;
            if (testClient && (Plugin.TestClientActions || Plugin.TestCombatFeedback))
            {
                QueueTestClientActions(p, now);
                current = p.Input;
            }
            PlayerInput input = current;
            if (testClient && Plugin.TestSoldierView)
                QueueSoldierViewTest(p, ref input);
            if (testClient && Plugin.TestVehicleActions)
            {
                QueueTestVehicleActions(p, ref input, now);
            }
            // The disabled replica has no FixedUpdate to consume these one-frame keys.
            p.Input.Weapon = 0;
            p.Input.Throw = false;
            p.Input.Reload = false;
            p.Input.Jump = false;
            p.Input.PickUp = false;
            p.Input.Drag = false;
            CarriedRifle weapon = p.Body != null ? p.Body.Rifle : null;
            InputPacket packet = new InputPacket
            {
                Id = id,
                Move = input.Move,
                AimPoint = input.AimPoint,
                SightDirection = Director.View != null ? Director.View.transform.forward : Vector3.zero,
                SightElevation = weapon != null ? weapon.Elevation : 0f,
                SightWindage = weapon != null ? weapon.Windage : 0f,
                Run = input.Run,
                Crouch = input.Crouch,
                Aim = input.Aim,
                Fire = input.Fire,
                Reload = input.Reload,
                PickUp = input.PickUp,
                Drag = input.Drag,
                Throw = input.Throw,
                Jump = input.Jump,
                Prone = input.Prone,
                FirstPerson = input.FirstPerson,
                Brake = input.Brake,
                SemiAuto = p.SemiAuto,
                Weapon = input.Weapon,
                Lean = input.Lean,
                Throttle = input.Throttle,
                Steer = input.Steer,
                RestAt = input.RestAt,
                UseAt = input.UseAt,
                SeatAt = input.SeatAt,
                BandageAt = input.BandageAt,
                InjectAt = input.InjectAt,
                MedicAt = input.MedicAt,
                SeatTo = input.SeatTo,
                TriggerAt = trigger,
                Seq = ++inputSeq
            };
            Send(MsgType.ClientInput, w => packet.Write(w));
            if (Plugin.Verbose && (inputSeq % 120) == 0)
            {
                Plugin.Info("Input sent id=" + id + " move=" + input.Move + " fire=" + input.Fire + " aim=" + input.Aim);
            }
        }

        private uint inputSeq;
        private float testClientActionsAt = -1f;
        private int testClientActionStep;

        private void QueueTestClientActions(CombatBrain brain, float now)
        {
            if (testClientActionsAt < 0f)
            {
                testClientActionsAt = now;
            }
            if (testClientActionStep == 0 && now - testClientActionsAt >= 1f)
            {
                brain.Input.Weapon = 2;
                testClientActionStep++;
                Plugin.Info("TEST: client selects sidearm");
            }
            if (testClientActionStep == 1 && now - testClientActionsAt >= 3f)
            {
                brain.Input.Throw = true;
                testClientActionStep++;
                Plugin.Info("TEST: client throws grenade");
            }
        }

        private int testVehicleStep;
        private float testVehicleActionAt;
        private float testVehicleUseAt = -10f;
        private float testVehicleSeatAt = -10f;
        private Vector3 testVehicleReplicaStart;

        private void QueueTestVehicleActions(CombatBrain brain, ref PlayerInput input, float now)
        {
            Vehicle buggy = Vehicle.All.FirstOrDefault(vehicle => vehicle is Buggy && !vehicle.Wrecked);
            if (!buggy || !brain.Body)
            {
                return;
            }
            input.Move = Vector3.zero;
            input.Throttle = 0f;
            input.Steer = 0f;
            input.Brake = true;
            if (testVehicleStep == 0)
            {
                input.AimPoint = buggy.Seat(Vehicle.Driver) + Vector3.up * 0.3f;
                if (brain.Body.Seated && brain.Body.Vehicle == buggy && brain.Body.VehicleSeat == Vehicle.Driver)
                {
                    testVehicleStep = 1;
                    testVehicleReplicaStart = buggy.transform.position;
                    testVehicleActionAt = now + 6f;
                    Plugin.Info("TEST: client replica seated in driver's seat");
                }
                else if (now >= testVehicleActionAt)
                {
                    if (brain.Body.Seated && brain.Body.Vehicle == buggy)
                    {
                        testVehicleSeatAt = Time.time;
                    }
                    else
                    {
                        testVehicleUseAt = Time.time;
                    }
                    testVehicleActionAt = now + 1f;
                }
            }
            if (testVehicleStep == 1)
            {
                input.Throttle = 1f;
                input.Brake = false;
                bool moving = (buggy.transform.position - testVehicleReplicaStart).sqrMagnitude > 0.36f;
                if (moving || now >= testVehicleActionAt)
                {
                    testVehicleStep = 2;
                    testVehicleActionAt = now + 0.6f;
                    if (moving) Plugin.Info("TEST: client replica observed the buggy moving");
                    else Plugin.Warn("TEST: buggy hit an obstacle before reaching the movement checkpoint");
                    Transform[] wheelModels = GameAccess.GetWheels(buggy);
                    if (wheelModels.Length == 4 && wheelModels.All(wheel =>
                        wheel && wheel.localPosition.sqrMagnitude > 0.04f && wheel.localPosition.sqrMagnitude < 16f))
                    {
                        Plugin.Info("TEST: all four wheels followed the buggy chassis");
                    }
                    else
                    {
                        Plugin.Warn("TEST: buggy wheel positions were missing or outside the chassis");
                    }
                }
            }
            else if (testVehicleStep == 2)
            {
                // Send the neutral vehicle timestamps used while the window is unfocused.
                if (now >= testVehicleActionAt)
                {
                    testVehicleStep = 3;
                    testVehicleActionAt = now + 1.4f;
                }
                input.UseAt = -10f;
                input.SeatAt = -10f;
                return;
            }
            else if (testVehicleStep == 3 && now >= testVehicleActionAt)
            {
                if (brain.Body.Vehicle)
                    Plugin.Info("TEST: driver stayed seated after neutral input and replay of the boarding timestamp");
                else
                    Plugin.Warn("TEST: driver left the vehicle after replay of the boarding timestamp");
                testVehicleStep = 4;
                testVehicleActionAt = now + 0.6f;
            }
            else if (testVehicleStep == 4 && now >= testVehicleActionAt)
            {
                if (brain.Body.Vehicle)
                {
                    testVehicleUseAt = Time.time;
                    testVehicleActionAt = now + 1.5f;
                }
                else
                {
                    testVehicleStep = 5;
                    Plugin.Info("TEST: client replica dismounted from vehicle");
                }
            }
            input.UseAt = testVehicleUseAt;
            input.SeatAt = testVehicleSeatAt;
            input.SeatTo = Vehicle.Driver + 1;
        }

        private void HandleClientInput(ClientSession from, BinaryReader r)
        {
            if (!IsHost || from == null)
            {
                return;
            }
            InputPacket p = InputPacket.Read(r);
            if (!battleActive || !from.ControlledBrain || p.Id != from.ControlledId ||
                (p.Seq != 0 && p.Seq <= from.LastSeq))
            {
                return;
            }
            from.LastSeq = p.Seq;
            if (p.UseAt <= 0f)
            {
                from.HostInputUseAt = -10f;
            }
            else if (p.UseAt > from.LastPacketUseAt)
            {
                from.LastPacketUseAt = p.UseAt;
                from.HostInputUseAt = Time.time;
                if (testHost && Plugin.TestVehicleActions && from.ControlledBrain.Body != null && !from.ControlledBrain.Body.Vehicle)
                {
                    ArenaTarget rider = from.ControlledBrain.Body;
                    Vector3 eye = rider.Body.Head.Body.position;
                    Vehicle selected = Vehicle.Choose(from.ControlledBrain.Here, eye, p.AimPoint - eye, 2.4f, rider, out int seat);
                    Plugin.Info("TEST: host received vehicle use, phase=" + rider.Phase + ", seat=" + seat +
                        ", candidate=" + (selected ? selected.name : "none"));
                }
            }
            if (p.SeatAt <= 0f) from.HostInputSeatAt = -10f;
            else if (p.SeatAt > from.LastPacketSeatAt)
            {
                from.LastPacketSeatAt = p.SeatAt;
                from.HostInputSeatAt = Time.time;
                from.HostInputSeatTo = p.SeatTo;
            }
            if (p.BandageAt != from.LastPacketBandageAt) { from.LastPacketBandageAt = p.BandageAt; from.HostInputBandageAt = p.BandageAt > 0f ? Time.time : -10f; }
            if (p.InjectAt != from.LastPacketInjectAt) { from.LastPacketInjectAt = p.InjectAt; from.HostInputInjectAt = p.InjectAt > 0f ? Time.time : -10f; }
            if (p.MedicAt != from.LastPacketMedicAt) { from.LastPacketMedicAt = p.MedicAt; from.HostInputMedicAt = p.MedicAt > 0f ? Time.time : -10f; }
            if (p.RestAt != from.LastPacketRestAt) { from.LastPacketRestAt = p.RestAt; from.HostInputRestAt = p.RestAt > 0f ? Time.time : -10f; }
            if (p.TriggerAt != from.LastPacketTriggerAt)
            {
                from.LastPacketTriggerAt = p.TriggerAt;
                if (p.TriggerAt > 0f)
                {
                    from.HostTriggerAt = Time.time;
                }
            }
            if (p.Reload && Time.time > from.LatchReload) from.LatchReload = Time.time + 0.20f;
            if (p.PickUp && Time.time > from.LatchPickUp) from.LatchPickUp = Time.time + 0.20f;
            if (p.Drag && Time.time > from.LatchDrag) from.LatchDrag = Time.time + 0.20f;
            if (p.Throw && Time.time > from.LatchThrow) from.LatchThrow = Time.time + 0.20f;
            if (p.Jump && Time.time > from.LatchJump) from.LatchJump = Time.time + 0.15f;
            if (p.Weapon != 0)
            {
                from.LatchWeapon = Time.time + 0.25f;
                from.LatchedWeapon = p.Weapon;
            }
            from.LatestInput = p;
            from.LatestInputAt = Time.unscaledTime;
            from.HasInput = true;
            if (testHost && Plugin.TestClientActions && (p.Weapon != 0 || p.Throw))
            {
                Plugin.Info("TEST: host received client action (weapon=" + p.Weapon + ", throw=" + p.Throw + ")");
            }
            if (Plugin.Verbose && (from.LastSeq % 120) == 0)
            {
                Plugin.Info("Input recv " + from.Name + " id=" + p.Id + " move=" + p.Move + " fire=" + p.Fire + " aim=" + p.Aim);
            }
        }

        private void ApplyClientInput(ClientSession session)
        {
            if (session == null || session.ControlledBrain == null)
            {
                return;
            }
            CombatBrain brain = session.ControlledBrain;
            if (!brain || brain.Body == null)
            {
                ReleaseClientBrain(session);
                return;
            }
            if (!brain.Alive)
            {
                ReleaseClientBrain(session);
                return;
            }
            brain.PlayerControlled = true;
            InputPacket p = session.LatestInput;
            if (p == null || Time.unscaledTime - session.LatestInputAt > 0.5f)
            {
                brain.Input = NeutralInput(brain);
                brain.TriggerPulled = -10f;
                return;
            }
            float now = Time.time;
            PlayerInput input = new PlayerInput
            {
                Move = p.Move,
                AimPoint = p.AimPoint,
                Run = p.Run,
                Crouch = p.Crouch,
                Aim = p.Aim,
                Fire = p.Fire,
                FirstPerson = p.FirstPerson,
                Prone = p.Prone,
                Lean = p.Lean,
                Throttle = p.Throttle,
                Steer = p.Steer,
                Brake = p.Brake,
                Reload = now < session.LatchReload,
                PickUp = now < session.LatchPickUp,
                Drag = now < session.LatchDrag,
                Throw = now < session.LatchThrow,
                Jump = now < session.LatchJump,
                Weapon = now < session.LatchWeapon ? session.LatchedWeapon : 0,
                RestAt = session.HostInputRestAt,
                UseAt = session.HostInputUseAt,
                SeatAt = session.HostInputSeatAt,
                SeatTo = session.HostInputSeatTo,
                BandageAt = session.HostInputBandageAt,
                InjectAt = session.HostInputInjectAt,
                MedicAt = session.HostInputMedicAt
            };
            brain.Input = input;
            ApplyRemoteSightPose(brain, p);
            if (p.SemiAuto != brain.SemiAuto)
            {
                brain.SemiAuto = p.SemiAuto;
            }
            if (Time.time - session.HostTriggerAt < 0.35f)
            {
                brain.TriggerPulled = session.HostTriggerAt;
            }
        }

        // ---------------------------------------------------------------- replica spawn

        private void HandleUnitSpawn(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            UnitDesc desc = UnitDesc.Read(r);
            if (BrainsById.ContainsKey(desc.Id))
            {
                return;
            }
            SpawnReplicaBrain(desc);
        }

        private void SpawnReplicaBrain(UnitDesc desc)
        {
            if (Director == null)
            {
                return;
            }
            try
            {
                int oldMax = Director.MaxSoldiers;
                if (Director.MaxSoldiers < NextNetId + 16)
                {
                    Director.MaxSoldiers = NextNetId + 32;
                }
                RemoteSpawning = true;
                CombatBrain brain = Director.Spawn(desc.Team, desc.Position, (CombatBrain.Role)desc.Role, desc.Yaw);
                RemoteSpawning = false;
                if (brain == null)
                {
                    Director.MaxSoldiers = Mathf.Max(oldMax, NextNetId + 64);
                    RemoteSpawning = true;
                    brain = Director.Spawn(desc.Team, desc.Position, (CombatBrain.Role)desc.Role, desc.Yaw);
                    RemoteSpawning = false;
                }
                if (brain == null)
                {
                    Plugin.Warn("Could not spawn replica unit " + desc.Id);
                    return;
                }
                GameAccess.RefreshBrainEquipment(brain, desc);
                NetIdentity ident = brain.gameObject.GetComponent<NetIdentity>();
                if (ident == null)
                {
                    ident = brain.gameObject.AddComponent<NetIdentity>();
                }
                ident.Id = desc.Id;
                IdsByBrain[brain] = ident;
                BrainsById[desc.Id] = brain;
                ReplicaUnit replica = brain.gameObject.GetComponent<ReplicaUnit>();
                if (replica == null)
                {
                    replica = brain.gameObject.AddComponent<ReplicaUnit>();
                }
                replica.NetId = desc.Id;
                replica.Init(brain);
                Replicas[desc.Id] = replica;
                Plugin.VerboseInfo("Replica unit " + desc.Id + ": " + brain.name + " team " + brain.Team);
            }
            catch (Exception ex)
            {
                RemoteSpawning = false;
                Plugin.Error("SpawnReplicaBrain failed: " + ex);
            }
        }

        private void HandleVehicleSpawn(BinaryReader r)
        {
            if (!IsClient)
            {
                return;
            }
            VehicleDesc desc = VehicleDesc.Read(r);
            if (VehiclesById.ContainsKey(desc.Id))
            {
                return;
            }
            try
            {
                Vehicle v = GameAccess.CreateVehicle(desc.Kind, desc.Position, desc.Rotation, desc.Team);
                if (v == null)
                {
                    Plugin.Warn("Could not create replica vehicle " + desc.Kind + " (" + desc.Id + ")");
                    return;
                }
                NetIdentity ident = v.gameObject.GetComponent<NetIdentity>();
                if (ident == null)
                {
                    ident = v.gameObject.AddComponent<NetIdentity>();
                }
                ident.Id = desc.Id;
                IdsByVehicle[v] = ident;
                VehiclesById[desc.Id] = v;
                ReplicaVehicle replica = v.gameObject.GetComponent<ReplicaVehicle>();
                if (replica == null)
                {
                    replica = v.gameObject.AddComponent<ReplicaVehicle>();
                }
                replica.NetId = desc.Id;
                replica.Init(v);
                Plugin.VerboseInfo("Replica vehicle " + desc.Id + ": " + desc.Kind);
            }
            catch (Exception ex)
            {
                Plugin.Error("HandleVehicleSpawn failed: " + ex);
            }
        }

        // ---------------------------------------------------------------- effects

        // ---------------------------------------------------------------- ids and maps

        internal int GetBrainId(CombatBrain brain)
        {
            if (brain == null)
            {
                return -1;
            }
            NetIdentity ident;
            if (IdsByBrain.TryGetValue(brain, out ident) && ident != null)
            {
                return ident.Id;
            }
            ident = brain.GetComponent<NetIdentity>();
            if (ident != null)
            {
                IdsByBrain[brain] = ident;
                return ident.Id;
            }
            return -1;
        }

        internal int GetVehicleId(Vehicle v)
        {
            if (v == null)
            {
                return -1;
            }
            NetIdentity ident;
            if (IdsByVehicle.TryGetValue(v, out ident) && ident != null)
            {
                return ident.Id;
            }
            ident = v.GetComponent<NetIdentity>();
            if (ident != null)
            {
                IdsByVehicle[v] = ident;
                return ident.Id;
            }
            return -1;
        }

        internal bool TryGetVehicle(int id, out Vehicle vehicle)
        {
            return VehiclesById.TryGetValue(id, out vehicle) && vehicle != null;
        }

        private void ClearBattleMaps()
        {
            RemoveShotHook();
            ReleaseClientBrain();
            for (int i = 0; i < Clients.Count; i++)
            {
                if (Clients[i] != null)
                {
                    Clients[i].ResetBattle();
                }
            }
            SyncPrimaryClient();
            ClearWorldObjects();
            BrainsById.Clear();
            IdsByBrain.Clear();
            VehiclesById.Clear();
            IdsByVehicle.Clear();
            Replicas.Clear();
            PendingUnitDescs.Clear();
            PendingVehicleDescs.Clear();
            SentUnitDescs.Clear();
            SentVehicleDescs.Clear();
            snapshotStates.Clear();
            snapshotCars.Clear();
            snapshotBrains.Clear();
            snapshotVehicles.Clear();
            unitStatePool.Clear();
            LastClientSeq = 0;
            confirmedClientUnitId = -1;
            lastChosenSoldierId = -1;
            HostPossessedId = -1;
            LocalPossessedId = -1;
            AssignedClientUnitId = -1;
            confirmedClientUnitId = -1;
            lastChosenSoldierId = -1;
            lastBroadcastHostPossess = -1;
            hostPossessDirty = false;
        }

        internal static ulong Hash64(byte[] data)
        {
            const ulong offset = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            ulong h = offset;
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h *= prime;
            }
            return h;
        }

        // ---------------------------------------------------------------- patches API

        internal bool AllowClientSpawn()
        {
            if (!IsClient || !battleActive || !Connected)
            {
                return true;
            }
            return RemoteSpawning;
        }

        internal void OnHostSpawned(CombatBrain brain)
        {
            // The snapshot loop picks it up on the next tick.
        }

        internal void OnHostShotRegistration(Vector3 muzzle, ArenaTarget shooter)
        {
            OnHostShotFired(muzzle, shooter);
        }
    }
}
