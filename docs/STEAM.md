# Steam P2P test transport

This document describes the optional Steam transport in DWMP Steam Mod.

## What it is

The mod talks to **`steam_api64.dll`** directly through Valve’s flat C API.
It does not use Steamworks.NET or any managed wrapper.

- `SteamAPI_InitSafe()` initializes Steamworks.
- `SteamAPI_SteamUser_v023()` + `SteamAPI_ISteamUser_GetSteamID()` read the
  local SteamID64.
- `SteamAPI_SteamNetworking_v006()` exposes the legacy P2P API.
- `SendP2PPacket` / `ReadP2PPacket` carry the same framed messages as the TCP
  transport (`4-byte length + 1 type byte + payload`).
- `AllowP2PPacketRelay(true)` lets Valve relay packets when a direct NAT
  connection is not possible.

The app id is taken from `steam_appid.txt` (committed as `480`, Valve’s
**Spacewar** test app). This is a **test transport**, not a public Steamworks
integration.

## Requirements

- Steam is running and signed in on both machines.
- Both players use the same game version (0.0.5 Hotfix1) and the same mod
  build (0.9.16, protocol 20). 0.9.12–0.9.15 use the same protocol and can
  still connect; 0.9.11 uses 19, 0.9.10 uses 18, 0.9.9 uses 17, 0.9.8 uses
  16, 0.9.6/0.9.7 use 15, and 0.9.5 uses 14. Update both machines.
- `steam_api64.dll` and `steam_appid.txt` are next to `DummyWar.exe`.
- Steam friends are **not** required for the public server browser.

`steam_api64.dll` is **not** committed to this repository because it is
proprietary Valve software. Obtain it from:

- a local Steam game that ships `steam_api64.dll`, or
- the Steamworks SDK (Valve partner download).

Do not redistribute `steam_api64.dll` as part of a public product unless your
use complies with Valve’s Steamworks SDK license.

## How to test

1. Start Steam on both PCs and sign in.
2. Launch DummyWar 0.0.5 with the mod.
3. Press `F7`. In **Settings**, switch **Connection** to
   `STEAM P2P (SPACEWAR 480)`.
4. Host: open **Online**, enter a room name and press `CREATE ROOM`. The room
   is published as a public Steam lobby.
5. Client: open **Online**. The room appears in `PUBLIC STEAM SERVERS` within
   a few seconds; click it to join.
6. Host: `LOAD BATTLE FOR BOTH`. Each player builds their own side and presses
   `READY`.
7. Chat is in the **Chat** tab.
8. Voice: hold `N` in battle. Only soldiers near you hear you; the sound is
   attenuated from 2 m to 35 m. Disable it in **Settings**.
   (`V` is the game's camera-view key, so voice uses `N`.)

### Voice chat

- Capture/encode and decode use Valve's `ISteamUser` voice API
  (`StartVoiceRecording`, `GetAvailableVoice`, `GetVoice`,
  `DecompressVoice`); the mod does not ship a codec.
- The host receives a client's compressed packets and plays them locally.
  Clients also send the same packets directly to the other clients over Steam
  P2P, so the host does **not** relay voice. The host's own voice goes to all
  clients.
- Each speaker gets a spatial `AudioSource` attached to their possessed
  soldier; volume falls off logarithmically with distance.
- Push-to-talk is `N`. Voice works only in Steam mode and only during a
  battle. LAN mode has no voice yet.
- If the microphone is muted or Windows denies microphone access, no voice
  packets are produced; the rest of the mod is unaffected.

If the list is empty, press `REFRESH NOW`. The browser also refreshes every
five seconds while you are not in a room. Direct connect by SteamID64 is still
available in `Online → DIRECT CONNECT`; LAN is in `Settings`.

### Death and respawn

- After death the game's native death/revive window plays; a medic can still
  revive the downed soldier.
- Otherwise the player presses `SPAWN` in the mod's **Lobby** tab. The host
  runs the countdown using `RespawnDelay` in `DummyWar_MP.ini` (default
  `10` seconds, range 3–30); the countdown is host-authoritative.
- At the end the host spawns a new soldier at the player's team base,
  replicates it, and the player takes control automatically.
- Works for host and clients in Steam and LAN modes; it uses the mod's own
  spawn path and does not require Steam.
- Not pressing `SPAWN` leaves the player in the spectator/death flow, where
  they can still be revived during the downed window.

### How lobby discovery works

- Host: `ISteamMatchmaking::CreateLobby(k_ELobbyTypePublic, 6)` and lobby data
  keys `game=dummywar`, `protocol`, `name`, `map`, `mode`, `players`, `max`,
  `password`, `owner`.
- Client: `RequestLobbyList` with string filters for `game` and `protocol`,
  then `GetLobbyByIndex` + `GetLobbyData` + `GetLobbyOwner`.
- The client joins the lobby and connects to its owner over the existing
  `ISteamNetworking` P2P transport.
- Lobby call results are polled with `ISteamUtils::IsAPICallCompleted` and
  `GetAPICallResult`; callback struct packing is not required.

If `SteamAPI_Init failed` appears:

- Steam is not running or not signed in;
- `steam_appid.txt` is missing or does not contain `480`;
- `steam_api64.dll` is missing or is a version without the expected exports;
- try installing Spacewar: `steam://install/480`;
- check `dwmp.log` next to `DummyWar.exe`.

## Limitations

- **Two different Steam accounts are required for a real test.** A self-test
  with two local processes on one account can complete the handshake, but
  Steam routes packets by SteamID and large host-to-client messages may be
  delivered to the wrong process. That is not representative of two accounts.
- The legacy P2P API is used; it is simple and works for this mod, but it is
  not the modern `SteamNetworkingSockets` API.
- Voice requires a working Windows microphone, Steam running, and Steam mode.
  It is push-to-talk only; there is no open-mic or separate team radio yet.
- Voice packets use the same connection as gameplay, which is reliable and
  ordered. On a poor connection this can add latency compared with a dedicated
  unreliable voice channel.
- The host is authoritative. There is no dedicated server, matchmaking or
  anti-cheat.
- Respawn is host-authoritative and uses the mod's own spawn logic; there is
  no native CaptureUI deployment menu. Players press `SPAWN` in the **Lobby**
  tab, and the countdown works in both Steam and LAN modes.
- The transport is not encrypted beyond Steam’s P2P/relay handling; play with
  people you trust.
- Spacewar appid 480 is Valve’s test app. Do not use it for piracy, public
  releases, monetization or a commercial product. See
  `THIRD_PARTY_NOTICES.md`.

## LAN instead

Switch **Connection** back to `LAN (TCP)`, host a room and share the LAN IP
(port 47821). For internet play, Radmin VPN / ZeroTier can provide a virtual
LAN. LAN mode does not need Steam or `steam_api64.dll`.
