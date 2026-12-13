# DWMP Steam Mod

A fork of **DWMP — DummyWar Multiplayer** for **DummyWar Alpha 0.0.5 Hotfix1**,
with 4–6 player sessions, a lobby/chat, and an optional **Steam P2P** test
transport (Spacewar appid 480).

> **Status: public with permission.**
> The upstream author **iwannabeaskel** granted permission to publish this
> fork in a Discord DM (11–12 December 2026), confirming authorship and saying
> «используй как хочешь» (“use it however you want”). The upstream DWMP code
> still has no separate open-source license and remains “all rights reserved”;
> this permission does not grant third parties a license to reuse the upstream
> code outside this fork. See [`NOTICE.md`](NOTICE.md) and
> [`PERMISSION.md`](PERMISSION.md).

## Features

- one host + up to **five clients** (six players total);
- compact tabbed window (`Online / Lobby / Chat / Settings`) instead of a
  full-screen panel;
- **public Steam lobby browser**: rooms are listed automatically, no friend
  request needed;
- **global online count**: the Online tab shows how many clients are currently
  running the mod, even when they are not in a room (no names or battle state);
- direct SteamID64 join and LAN remain as fallbacks;
- lobby: player list, sides, readiness, kick, chat;
- **proximity voice chat** on Steam: hold `N` in battle, only players near
  your soldier hear you, volume falls off with distance;
- startup update check: if a newer version is published, the window shows an
  `UPDATE` button with a link to the download folder;
- death/respawn: a downed soldier can still be revived by a medic; press
  `SPAWN` in the **Lobby** tab to start a host-controlled respawn countdown;
- each client controls its own soldier;
- several clients can build and play on the same side;
- scenario merge: a new client does not wipe units placed by another client;
- LAN transport (TCP, port 47821);
- optional **Steam P2P** transport using `steam_api64.dll` and Spacewar appid
  480 — private test only, not a public Steamworks integration;
- the original Kill All / Capture Points modes and the sandbox editor.

## Requirements

- Windows 10/11 x64;
- **DummyWar Alpha 0.0.5 Hotfix1** (the free demo is enough);
- .NET SDK 8 to build;
- for Steam mode: Steam running and signed in. Spacewar (appid 480) may not
  need to be installed; if `SteamAPI_Init` fails, install it with
  `steam://install/480`.

## Build

```powershell
scripts/build.ps1 -GameDir "C:\Games\DummyWar Alpha 0.0.5 Hotfix1"
```

The output is:

```
mod/DummyWar.Multiplayer/bin/Release/net472/DummyWar.Multiplayer.dll
```

The project references the game’s `DummyWar_Data/Managed` assemblies and does
not use NuGet packages. See [`BUILD.md`](BUILD.md).

## Install (0.0.5)

1. Copy `DummyWar.Multiplayer.dll` into the game folder next to `DummyWar.exe`.
2. Add Doorstop (`winhttp.dll`, `doorstop_config.ini`) from
   [UnityDoorstop](https://github.com/NeighTools/UnityDoorstop) (LGPL-2.1).
3. Run `DummyWar.exe --doorstop-enabled true` (or the provided
   `packaging/DummyWar_MP.bat`).
4. Press `F7` in game.

For Steam mode, also copy `steam_api64.dll` and `steam_appid.txt` (480) next to
`DummyWar.exe`. `steam_api64.dll` is **not** committed to this repository; get
it from a local Steam installation or the Steamworks SDK. See
[`docs/STEAM.md`](docs/STEAM.md).

## Steam P2P and public rooms

1. Start Steam and sign in.
2. In the F7 window open **Settings** and switch **Connection** to
   `STEAM P2P (SPACEWAR 480)`.
3. Host: open **Online**, enter a room name and press `CREATE ROOM`. The room
   is published as a **public Steam lobby**.
4. Clients: open **Online**. Public rooms appear in `PUBLIC STEAM SERVERS`
   within a few seconds; click a room to join. No friend request is required.
5. Host: `LOAD BATTLE FOR BOTH`; everyone builds their side and presses
   `READY`.
6. Chat: open the **Chat** tab, type a message and press Enter.
7. Voice: hold `N` during a battle. Voice is positional — nearby soldiers
   hear you, distant ones do not. Voice can be disabled in **Settings**.
8. Death/respawn: if you go down, a medic can still revive you. Otherwise press
   `SPAWN` in **Lobby**; after the host's countdown you spawn at your team base.

> Voice uses Steam Voice and the Steam transport. LAN mode has no voice yet.
> Clients send voice directly to each other; the host is not a voice relay.

Fallbacks:

- **Direct connect** on the Online tab with the host's SteamID64, if lobby
  discovery is unavailable.
- **LAN (TCP)**: switch Connection to LAN in Settings and exchange the host IP.

Room discovery uses Steam matchmaking (appid 480) and filters rooms by the mod
protocol, so incompatible builds are not listed. The transport still uses the
same Steam P2P session; the lobby only tells the client which SteamID to
connect to.

Steam P2P requires two **different** Steam accounts. A self-test on one account
can connect two local processes for UI checks, but Steam routes some
host-to-client packets ambiguously; that is not a valid end-to-end test.

> Spacewar appid 480 is Valve’s test application. Use it only for a private
> test with the free 0.0.5 demo. Do not use it for piracy, public releases or
> commercial products. See `docs/STEAM.md` and `THIRD_PARTY_NOTICES.md`.

## Death and respawn

1. When your soldier goes down, the game’s native death/revive window plays; a
   medic can still revive you during it.
2. If you are not revived, open the **Lobby** tab and press `SPAWN`.
3. A countdown starts. The host controls its length with `RespawnDelay` in
   `DummyWar_MP.ini` (default `10` seconds, range 3–30).
4. When it ends, the host spawns a new soldier at your team base, replicates
   it, and you take control automatically.

The countdown is host-authoritative and uses the mod’s own spawn path, so it
works for host and clients in both Steam and LAN modes. If you do not press
`SPAWN`, you stay in the spectator/death flow and can still be revived while
downed.

## License

The **original modifications** are MIT-licensed (see [`LICENSE`](LICENSE)).
The upstream DWMP base is **not** covered by that MIT grant: it remains
“all rights reserved” by iwannabeaskel. The upstream author granted permission
to publish this fork with attribution (see [`PERMISSION.md`](PERMISSION.md));
that permission does not give third parties a separate license to reuse the
upstream code. Third-party components are listed in
[`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).

## Credits

- **hego (hegoleg)** — original modifications, fork and maintenance.
- **DWMP — DummyWar Multiplayer** by
  [iwannabeaskel](https://github.com/IWANNABEASKEL/DummyWar-Multiplayer) —
  the upstream base. No license file; used with attribution.
- **UnityDoorstop** by NeighTools — LGPL-2.1.
- **Steamworks SDK / `steam_api64.dll`** — Valve Corporation; proprietary.
- **DummyWar** — Smiling Snail Studios / GuFugu. This repository contains no
  game files.

See [`AUTHORS.md`](AUTHORS.md) for the full list. This is an unofficial mod.
It is not affiliated with or endorsed by Smiling Snail Studios.
