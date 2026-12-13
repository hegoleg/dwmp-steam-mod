# Changelog

## 0.9.22 — global online count for non-member lobbies

- Fixed the global counter showing `1 online` on every PC. Steam's
  `GetLobbyOwner` returns `0` for a lobby the local user has not joined, so
  every other presence lobby was silently dropped. Presence now reads the
  public `owner` metadata first, falls back to `GetLobbyOwner` and the local
  SteamID, counts unresolved lobbies by lobby ID, and deduplicates by owner.
- Added Steam appid diagnostics: logs `Steam appid`, the working directory and
  `steam_appid.txt`; warns when the appid is not 480. Lobby lists are per app
  id, so two PCs on different app ids cannot see each other.
- Room discovery also reads the public `owner` metadata before
  `GetLobbyOwner`, so room owner names/SteamIDs are correct while browsing.
- Added a 128-result cap to the room lobby-list request.
- Protocol stays 20; 0.9.20, 0.9.21 and 0.9.22 clients can play together. A
  fixed client counts old 0.9.21 presence lobbies, but an old client still
  shows `1` until it is updated.

## 0.9.21 — global online presence

- Every running Steam mod instance now creates a small public presence lobby
  (`game=dummywar-presence`, `kind=presence`). It is separate from room
  lobbies, so the server browser stays clean and 0.9.20 clients never see it.
- The Online tab shows only the total number of clients currently running the
  mod (`N online`). No player names or battle state are published.
- Presence is counted every 5 s.
- No wire-protocol change; 0.9.20 and 0.9.21 peers can play together. The
  global count only includes 0.9.21+ clients because older clients do not
  create a presence lobby.

## 0.9.20 — client give-up reaches the host

- A client holding the jump key (Space) on a downed soldier now repeats the
  give-up request every 0.6 s until the host kills that soldier. Previously
  exactly one request was sent, so a single rejection left the stock progress
  bar filling forever.
- The host no longer requires its own `Mortal()` verdict to match the
  client's. Client replica bodies are frozen and do not simulate
  `SupportStrength`, so a soldier could look mortal on the client (prompt and
  bar visible) while the host considered it able to stand and ignored the
  request. The ownership checks are unchanged: only the player's current or
  last controlled soldier can be finished off.
- The host logs received give-up requests, the net id and rejection reasons.
- No wire-protocol change; 0.9.19 and 0.9.20 peers can play together. A
  0.9.20 host also accepts the single give-up request sent by a 0.9.19 client.

## 0.9.19 — fix inverted Steam P2P reliability flag

- Root cause found with the 0.9.18 diagnostics: `SteamPeer.Send` passed
  `IsUnreliable(type)` straight into the `reliable` argument of
  `EnqueueFrame`. The flag was inverted.
- `Scenario`, `FightStarted` and `StartBattle` therefore went out on Steam's
  **unreliable** channel. Those payloads are ~6.8 KB, while Steam's legacy
  unreliable packets are limited to ~1200 bytes, so Steam rejected them and
  the client never received the scenario or the fight start.
- Small messages (`Ready`, `Resync`, `MatchWin`) still arrived, which made the
  connection look alive while the battle state never synchronized.
- Fixed by passing `!IsUnreliable(type)`.
- Expected result: the client's units reach the host, the host's
  `FightStarted` reaches the client, and the battle no longer starts with an
  empty side.
- Protocol stays 20.

## 0.9.18 — diagnostics for the missing FightStarted

- No gameplay or wire-protocol changes. Protocol stays 20.
- The host now logs the `FightStarted` send result (`queued`), revision,
  payload size and client count.
- `SteamPeer` logs `SendP2PPacket` failures for `FightStarted`, `Scenario`,
  `StartBattle`, `BattleReady` and `Ready`, including payload size and remote
  SteamID.
- The client logs receipt of `FightStarted`, `BattleReady` and `Resync`, plus
  the values of `battleActive`, `appliedFightRevision` and `Editor`.
- The host logs ignored `BattleReady` messages with the received revision and
  the announced revision.
- Purpose: determine whether the host fails to send `FightStarted`, Steam P2P
  drops it, or the client receives it and rejects it.

## 0.9.17 — automatic map load via PlayerList

- The host appends a small `host-in-battle + map` hint to `PlayerList`.
  `PlayerList` already arrives during the handshake, so the client can
  auto-load the map even when the larger `StartBattle` message is delayed.
- The host broadcasts `PlayerList` when its editor becomes ready, so a client
  that joined while the host was loading the map auto-loads without pressing
  LOAD MAP.
