# Third-party notices

This package contains or depends on the following third-party components.
They are **not** covered by the MIT license in `LICENSE` unless explicitly
stated.

## 1. DWMP — DummyWar Multiplayer

- Author: iwannabeaskel
- Source: https://github.com/IWANNABEASKEL/DummyWar-Multiplayer
- License: **none** (no LICENSE file in the upstream repository).
- Status here: used as the base for a derivative work, published with the
  author's permission (Discord, 11–12 December 2026; «используй как хочешь»).
  All rights to the upstream code remain with the author. This package does not
  grant a separate license to the upstream code. See `NOTICE.md`,
  `PERMISSION.md` and `PERMISSION_REQUEST.md`.

## 2. UnityDoorstop (Doorstop / winhttp.dll)

- Project: https://github.com/NeighTools/UnityDoorstop
- License: **LGPL-2.1** (GNU Lesser General Public License v2.1).
- Files in this package: `winhttp.dll`, `doorstop_config.ini`,
  `DummyWar_MP.bat` (loader configuration/script).
- The LGPL license text is available at:
  https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html
- Doorstop is loaded as a separate library; you may replace it with your own
  compatible build. The mod’s source is provided in the project repository so
  the combined work can be relinked/rebuilt as required by the LGPL.

## 3. Steamworks SDK / steam_api64.dll

- Vendor: Valve Corporation
- File in this package: `steam_api64.dll`
- License: proprietary **Steamworks SDK License Agreement**; not open source.
- The DLL is included only for the optional private Steam P2P test transport.
  Do not redistribute it as part of a public/commercial product unless your
  use complies with Valve’s Steamworks terms.
- More information: https://partner.steamgames.com/steamworks/
- `steam_appid.txt` contains `480` (Valve’s **Spacewar** test app). Spacewar is
  a test application for Steamworks; using appid 480 for a public product is
  not an official Steamworks integration and may violate Valve’s terms.

## 4. DummyWar game

- Game: **DummyWar** © Smiling Snail Studios / GuFugu.
- The game itself and its assets are **not** included in this package.
- Use of the game is governed by its EULA:
  https://www.dummywar.dev/eula
- This mod is unofficial and targets the old **0.0.5 Hotfix1** build. The
  official 0.0.6 mod catalogue accepts `.dwm` packages built with the DummyWar
  SDK; a BepInEx/Doorstop DLL mod for 0.0.5 is not an official SDK package.

## 5. .NET / Unity / other runtime components

No .NET, Unity or Microsoft runtime files are redistributed by this package.
They are provided by the game installation and the operating system.
