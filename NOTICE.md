# NOTICE

This project is a **derivative work** based on:

- **DWMP — DummyWar Multiplayer** by **iwannabeaskel**
  https://github.com/IWANNABEASKEL/DummyWar-Multiplayer
  The upstream repository has **no LICENSE file**, so the upstream code is
  “all rights reserved” by its author. **Permission to publish this fork was
  granted by iwannabeaskel in a Discord DM (11–12 December 2026), where he
  confirmed authorship and said «используй как хочешь» (“use it however you
  want”).** This permission is recorded in [`PERMISSION.md`](PERMISSION.md);
  it is not a general open-source license for the upstream code.

Original modifications by **hego (hegoleg)** (2026):

- multi-client session layer (one host + up to 5 clients, 6 players total);
- lobby: player list, sides, readiness, kick, chat;
- per-client possession and input routing;
- scenario merge so several clients can build the same side without wiping it;
- optional Steam P2P transport (Spacewar appid 480) as a private test;
- UI changes and stability fixes.

## What this means

- You may use the **original modifications** under the MIT license in
  `LICENSE`, with the copyright notice and this NOTICE.
- This fork may be redistributed with attribution, under the permission
  recorded in `PERMISSION.md`. That permission does not grant third parties a
  separate license to reuse the upstream DWMP code outside this fork.
- You may **not** claim authorship of the upstream code or remove its
  attribution.
- Third-party components (UnityDoorstop, Valve's `steam_api64.dll`, the
  DummyWar game) remain under their own terms.

## Permission record

The permission was confirmed by the upstream author in Discord. Keep the
conversation/screenshot with the project records. If the author later changes
the permission terms, update `PERMISSION.md`, `NOTICE.md`, the README and the
distribution packages before publishing a new build.

If you want to own the whole codebase without depending on the upstream
author, the only clean route is a **clean-room rewrite** of the base
functionality without using the upstream source.

This is not legal advice. For a public/commercial release, consult a lawyer
in your jurisdiction.