- Old clients ignore the extra fields; new clients against old hosts simply
  skip the hint. Protocol stays 20.
- The manual LOAD MAP/RESEND MAP buttons remain as a fallback.

## 0.9.16 — handshake retry for flaky Steam P2P

- The client now resends `Hello` every 2 seconds until it receives `Welcome`.
  A lost Hello/Welcome on a fresh Steam P2P session no longer leaves the
  client stuck at "Waiting for the host" with no player list identity.
- Logs "Hello retry: still waiting for Welcome" so a one-way P2P session is
  visible in `dwmp.log`.
- Protocol stays 20; 0.9.12–0.9.15 clients can connect.

## 0.9.15 — client-side LOAD MAP recovery

- Added a **LOAD MAP** button to the client lobby while it is still in the
  main menu. It force-loads the host map and skips a stuck `loading` flag.
- `HandleStartBattle` now logs every received command, clears a `loading`
  flag that was stuck while in `MainMenu`, and loads the map even if the
  roster JSON cannot be applied.
- If `Welcome` is missed, the client identifies itself from `PlayerList`
  (first non-host), so the `(you)` marker and side are no longer stuck on
  the host.
- Protocol stays 20; 0.9.12–0.9.14 clients can connect.

## 0.9.14 — resend the map until the client is in the scene

- The host now retries `StartBattle` every 3 seconds while a connected
  client is still not `SceneReady`. This covers a missed StartBattle, a
  client that connected during a map load, and a host that loaded the map
  before the handshake finished.
- The host's `RESEND SCENARIO` button is now **RESEND MAP** and sends
  `StartBattle` plus the scenario, so a stuck client can be forced into the
  map without restarting.
- The client no longer ignores `StartBattle` forever if a previous load
  never completed: after 10 seconds the load is retried.
- `dwmp.log` is flushed every 2 seconds, so a running host's log can be read
  without closing the game.
- Protocol stays 20; 0.9.12/0.9.13 clients can connect.

## 0.9.13 — clients no longer wait in the menu

- Fixed the host/client deadlock when the client connected while the host was
  still loading the battle map: `SendWelcome` skipped `StartBattle` because
  the host editor was not ready, and the host then waited for `SceneReady`
  forever. When the host editor becomes ready it now sends `StartBattle` to
  every connected client that has not loaded the map yet.
- Protocol stays 20; 0.9.12 clients can connect, but both machines should
  update for the fix.

## 0.9.12 — chunked snapshots, smoother movement, less GC

- Snapshots are split into 1000-byte chunks and sent as Steam unreliable
  no-delay packets; the receiver reassembles them. One lost chunk costs only
  that snapshot, not every later snapshot, so the reliable-channel
  head-of-line stalls that caused micro-freezes are gone.
- Replicated parts use velocity extrapolation and smoother easing, so 20 Hz
  snapshots no longer look like 50 ms steps. The local player eases faster;
  remote/dead units stay smoother. Respawn/vehicle/phase changes reset
  prediction.
- Snapshot serialization/deserialization reuses buffers, lists and
  `UnitState` objects. Host allocations drop by roughly 85% and client
  per-snapshot allocations are near zero after warm-up.
- `dwmp.log` is capped at 8 MB and truncated instead of growing forever.
- Protocol version 20; 0.9.11 clients are not compatible.

## 0.9.11 — snapshots fit Steam's P2P transport

- Root cause of the endless "the battle is still synchronizing": Steam's
  legacy P2P **unreliable** packets are limited to 1200 bytes, but a snapshot
  is several KB. Since 0.9.8 the snapshots were sent unreliably, so Steam
  rejected them and the host retried them forever.
- Snapshots are back on the **reliable** Steam channel (Steam fragments and
  reassembles them). Input, voice and ping remain unreliable no-delay, so a
  lost input packet still cannot block movement.
- Snapshot objects remain isolated per unit/vehicle/world object, and the
  host still starts sending after 5 s even if a client has not acknowledged.
- Protocol version 19; 0.9.10 clients are not compatible.

## 0.9.10 — snapshots start even when a client is slow

- The host no longer waits forever for every client to acknowledge
  `BattleReady`: after 5 s it starts sending descriptors and snapshots anyway.
  A slow or half-broken client can no longer freeze the whole session.
- Snapshot serialization is isolated per unit, per vehicle and for world
  objects. A single destroyed grenade/rocket/drone or odd ragdoll part no
  longer aborts the whole snapshot and leaves clients at "synchronizing".
  The failing object is logged and skipped; the rest keeps syncing.
- Starting a battle no longer leaves `hadLivingPossession` set, so the client
  no longer opens the respawn panel and asks to spawn while still alive.
