using System;
using System.Runtime.InteropServices;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// Minimal flat-API bindings for the Steamworks SDK shipped in steam_api64.dll.
    /// We deliberately avoid Steamworks.NET here: the game's Mono profile has no
    /// netstandard facades, while the flat C API is stable and self-contained.
    /// </summary>
    internal static class SteamNative
    {
        private const string Lib = "steam_api64";

        [DllImport(Lib, EntryPoint = "SteamAPI_InitSafe", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_Init();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_RunCallbacks();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_Shutdown();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_SteamUser_v023();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_SteamFriends_v017();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SteamAPI_ISteamFriends_GetFriendCount(IntPtr self, int friendFlags);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamFriends_GetFriendByIndex(IntPtr self, int index, int friendFlags);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_ISteamFriends_GetPersonaName(IntPtr self);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_ISteamFriends_GetPlayerNickname(IntPtr self, ulong steamId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_SteamMatchmaking_v009();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamMatchmaking_CreateLobby(IntPtr self, int lobbyType, int maxMembers);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamMatchmaking_JoinLobby(IntPtr self, ulong lobbyId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamMatchmaking_LeaveLobby(IntPtr self, ulong lobbyId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamMatchmaking_RequestLobbyList(IntPtr self);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyByIndex(IntPtr self, int index);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(IntPtr self, ulong lobbyId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(IntPtr self, ulong lobbyId, int member);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyOwner(IntPtr self, ulong lobbyId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamMatchmaking_SetLobbyData(IntPtr self, ulong lobbyId, IntPtr key, IntPtr value);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyData(IntPtr self, ulong lobbyId, IntPtr key);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamMatchmaking_RequestLobbyData(IntPtr self, ulong lobbyId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(
            IntPtr self, IntPtr key, IntPtr value, int comparison);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(IntPtr self, int slots);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(IntPtr self, int filter);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter(
            IntPtr self, int maxResults);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_SteamUtils_v010();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint SteamAPI_ISteamUtils_GetAppID(IntPtr self);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_SteamHTTP_v003();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint SteamAPI_ISteamHTTP_CreateHTTPRequest(IntPtr self, int method, IntPtr url);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamHTTP_SendHTTPRequest(IntPtr self, uint request, out ulong call);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamHTTP_GetHTTPResponseBodySize(IntPtr self, uint request, out uint size);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamHTTP_GetHTTPResponseBodyData(IntPtr self, uint request, byte[] data, uint size);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamHTTP_ReleaseHTTPRequest(IntPtr self, uint request);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamUtils_IsAPICallCompleted(
            IntPtr self, ulong apiCall, out byte failed);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamUtils_GetAPICallResult(
            IntPtr self, ulong apiCall, IntPtr result, int resultSize, int expectedCallback, out byte failed);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamMatchmaking_SetLobbyJoinable(IntPtr self, ulong lobbyId, [MarshalAs(UnmanagedType.I1)] bool joinable);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamMatchmaking_SetLobbyType(IntPtr self, ulong lobbyId, int lobbyType);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong SteamAPI_ISteamUser_GetSteamID(IntPtr self);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_ISteamUser_StartVoiceRecording(IntPtr self);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_ISteamUser_StopVoiceRecording(IntPtr self);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SteamAPI_ISteamUser_GetAvailableVoice(
            IntPtr self, out uint compressedBytes, IntPtr uncompressedBytes, uint desiredRate);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SteamAPI_ISteamUser_GetVoice(
            IntPtr self,
            [MarshalAs(UnmanagedType.I1)] bool wantCompressed,
            IntPtr destBuffer,
            uint destBufferSize,
            out uint bytesWritten,
            [MarshalAs(UnmanagedType.I1)] bool wantUncompressed,
            IntPtr uncompressedDestBuffer,
            uint uncompressedBufferSize,
            out uint uncompressedBytesWritten,
            uint uncompressedDesiredRate);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SteamAPI_ISteamUser_DecompressVoice(
            IntPtr self,
            IntPtr compressed,
            uint compressedBytes,
            IntPtr destBuffer,
            uint destBufferSize,
            out uint bytesWritten,
            uint desiredSampleRate);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SteamAPI_SteamNetworking_v006();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworking_AllowP2PPacketRelay(IntPtr self, [MarshalAs(UnmanagedType.I1)] bool allow);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(IntPtr self, ulong steamIdRemote);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworking_CloseP2PSessionWithUser(IntPtr self, ulong steamIdRemote);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworking_SendP2PPacket(
            IntPtr self, ulong steamIdRemote, byte[] data, uint size, int sendType, int channel);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworking_IsP2PPacketAvailable(
            IntPtr self, out uint messageSize, int channel);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworking_ReadP2PPacket(
            IntPtr self, byte[] destination, uint destinationSize, out uint messageSize, out ulong steamIdRemote, int channel);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_RegisterCallback(IntPtr callback, int callbackId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SteamAPI_UnregisterCallback(IntPtr callback);
    }
}
