# NOTICE

This project is a **derivative work** based on:

- **DWMP — DummyWar Multiplayer** by **iwannabeaskel**
  https://github.com/IWANNABEASKEL/DummyWar-Multiplayer
  The upstream repository has **no LICENSE file**. Under copyright law this
  means the upstream code is “all rights reserved” by its author. No license
  to the upstream code is granted by this repository.

Original modifications by **Egor** (2026):

- multi-client session layer (one host + up to 5 clients, 6 players total);
- lobby: player list, sides, readiness, kick, chat;
- per-client possession and input routing;
- scenario merge so several clients can build the same side without wiping it;
- optional Steam P2P transport (Spacewar appid 480) as a private test;
- UI changes and stability fixes.

## What this means

- You may use the **original modifications** under the MIT license in
  `LICENSE`, with the copyright notice and this NOTICE.
- You may **not** redistribute the combined work (upstream DWMP + these
  modifications) unless you have the upstream author's permission.
- You may **not** claim authorship of the upstream code or remove its
  attribution.
- The upstream author's permission should be obtained before publishing a
  combined source tree or a compiled DLL that contains upstream code.

## How to obtain full ownership / a clean license

1. Read `PERMISSION_REQUEST.md` and send it to iwannabeaskel (GitHub issue,
   GitHub DM, Discord, or the contact in the DummyWar community).
2. If the author grants permission, replace `LICENSE` with a normal MIT
   license carrying both copyright lines, for example:

   ```
   Copyright (c) 2026 iwannabeaskel (original DWMP)
   Copyright (c) 2026 Egor (modifications)
   ```

   and update this NOTICE to say that permission was granted.
3. If the author does not answer or does not grant permission, publish only
   your own changes (for example, a patch or a description), not the combined
   upstream code or binary.
4. If you want to own the whole codebase without depending on the upstream
   author, the only clean route is a **clean-room rewrite** of the base
   functionality without using the upstream source.

This is not legal advice. For a public/commercial release, consult a lawyer
in your jurisdiction.
