using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    internal sealed class LobbyInfo
    {
        public ulong Id;
        public string Name = "";
        public string Map = "";
        public string Mode = "";
        public int Players;
        public int Max = 6;
        public int Protocol;
        public bool Password;
        public ulong Owner;
        public string OwnerName = "";

        public bool Full => Max > 0 && Players >= Max;
        public bool Compatible => Protocol == MultiplayerManager.ProtocolVersion;
    }

    internal static class SteamLobby
    {
        private const int LobbyTypePublic = 2;
        private const int LobbyComparisonEqual = 0;
        private const int LobbyDistanceWorldwide = 3;
        private const int ResultOk = 1;
        private const int ChatRoomEnterSuccess = 1;
        private const uint ExpectedAppId = 480;

        private static IntPtr matchmaking;
        private static IntPtr friends;
        private static IntPtr utils;
        private static bool initialized;
        private static bool appIdLogged;
        private static string pendingName = "";
        private static string pendingMap = "";
        private static string pendingMode = "";
        private static bool pendingPassword;
        private static int pendingMax = 6;
        private static ulong pendingCreateCall;
        private static ulong pendingJoinCall;
        private static ulong pendingListCall;
        private static float nextMembershipAt;
        private static float nextHostDataAt;
        private static float nextInfoAt;
        private static readonly List<ulong> knownMembers = new List<ulong>();
        private static string personaCache;

        internal static readonly List<LobbyInfo> Lobbies = new List<LobbyInfo>();
        internal static bool InLobby;
        internal static bool IsHost;
        internal static bool Searching;
        internal static bool Creating;
        internal static ulong CurrentLobby;
        internal static string Status = "Steam lobby is off";
        internal static bool AutoRefresh = true;

        internal static bool Ready => initialized;
        internal static IntPtr Matchmaking => matchmaking;
        internal static IntPtr Utils => utils;
        internal static bool ListBusy => pendingListCall != 0 || Searching;

        private static float nextListAt;
        private static float nextInitAt;
        private static ulong pendingJoin;
        internal static ulong HostSteamId;

        internal static bool Init()
        {
            if (initialized)
            {
                return true;
            }
            if (!SteamTransport.Init())
            {
                Status = "Steam is not running.";
                return false;
            }
            matchmaking = SteamNative.SteamAPI_SteamMatchmaking_v009();
            friends = SteamNative.SteamAPI_SteamFriends_v017();
            utils = SteamNative.SteamAPI_SteamUtils_v010();
            if (matchmaking == IntPtr.Zero || utils == IntPtr.Zero)
            {
                Status = "Steam matchmaking interface is unavailable.";
                return false;
            }
            initialized = true;
            Plugin.Info("Steam lobby polling initialized.");
            LogAppId();
            return true;
        }

        /// <summary>
        /// One line that identifies the Steam "universe" of this process. Lobby
        /// lists are per app id, so a different value on two PCs hides each
        /// PC's lobbies from the other. The app id comes from steam_appid.txt
        /// in the process working directory, so log that directory and the file.
        /// </summary>
        private static void LogAppId()
        {
            if (appIdLogged)
            {
                return;
            }
            appIdLogged = true;
            try
            {
                uint appId = SteamNative.SteamAPI_ISteamUtils_GetAppID(utils);
                Plugin.Info("Steam appid: " + appId
                    + " (working directory=" + Plugin.BaseDir
                    + "; steam_appid.txt: " + DescribeAppIdFile(Plugin.BaseDir, "cwd") + ").");
                if (appId != ExpectedAppId)
                {
                    Plugin.Warn("Steam appid is " + appId + ", expected " + ExpectedAppId
                        + ". Global presence only sees clients with the same appid; check steam_appid.txt.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam appid query failed: " + ex.Message);
            }
        }

        private static string DescribeAppIdFile(string directory, string label)
        {
            if (string.IsNullOrEmpty(directory))
            {
                return label + "=<unknown>";
            }
            try
            {
                string path = Path.Combine(directory, "steam_appid.txt");
                if (!File.Exists(path))
                {
                    return label + "=" + path + " <missing>";
                }
                return label + "=" + path + " <" + File.ReadAllText(path).Trim() + ">";
            }
            catch (Exception ex)
            {
                return label + "=<" + ex.Message + ">";
            }
        }

        internal static string GetPersonaName()
        {
            if (!string.IsNullOrEmpty(personaCache))
            {
                return personaCache;
            }
            try
            {
                if (friends == IntPtr.Zero)
                {
                    friends = SteamNative.SteamAPI_SteamFriends_v017();
                }
                if (friends == IntPtr.Zero)
                {
                    return "Player";
                }
                string name = SteamText.Read(SteamNative.SteamAPI_ISteamFriends_GetPersonaName(friends));
                if (string.IsNullOrEmpty(name))
                {
                    return "Player";
                }
                personaCache = name;
                return name;
            }
            catch
            {
                return "Player";
            }
        }

        internal static string GetPlayerName(ulong steamId)
        {
            try
            {
                if (steamId != 0 && steamId == SteamTransport.LocalSteamId)
                {
                    return GetPersonaName();
                }
                if (friends == IntPtr.Zero)
                {
                    friends = SteamNative.SteamAPI_SteamFriends_v017();
                }
                if (friends == IntPtr.Zero || steamId == 0)
                {
                    return "";
                }
                string name = SteamText.Read(SteamNative.SteamAPI_ISteamFriends_GetPlayerNickname(friends, steamId));
                return name ?? "";
            }
            catch
            {
                return "";
            }
        }

        internal static bool CreatePublicLobby(string roomName, string map, string mode, bool password, int maxMembers)
        {
            if (!Init())
            {
                return false;
            }
            if (InLobby)
            {
                Status = "Already in a lobby.";
                return false;
            }
            pendingName = string.IsNullOrWhiteSpace(roomName)
                ? (GetPersonaName() + "'s room")
                : roomName.Trim();
            pendingMap = map ?? "";
            pendingMode = mode ?? "VERSUS";
            pendingPassword = password;
            pendingMax = Mathf.Clamp(maxMembers, 2, MultiplayerManager.MaxClients + 1);
            Creating = true;
            ulong call = SteamNative.SteamAPI_ISteamMatchmaking_CreateLobby(
                matchmaking, LobbyTypePublic, pendingMax);
            if (call == 0)
            {
                Creating = false;
                Status = "Could not request a Steam lobby.";
                return false;
            }
            pendingCreateCall = call;
            Status = "Creating public Steam lobby...";
            Plugin.Info("Creating Steam lobby: " + pendingName);
            return true;
        }

        internal static bool Join(ulong lobbyId)
        {
            if (!Init())
            {
                return false;
            }
            if (InLobby)
            {
                Status = "Already in a lobby.";
                return false;
            }
            if (lobbyId == 0)
            {
                Status = "Invalid lobby id.";
                return false;
            }
            pendingJoin = lobbyId;
            Status = "Joining Steam lobby...";
            ulong call = SteamNative.SteamAPI_ISteamMatchmaking_JoinLobby(matchmaking, lobbyId);
            if (call == 0)
            {
                Status = "Could not request to join the lobby.";
                pendingJoin = 0;
                return false;
            }
            pendingJoinCall = call;
            return true;
        }

        internal static void Leave()
        {
            Creating = false;
            pendingCreateCall = 0;
            pendingJoinCall = 0;
            pendingJoin = 0;
            if (!initialized || !InLobby || CurrentLobby == 0)
            {
                InLobby = false;
                IsHost = false;
                CurrentLobby = 0;
                HostSteamId = 0;
                knownMembers.Clear();
                return;
            }
            try
            {
                SteamNative.SteamAPI_ISteamMatchmaking_LeaveLobby(matchmaking, CurrentLobby);
            }
            catch
            {
            }
            Plugin.Info("Left Steam lobby " + CurrentLobby);
            InLobby = false;
            IsHost = false;
            CurrentLobby = 0;
            HostSteamId = 0;
            knownMembers.Clear();
            Status = "Left Steam lobby.";
        }

        internal static bool RequestList()
        {
            if (!Init() || InLobby || Searching || SteamPresence.ListBusy)
            {
                return false;
            }
            try
            {
                IntPtr gameKey = SteamText.Alloc("game");
                IntPtr gameValue = SteamText.Alloc("dummywar");
                IntPtr protocolKey = SteamText.Alloc("protocol");
                IntPtr protocolValue = SteamText.Alloc(MultiplayerManager.ProtocolVersion.ToString());
                try
                {
                    SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(
                        matchmaking, gameKey, gameValue, LobbyComparisonEqual);
                    SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(
                        matchmaking, protocolKey, protocolValue, LobbyComparisonEqual);
                }
                finally
                {
                    SteamText.Free(gameKey);
                    SteamText.Free(gameValue);
                    SteamText.Free(protocolKey);
                    SteamText.Free(protocolValue);
                }
                SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(matchmaking, 1);
                SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(
                    matchmaking, LobbyDistanceWorldwide);
                SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter(matchmaking, 128);
                ulong call = SteamNative.SteamAPI_ISteamMatchmaking_RequestLobbyList(matchmaking);
                if (call == 0)
                {
                    Status = "Could not request the server list.";
                    return false;
                }
                pendingListCall = call;
                Searching = true;
                Status = "Searching for servers...";
                nextListAt = Time.unscaledTime + 5f;
                return true;
            }
            catch (Exception ex)
            {
                Searching = false;
                Status = "Server list request failed.";
                Plugin.Warn("RequestLobbyList failed: " + ex.Message);
                return false;
            }
        }

        internal static void Tick()
        {
            if (!initialized)
            {
                if (Time.unscaledTime >= nextInitAt)
                {
                    nextInitAt = Time.unscaledTime + 2f;
                    Init();
                }
                return;
            }
            PollCreate();
            PollJoin();
            PollList();
            PollMembership();
            RefreshLobbyInfos();
            bool inSession = MultiplayerManager.Instance != null
                && MultiplayerManager.Instance.Role != NetRole.None;
            if (!InLobby && !inSession && AutoRefresh && !Searching && !Creating
                && Time.unscaledTime >= nextListAt)
            {
                RequestList();
            }
        }

        private static void PollCreate()
        {
            if (pendingCreateCall == 0 || utils == IntPtr.Zero)
            {
                return;
            }
            byte failed;
            if (!SteamNative.SteamAPI_ISteamUtils_IsAPICallCompleted(utils, pendingCreateCall, out failed))
            {
                return;
            }
            IntPtr buffer = Marshal.AllocHGlobal(64);
            try
            {
                byte callFailed;
                bool ok = SteamNative.SteamAPI_ISteamUtils_GetAPICallResult(
                    utils, pendingCreateCall, buffer, 64, 513, out callFailed);
                ulong call = pendingCreateCall;
                pendingCreateCall = 0;
                Creating = false;
                if (!ok)
                {
                    Status = "Steam lobby creation result is unavailable.";
                    Plugin.Warn("LobbyCreated result unavailable, call=" + call + ", failed=" + callFailed);
                    return;
                }
                int result = SteamMemory.ReadInt32(buffer, 0);
                ulong lobby = (ulong)SteamMemory.ReadInt64(buffer, 8);
                Plugin.Info("LobbyCreated result=" + result + " lobby=" + lobby);
                if (result != ResultOk || lobby == 0)
                {
                    Status = "Steam lobby creation failed (code " + result + ").";
                    return;
                }
                CurrentLobby = lobby;
                InLobby = true;
                IsHost = true;
                Status = "Steam lobby created.";
                if (MultiplayerManager.Instance != null)
                {
                    MultiplayerManager.Instance.OnSteamLobbyCreated(lobby);
                }
                UpdateHostData();
                PreAcceptLobbyMembers();
            }
            catch (Exception ex)
            {
                pendingCreateCall = 0;
                Creating = false;
                Status = "Steam lobby creation failed.";
                Plugin.Warn("PollCreate failed: " + ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void PollJoin()
        {
            if (pendingJoinCall == 0 || utils == IntPtr.Zero)
            {
                return;
            }
            byte failed;
            if (!SteamNative.SteamAPI_ISteamUtils_IsAPICallCompleted(utils, pendingJoinCall, out failed))
            {
                return;
            }
            IntPtr buffer = Marshal.AllocHGlobal(64);
            try
            {
                byte callFailed;
                bool ok = SteamNative.SteamAPI_ISteamUtils_GetAPICallResult(
                    utils, pendingJoinCall, buffer, 64, 504, out callFailed);
                ulong call = pendingJoinCall;
                pendingJoinCall = 0;
                if (!ok)
                {
                    Status = "Steam lobby join result is unavailable.";
                    Plugin.Warn("LobbyEnter result unavailable, call=" + call + ", failed=" + callFailed);
                    return;
                }
                ulong lobby = (ulong)SteamMemory.ReadInt64(buffer, 0);
                int response = SteamMemory.ReadInt32(buffer, 16);
                Plugin.Info("LobbyEnter lobby=" + lobby + " response=" + response);
                if (response != ChatRoomEnterSuccess)
                {
                    Status = "Could not enter Steam lobby (code " + response + ").";
                    InLobby = false;
                    CurrentLobby = 0;
                    HostSteamId = 0;
                    return;
                }
                if (IsHost && CurrentLobby == lobby)
                {
                    return;
                }
                CurrentLobby = lobby;
                InLobby = true;
                IsHost = false;
                ulong owner = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyOwner(matchmaking, lobby);
                if (owner == 0)
                {
                    Status = "Lobby owner was not found.";
                    InLobby = false;
                    CurrentLobby = 0;
                    HostSteamId = 0;
                    return;
                }
                HostSteamId = owner;
                Status = "Joined lobby. Connecting to host...";
                if (MultiplayerManager.Instance != null)
                {
                    MultiplayerManager.Instance.JoinSteamHost(owner);
                }
            }
            catch (Exception ex)
            {
                pendingJoinCall = 0;
                Status = "Steam lobby join failed.";
                Plugin.Warn("PollJoin failed: " + ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void PollList()
        {
            if (pendingListCall == 0 || utils == IntPtr.Zero)
            {
                return;
            }
            byte failed;
            if (!SteamNative.SteamAPI_ISteamUtils_IsAPICallCompleted(utils, pendingListCall, out failed))
            {
                return;
            }
            IntPtr buffer = Marshal.AllocHGlobal(64);
            try
            {
                byte callFailed;
                bool ok = SteamNative.SteamAPI_ISteamUtils_GetAPICallResult(
                    utils, pendingListCall, buffer, 64, 510, out callFailed);
                pendingListCall = 0;
                Searching = false;
                if (!ok)
                {
                    Status = "Server list result is unavailable.";
                    Plugin.Warn("LobbyMatchList result unavailable, failed=" + callFailed);
                    return;
                }
                uint count = (uint)SteamMemory.ReadInt32(buffer, 0);
                Lobbies.Clear();
                for (int i = 0; i < count && i < 128; i++)
                {
                    ulong id = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyByIndex(matchmaking, i);
                    if (id == 0)
                    {
                        continue;
                    }
                    LobbyInfo info = ReadLobbyInfo(id);
                    Lobbies.Add(info);
                    SteamNative.SteamAPI_ISteamMatchmaking_RequestLobbyData(matchmaking, id);
                }
                Status = count + " server(s) found.";
                nextListAt = Time.unscaledTime + 5f;
                nextInfoAt = Time.unscaledTime + 0.5f;
                Plugin.Info("Lobby list: " + count + " server(s).");
                if (Lobbies.Count > 0)
                {
                    LobbyInfo top = Lobbies[0];
                    Plugin.Info("Top lobby: " + top.Name + " | map=" + top.Map + " | mode=" + top.Mode
                        + " | players=" + top.Players + "/" + top.Max + " | owner=" + top.Owner);
                }
            }
            catch (Exception ex)
            {
                pendingListCall = 0;
                Searching = false;
                Status = "Server list failed.";
                Plugin.Warn("PollList failed: " + ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void PollMembership()
        {
            if (!InLobby || CurrentLobby == 0 || Time.unscaledTime < nextMembershipAt)
            {
                return;
            }
            nextMembershipAt = Time.unscaledTime + 1f;
            try
            {
                int count = SteamNative.SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, CurrentLobby);
                List<ulong> current = new List<ulong>(count);
                for (int i = 0; i < count; i++)
                {
                    ulong id = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(
                        matchmaking, CurrentLobby, i);
                    if (id == 0)
                    {
                        continue;
                    }
                    current.Add(id);
                    if (IsHost && id != SteamTransport.LocalSteamId && !knownMembers.Contains(id))
                    {
                        SteamTransport.AcceptSession(id);
                    }
                }
                if (knownMembers.Count > 0 && MultiplayerManager.Instance != null)
                {
                    for (int i = 0; i < knownMembers.Count; i++)
                    {
                        ulong old = knownMembers[i];
                        if (old != SteamTransport.LocalSteamId && !current.Contains(old))
                        {
                            MultiplayerManager.Instance.OnSteamLobbyMemberLeft(old);
                        }
                    }
                }
                knownMembers.Clear();
                knownMembers.AddRange(current);
                if (IsHost)
                {
                    if (Time.unscaledTime >= nextHostDataAt)
                    {
                        nextHostDataAt = Time.unscaledTime + 1f;
                        UpdateHostData();
                    }
                }
                else if (MultiplayerManager.Instance != null)
                {
                    ulong owner = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyOwner(matchmaking, CurrentLobby);
                    if (owner == 0 || (HostSteamId != 0 && owner != HostSteamId))
                    {
                        MultiplayerManager.Instance.OnSteamLobbyHostLeft();
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("Lobby membership poll failed: " + ex.Message);
            }
        }

        private static void RefreshLobbyInfos()
        {
            if (InLobby || Lobbies.Count == 0 || Time.unscaledTime < nextInfoAt)
            {
                return;
            }
            nextInfoAt = Time.unscaledTime + 1f;
            for (int i = 0; i < Lobbies.Count; i++)
            {
                LobbyInfo info = Lobbies[i];
                if (string.IsNullOrEmpty(info.Name) || string.IsNullOrEmpty(info.Map) ||
                    string.IsNullOrEmpty(info.Mode) || info.Players <= 0)
                {
                    LobbyInfo updated = ReadLobbyInfo(info.Id);
                    Lobbies[i] = updated;
                    if (string.IsNullOrEmpty(updated.Name) || string.IsNullOrEmpty(updated.Map))
                    {
                        SteamNative.SteamAPI_ISteamMatchmaking_RequestLobbyData(matchmaking, info.Id);
                    }
                }
            }
        }

        internal static void UpdateHostData()
        {
            if (!initialized || !InLobby || !IsHost || CurrentLobby == 0)
            {
                return;
            }
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager == null)
            {
                return;
            }
            string name = string.IsNullOrWhiteSpace(manager.RoomName)
                ? (GetPersonaName() + "'s room")
                : manager.RoomName;
            SetData("game", "dummywar");
            SetData("name", name);
            SetData("map", MultiplayerManager.MapName(manager.SelectedMap));
            SetData("mode", manager.Cooperative ? "CO-OP" : "VERSUS");
            SetData("players", (1 + manager.Clients.Count).ToString());
            SetData("max", (MultiplayerManager.MaxClients + 1).ToString());
            SetData("protocol", MultiplayerManager.ProtocolVersion.ToString());
            SetData("password", manager.RoomPasswordProtected ? "1" : "0");
            SetData("owner", SteamTransport.LocalSteamId.ToString());
            SetData("ownerName", manager.PlayerName ?? "");
            SteamNative.SteamAPI_ISteamMatchmaking_SetLobbyJoinable(matchmaking, CurrentLobby, true);
        }

        internal static void PreAcceptLobbyMembers()
        {
            if (!InLobby || CurrentLobby == 0)
            {
                return;
            }
            try
            {
                int count = SteamNative.SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, CurrentLobby);
                for (int i = 0; i < count; i++)
                {
                    ulong id = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(
                        matchmaking, CurrentLobby, i);
                    if (id != 0 && id != SteamTransport.LocalSteamId)
                    {
                        SteamTransport.AcceptSession(id);
                    }
                }
                Plugin.Info("Steam lobby pre-accepted " + count + " member(s).");
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam lobby pre-accept failed: " + ex.Message);
            }
        }

        private static LobbyInfo ReadLobbyInfo(ulong lobby)
        {
            // GetLobbyOwner only works for lobbies this client has joined, so
            // read the public owner metadata first. Rooms have published that
            // key since before 0.9.20; GetLobbyOwner remains the fallback.
            ulong owner = 0;
            string ownerText = GetData(lobby, "owner");
            if (!string.IsNullOrEmpty(ownerText))
            {
                ulong.TryParse(ownerText, out owner);
            }
            if (owner == 0)
            {
                owner = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyOwner(matchmaking, lobby);
            }
            LobbyInfo info = new LobbyInfo
            {
                Id = lobby,
                Name = GetData(lobby, "name"),
                Map = GetData(lobby, "map"),
                Mode = GetData(lobby, "mode"),
                Owner = owner,
                Password = GetData(lobby, "password") == "1"
            };
            int.TryParse(GetData(lobby, "players"), out info.Players);
            int.TryParse(GetData(lobby, "max"), out info.Max);
            int.TryParse(GetData(lobby, "protocol"), out info.Protocol);
            if (info.Max <= 0)
            {
                info.Max = 6;
            }
            if (info.Players <= 0)
            {
                info.Players = SteamNative.SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, lobby);
            }
            info.OwnerName = GetPlayerName(info.Owner);
            if (string.IsNullOrWhiteSpace(info.Name))
            {
                info.Name = (string.IsNullOrWhiteSpace(info.OwnerName) ? "Steam" : info.OwnerName) + "'s room";
            }
            return info;
        }

        private static string GetData(ulong lobby, string key)
        {
            IntPtr keyPtr = SteamText.Alloc(key);
            try
            {
                IntPtr valuePtr = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyData(matchmaking, lobby, keyPtr);
                return SteamText.Read(valuePtr);
            }
            finally
            {
                SteamText.Free(keyPtr);
            }
        }

        private static void SetData(string key, string value)
        {
            IntPtr keyPtr = SteamText.Alloc(key);
            IntPtr valuePtr = SteamText.Alloc(value ?? "");
            try
            {
                SteamNative.SteamAPI_ISteamMatchmaking_SetLobbyData(
                    matchmaking, CurrentLobby, keyPtr, valuePtr);
            }
            finally
            {
                SteamText.Free(keyPtr);
                SteamText.Free(valuePtr);
            }
        }

        internal static string GetLobbyMembersText()
        {
            if (!InLobby || CurrentLobby == 0)
            {
                return "";
            }
            StringBuilder sb = new StringBuilder();
            int count = SteamNative.SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, CurrentLobby);
            for (int i = 0; i < count; i++)
            {
                ulong id = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(
                    matchmaking, CurrentLobby, i);
                string name = GetPlayerName(id);
                if (string.IsNullOrEmpty(name))
                {
                    name = "Player " + (i + 1);
                }
                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(name);
            }
            return sb.ToString();
        }
    }

    internal static class SteamMemory
    {
        internal static unsafe int ReadInt32(IntPtr ptr, int offset)
        {
            return *(int*)((byte*)ptr.ToPointer() + offset);
        }

        internal static unsafe long ReadInt64(IntPtr ptr, int offset)
        {
            return *(long*)((byte*)ptr.ToPointer() + offset);
        }

        internal static unsafe byte ReadByte(IntPtr ptr, int offset)
        {
            return *((byte*)ptr.ToPointer() + offset);
        }
    }

    internal static class SteamText
    {
        internal static IntPtr Alloc(string value)
        {
            if (value == null)
            {
                value = "";
            }
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            IntPtr ptr = Marshal.AllocHGlobal(bytes.Length + 1);
            if (bytes.Length > 0)
            {
                Marshal.Copy(bytes, 0, ptr, bytes.Length);
            }
            Marshal.WriteByte(ptr, bytes.Length, 0);
            return ptr;
        }

        internal static void Free(IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        internal static string Read(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero)
            {
                return "";
            }
            int length = 0;
            while (SteamMemory.ReadByte(ptr, length) != 0)
            {
                length++;
            }
            if (length == 0)
            {
                return "";
            }
            byte[] bytes = new byte[length];
            Marshal.Copy(ptr, bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}


