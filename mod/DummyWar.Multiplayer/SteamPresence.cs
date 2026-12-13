using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    internal sealed class OnlinePlayer
    {
        public ulong SteamId;
        public ulong LobbyId;
        public bool IsSelf => SteamId != 0 && SteamId == SteamTransport.LocalSteamId;
    }

    /// <summary>
    /// One small public presence lobby per running mod. The Online tab only
    /// needs the number of these lobbies; the public `owner` metadata is used
    /// to count each client once. No player names or battle state are
    /// published. The lobby uses a separate `game` value, so the room browser
    /// and older clients never see it.
    /// </summary>
    internal static class SteamPresence
    {
        private const int LobbyTypePublic = 2;
        private const int LobbyComparisonEqual = 0;
        private const int LobbyDistanceWorldwide = 3;
        private const int ResultOk = 1;
        private const int PresenceMaxMembers = 2;

        private static ulong presenceLobby;
        private static ulong pendingCreateCall;
        private static ulong pendingListCall;
        private static bool creating;
        private static bool searching;
        private static bool filterLogged;
        private static float nextInitAt;
        private static float nextCreateAt;
        private static float nextListAt;
        private static string lastListSummary = "";
        private static string status = "Online presence is off";

        internal static readonly List<OnlinePlayer> Players = new List<OnlinePlayer>();
        internal static bool Online => presenceLobby != 0;
        internal static bool Searching => searching;
        internal static bool ListBusy => pendingListCall != 0 || searching;
        internal static string Status => status;

        internal static int OnlineCount
        {
            get
            {
                int count = Players.Count;
                if (SteamLobby.Ready && !HasSelf())
                {
                    count++;
                }
                return count;
            }
        }

        private static bool HasSelf()
        {
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].IsSelf)
                {
                    return true;
                }
            }
            return false;
        }

        internal static void Tick()
        {
            if (!SteamLobby.Ready)
            {
                if (Time.unscaledTime >= nextInitAt)
                {
                    nextInitAt = Time.unscaledTime + 2f;
                    SteamLobby.Init();
                }
                return;
            }
            PollCreate();
            PollList();
            if (presenceLobby == 0 && !creating && Time.unscaledTime >= nextCreateAt)
            {
                nextCreateAt = Time.unscaledTime + 10f;
                Create();
            }
            if (Time.unscaledTime >= nextListAt)
            {
                nextListAt = Time.unscaledTime + 5f;
                RequestList();
            }
        }

        private static void Create()
        {
            if (!SteamLobby.Ready || presenceLobby != 0 || creating)
            {
                return;
            }
            creating = true;
            status = "Creating online presence...";
            try
            {
                ulong call = SteamNative.SteamAPI_ISteamMatchmaking_CreateLobby(
                    SteamLobby.Matchmaking, LobbyTypePublic, PresenceMaxMembers);
                if (call == 0)
                {
                    creating = false;
                    status = "Could not create online presence.";
                    Plugin.Warn("Presence lobby create call failed.");
                    return;
                }
                pendingCreateCall = call;
                Plugin.Info("Creating Steam presence lobby...");
            }
            catch (Exception ex)
            {
                creating = false;
                status = "Could not create online presence.";
                Plugin.Warn("Presence lobby create failed: " + ex.Message);
            }
        }

        private static void PollCreate()
        {
            if (pendingCreateCall == 0 || SteamLobby.Utils == IntPtr.Zero)
            {
                return;
            }
            byte failed;
            if (!SteamNative.SteamAPI_ISteamUtils_IsAPICallCompleted(
                    SteamLobby.Utils, pendingCreateCall, out failed))
            {
                return;
            }
            IntPtr buffer = Marshal.AllocHGlobal(64);
            try
            {
                byte callFailed;
                bool ok = SteamNative.SteamAPI_ISteamUtils_GetAPICallResult(
                    SteamLobby.Utils, pendingCreateCall, buffer, 64, 513, out callFailed);
                pendingCreateCall = 0;
                creating = false;
                if (!ok)
                {
                    status = "Online presence result is unavailable.";
                    Plugin.Warn("Presence LobbyCreated result unavailable, failed=" + callFailed);
                    return;
                }
                int result = SteamMemory.ReadInt32(buffer, 0);
                ulong lobby = (ulong)SteamMemory.ReadInt64(buffer, 8);
                Plugin.Info("Presence LobbyCreated result=" + result + " lobby=" + lobby);
                if (result != ResultOk || lobby == 0)
                {
                    status = "Online presence failed (code " + result + ").";
                    nextCreateAt = Time.unscaledTime + 15f;
                    return;
                }
                presenceLobby = lobby;
                status = "Online";
                UpdateData();
                bool joinable = SteamNative.SteamAPI_ISteamMatchmaking_SetLobbyJoinable(
                    SteamLobby.Matchmaking, presenceLobby, true);
                Plugin.Info("Steam presence lobby ready: " + lobby);
                Plugin.Info("Presence lobby data: " + DescribeLobby(presenceLobby)
                    + " joinable=" + joinable + ".");
            }
            catch (Exception ex)
            {
                pendingCreateCall = 0;
                creating = false;
                status = "Online presence failed.";
                Plugin.Warn("Presence PollCreate failed: " + ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void UpdateData()
        {
            if (presenceLobby == 0)
            {
                return;
            }
            SetData("game", "dummywar-presence");
            SetData("kind", "presence");
            SetData("name", "DummyWar");
            SetData("players", "1");
            SetData("max", PresenceMaxMembers.ToString());
            SetData("protocol", MultiplayerManager.ProtocolVersion.ToString());
            SetData("owner", SteamTransport.LocalSteamId.ToString());
        }

        private static bool RequestList()
        {
            if (!SteamLobby.Ready || searching || SteamLobby.ListBusy)
            {
                return false;
            }
            if (!filterLogged)
            {
                filterLogged = true;
                Plugin.Info("Presence list filter: game=dummywar-presence protocol="
                    + MultiplayerManager.ProtocolVersion + " slots>=1 distance=worldwide.");
            }
            try
            {
                IntPtr gameKey = SteamText.Alloc("game");
                IntPtr gameValue = SteamText.Alloc("dummywar-presence");
                IntPtr protocolKey = SteamText.Alloc("protocol");
                IntPtr protocolValue = SteamText.Alloc(MultiplayerManager.ProtocolVersion.ToString());
                try
                {
                    SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(
                        SteamLobby.Matchmaking, gameKey, gameValue, LobbyComparisonEqual);
                    SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(
                        SteamLobby.Matchmaking, protocolKey, protocolValue, LobbyComparisonEqual);
                }
                finally
                {
                    SteamText.Free(gameKey);
                    SteamText.Free(gameValue);
                    SteamText.Free(protocolKey);
                    SteamText.Free(protocolValue);
                }
                SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(
                    SteamLobby.Matchmaking, 1);
                SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(
                    SteamLobby.Matchmaking, LobbyDistanceWorldwide);
                SteamNative.SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter(
                    SteamLobby.Matchmaking, 128);
                ulong call = SteamNative.SteamAPI_ISteamMatchmaking_RequestLobbyList(
                    SteamLobby.Matchmaking);
                if (call == 0)
                {
                    status = "Could not request the online player count.";
                    return false;
                }
                pendingListCall = call;
                searching = true;
                status = "Counting online players...";
                return true;
            }
            catch (Exception ex)
            {
                searching = false;
                status = "Online player count failed.";
                Plugin.Warn("Presence RequestLobbyList failed: " + ex.Message);
                return false;
            }
        }

        private static void PollList()
        {
            if (pendingListCall == 0 || SteamLobby.Utils == IntPtr.Zero)
            {
                return;
            }
            byte failed;
            if (!SteamNative.SteamAPI_ISteamUtils_IsAPICallCompleted(
                    SteamLobby.Utils, pendingListCall, out failed))
            {
                return;
            }
            IntPtr buffer = Marshal.AllocHGlobal(64);
            try
            {
                byte callFailed;
                bool ok = SteamNative.SteamAPI_ISteamUtils_GetAPICallResult(
                    SteamLobby.Utils, pendingListCall, buffer, 64, 510, out callFailed);
                pendingListCall = 0;
                searching = false;
                if (!ok)
                {
                    status = "Online player count is unavailable.";
                    Plugin.Warn("Presence LobbyMatchList result unavailable, failed=" + callFailed);
                    return;
                }
                uint count = (uint)SteamMemory.ReadInt32(buffer, 0);
                Players.Clear();
                int resolved = 0;
                int unresolved = 0;
                StringBuilder summary = new StringBuilder();
                int limit = count < 128 ? (int)count : 128;
                for (int i = 0; i < limit; i++)
                {
                    ulong id = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyByIndex(
                        SteamLobby.Matchmaking, i);
                    if (id == 0)
                    {
                        continue;
                    }

                    string game = GetData(id, "game");
                    string kind = GetData(id, "kind");
                    string protocol = GetData(id, "protocol");
                    string ownerText = GetData(id, "owner");
                    string playersText = GetData(id, "players");
                    string maxText = GetData(id, "max");
                    ulong ownerApi = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyOwner(
                        SteamLobby.Matchmaking, id);

                    // GetLobbyOwner is documented to return an invalid id when
                    // the local user is not a member of that lobby. Presence
                    // lobbies are published metadata, not joined lobbies, so
                    // the public `owner` key is the authoritative identity.
                    ulong owner = 0;
                    if (!string.IsNullOrEmpty(ownerText))
                    {
                        ulong.TryParse(ownerText, out owner);
                    }
                    if (owner == 0 && id == presenceLobby)
                    {
                        owner = SteamTransport.LocalSteamId;
                    }
                    if (owner == 0)
                    {
                        owner = ownerApi;
                    }

                    if (summary.Length > 0)
                    {
                        summary.Append(" | ");
                    }
                    summary.Append("id=").Append(id)
                        .Append(" game=").Append(Field(game))
                        .Append(" kind=").Append(Field(kind))
                        .Append(" protocol=").Append(Field(protocol))
                        .Append(" ownerMeta=").Append(Field(ownerText))
                        .Append(" ownerApi=").Append(ownerApi == 0 ? "none" : ownerApi.ToString())
                        .Append(" players=").Append(Field(playersText))
                        .Append(" max=").Append(Field(maxText));

                    if (ContainsPlayer(owner, id))
                    {
                        continue;
                    }
                    Players.Add(new OnlinePlayer { SteamId = owner, LobbyId = id });
                    if (owner != 0)
                    {
                        resolved++;
                    }
                    else
                    {
                        unresolved++;
                    }
                    // Metadata can lag the list on the first poll. Ask for the
                    // details so the next poll can resolve the owner; the
                    // lobby itself still counts as one online player now.
                    SteamNative.SteamAPI_ISteamMatchmaking_RequestLobbyData(
                        SteamLobby.Matchmaking, id);
                }
                int online = OnlineCount;
                status = online <= 0
                    ? "No players online."
                    : online + " player(s) online.";
                Plugin.Info("Presence list: " + count + " lobby(s) from Steam.");
                string summaryText = summary.Length == 0 ? "none" : summary.ToString();
                if (summaryText != lastListSummary)
                {
                    lastListSummary = summaryText;
                    Plugin.Info("Presence lobbies: " + summaryText);
                }
                Plugin.Info("Presence count: " + online + " player(s). self="
                    + (HasSelf() ? 1 : 0) + " matched=" + Players.Count
                    + " resolved=" + resolved + " unresolved=" + unresolved + ".");
            }
            catch (Exception ex)
            {
                pendingListCall = 0;
                searching = false;
                status = "Online player count failed.";
                Plugin.Warn("Presence PollList failed: " + ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static bool ContainsPlayer(ulong owner, ulong lobby)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                OnlinePlayer player = Players[i];
                if (owner != 0)
                {
                    if (player.SteamId == owner)
                    {
                        return true;
                    }
                }
                else if (player.SteamId == 0 && player.LobbyId == lobby)
                {
                    return true;
                }
            }
            return false;
        }

        private static string Field(string value)
        {
            return string.IsNullOrEmpty(value) ? "-" : value;
        }

        private static string DescribeLobby(ulong lobby)
        {
            if (lobby == 0)
            {
                return "none";
            }
            return "id=" + lobby
                + " game=" + Field(GetData(lobby, "game"))
                + " kind=" + Field(GetData(lobby, "kind"))
                + " protocol=" + Field(GetData(lobby, "protocol"))
                + " owner=" + Field(GetData(lobby, "owner"))
                + " players=" + Field(GetData(lobby, "players"))
                + " max=" + Field(GetData(lobby, "max"));
        }

        private static string GetData(ulong lobby, string key)
        {
            IntPtr keyPtr = SteamText.Alloc(key);
            try
            {
                IntPtr valuePtr = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyData(
                    SteamLobby.Matchmaking, lobby, keyPtr);
                return SteamText.Read(valuePtr);
            }
            catch
            {
                return "";
            }
            finally
            {
                SteamText.Free(keyPtr);
            }
        }

        private static void SetData(string key, string value)
        {
            if (presenceLobby == 0)
            {
                return;
            }
            IntPtr keyPtr = SteamText.Alloc(key);
            IntPtr valuePtr = SteamText.Alloc(value ?? "");
            try
            {
                SteamNative.SteamAPI_ISteamMatchmaking_SetLobbyData(
                    SteamLobby.Matchmaking, presenceLobby, keyPtr, valuePtr);
            }
            finally
            {
                SteamText.Free(keyPtr);
                SteamText.Free(valuePtr);
            }
        }

        internal static void Leave()
        {
            if (presenceLobby != 0 && SteamLobby.Ready)
            {
                try
                {
                    SteamNative.SteamAPI_ISteamMatchmaking_LeaveLobby(
                        SteamLobby.Matchmaking, presenceLobby);
                }
                catch
                {
                }
            }
            presenceLobby = 0;
            pendingCreateCall = 0;
            pendingListCall = 0;
            creating = false;
            searching = false;
            Players.Clear();
            lastListSummary = "";
            status = "Online presence is off";
        }
    }
}
