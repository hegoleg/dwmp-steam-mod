# Changelog

## 0.9.2 — public server browser and compact UI

- New compact window with `Online / Lobby / Chat / Settings` tabs; it no
  longer takes over the whole screen.
- Hosts publish a **public Steam lobby** (up to six players).
- `Online` lists public rooms with name, map, mode and player count; click a
  room to join. No friend request is needed.
- Lobby discovery uses Steam matchmaking call polling
  (`ISteamUtils::GetAPICallResult`), so it does not depend on callback ABI
  packing.
- Joining a room reads the owner SteamID64 and connects over the existing
  Steam P2P transport; lobby members are pre-accepted.
- Direct SteamID64 connect and LAN remain as fallbacks.
- Chat moved to its own tab; settings (name, connection, SteamID64) moved to
  `Settings`.
- Disconnect now leaves the Steam lobby, and the host refreshes player counts
  when someone leaves.
- Added `SkipBoot=True` test option.

## 0.9.1 — Steam P2P test transport

- Optional Steam P2P transport using `steam_api64.dll` and Spacewar appid 480.
- Direct flat-API bindings (`SteamAPI_InitSafe`,
  `ISteamNetworking_v006`, `ISteamUser_v023`); no managed Steamworks wrapper.
- `Connection` toggle in the F7 panel: `LAN (TCP)` / `STEAM P2P (SPACEWAR 480)`.
- Host displays its SteamID64; clients join by SteamID64.
- Steam relay enabled for NAT traversal.
- READY now also confirms the scene is loaded, so a lost `SceneReady` packet
  cannot block the battle.
- LAN mode retained and tested after the transport refactor.

## 0.9.0 — multi-client and lobby

- One host + up to five clients (six players).
- Per-client sessions: name, side, readiness, controlled soldier, input.
- Lobby: player list, sides, readiness, kick, chat.
- Per-client possession and input routing.
- Scenario merge: several clients can build the same side without wiping each
  other.
- UI: `PLAYERS & CHAT` panel, chat input, connection toggle, player list.
- UI sorting order raised above the game’s main-menu overlay.
- Protocol version 12.

## 0.8.3 — upstream DWMP

- Base: DWMP — DummyWar Multiplayer by iwannabeaskel.
- 1 host + 1 client; LAN/Radmin TCP; Kill All / Capture Points; vehicles and
  drones; shared scenario editor.
- Upstream repository: https://github.com/IWANNABEASKEL/DummyWar-Multiplayer