- Protocol version 18; 0.9.9 clients are not compatible.

## 0.9.9 — battle synchronization recovery

- Fixed clients getting stuck as `OBSERVER` with "Cannot take that soldier:
  the battle is still synchronizing" while snapshots never started.
- The client now retries `BattleReady` every 2 s until replicas are ready.
- If a scene-ready client still has not acknowledged after 5 s, the host
  resends the current `FightStarted` and a new `Resync` request; the client
  answers with the revision it actually applied.
- `lastSnapshotTime` is reset at battle start, so a snapshot from an older
  host session can no longer make every new snapshot look stale.
- Protocol version 17; 0.9.8 clients are not compatible.

## 0.9.8 — respawn identity, give up, lower latency

- Respawn keeps the same soldier: the host stores the last loadout, name,
  role and side per player and spawns that description again. The sandbox
  fight path does not fill `RosterIndex`, so the old roster-slot approach
  always fell back to slot 0 (the wrong soldier).
- A client who is downed can now give up: holding the jump key for 1.5 s sends
  the unit id to the host, which validates ownership and kills that soldier
  authoritatively. The old path only killed the client-side replica.
- Movement input, snapshots, voice and ping/pong now use Steam's unreliable
  no-delay channel instead of the reliable retransmit queue. This removes the
  bursts of stale input after a network hitch that made the game feel laggy.
- The log writer stays open and flushes in batches; `Verbose=True` no longer
  opens the log file for every packet (60 input packets per second).
- Protocol version 16; 0.9.7 clients are not compatible.

## 0.9.7 — startup update check

- On startup the mod fetches a small `version.txt` from the public GitHub
  repository and compares it with the local version.
- If a newer version exists, the window shows an `UPDATE <version>` button;
  clicking it opens the Google Drive folder with `DWMP-Steam-Mod-latest.zip`.
- The status bar and chat receive an update notice with the download link.
- A protocol mismatch during a join now includes the latest version and the
  download link, so an older client gets a clear “update the mod” message.
- `CheckUpdates=True` in `DummyWar_MP.ini`; the check is silent if the network
  is unavailable.
- Protocol stays 15, so 0.9.6 and 0.9.7 can still connect; the prompt is for
  feature updates.

## 0.9.6 — direct voice mesh

- Voice no longer goes through the host as a relay. Each client sends its
  compressed voice directly to the host and to the other clients over Steam
  P2P; the host only sends its own voice.
- The host shares the SteamID of each lobby member in a `VoicePeers` message;
  clients create direct voice sessions with each other.
- Host voice relay code removed; this reduces host upload/CPU load in
  six-player sessions.
- Protocol version 15; 0.9.5 clients are not compatible.

## 0.9.5 - manual respawn with host countdown

- Replaces 0.9.4 auto-possession with a manual, host-timed respawn.
- Death keeps the native downed/revive window: a medic can still revive the
  soldier, and the player stays in the death/spectator flow until choosing to
  respawn.
- New `SPAWN` button in the mod's **Lobby** tab starts a respawn countdown.
- The host sets the delay with `RespawnDelay` in `DummyWar_MP.ini` (default
  `10` seconds, range 3–30); the countdown is host-authoritative.
- When the countdown ends, the host spawns a new soldier at the player's team
  base, replicates it, and the player takes control automatically.
- Works for host and clients in Steam and LAN modes; the mod uses its own spawn
  path, so there is no Steam-only requirement.
- If the player does not press `SPAWN`, they stay in the spectator/death flow
  and can still be revived during the downed window.
- Protocol version 14; the 0.9.4 package (protocol 13) is not compatible.

## 0.9.4 — proximity voice chat and death auto-respawn

- Push-to-talk voice on `N` during a battle (`V` is the game's camera-view
  key, so it is not used).
- After the controlled soldier dies, auto-possession schedules another living
  soldier of the same side after about 1.2 s; no manual `F5` is required.
- Uses Steam Voice: Steam captures and compresses the microphone; the mod
  sends the compressed packets over the existing P2P transport and decodes
  them on the receiving side.
- Voice is positional: an `AudioSource` is placed on the speaker's soldier,
  with logarithmic attenuation from 2 m to 35 m, so only nearby players hear
  it.
- Host relays client voice to the other clients; the host's own voice is sent
  to everyone.
- Voice chat can be disabled in `Settings`; the setting is stored in
  `DummyWar_MP.ini` as `VoiceChat=`.
- LAN mode has no voice yet (Steam Voice requires the Steam transport).
- Protocol version 13 (0.9.2 clients are not compatible).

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
