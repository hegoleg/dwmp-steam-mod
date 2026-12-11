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
        public static extern ulong SteamAPI_ISteamUser_GetSteamID(IntPtr self);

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
