# Contacting the DWMP author

**Status: permission granted.** The author confirmed authorship in Discord on
11–12 December 2026 and said «используй как хочешь»; see `PERMISSION.md`.
The contact details below are kept for attribution and future coordination.

The upstream author is **iwannabeaskel**:

- GitHub: https://github.com/IWANNABEASKEL
- DWMP repository: https://github.com/IWANNABEASKEL/DummyWar-Multiplayer
- New GitHub issue: https://github.com/IWANNABEASKEL/DummyWar-Multiplayer/issues/new
- DummyWar Discord: https://discord.com/invite/pypWAtS45d
- DWMP mod page (comments): https://www.dummywar.dev/mods/view/96d30033-37d4-47a4-a459-a4b511c6aca5

The GitHub profile has **no public email**. Do not guess or scrape an address.
Use a GitHub issue first; it is public, traceable and the repository has issues
enabled. The Discord or the mod-page comment section are fallbacks.

## Suggested issue

**Title**

```
Permission to fork DWMP 0.8.3 for DummyWar 0.0.5 (multiplayer + Steam test transport)
```

**Body**

```
Hi iwannabeaskel,

I'm hegoleg. I've built a fork of DWMP 0.8.3 for DummyWar Alpha 0.0.5 Hotfix1.
Your repository has no LICENSE file, so I don't want to assume any rights or
publish anything without your permission.

What I changed (my original work):
- up to 6 players (1 host + 5 clients) instead of 1v1;
- lobby: player list, sides, readiness, kick, chat;
- per-client possession and input routing;
- scenario merge, so several clients can build the same side without wiping it;
- optional Steam P2P test transport (Spacewar appid 480);
- UI and stability fixes.

What I ask:
1. May I publish a fork (source and/or a compiled DLL for the free 0.0.5 demo)
   with clear attribution to you?
2. May I license my modifications, and if you agree the combined work, under MIT
   (or another license you prefer)?
3. How would you like to be credited?

I will not distribute the game or its assets, will not monetize it, and will
keep your name and repository link visible. I can share the private fork/patch
with you on request, or invite you to the private repository.

If you prefer, I can publish only my changes as a patch instead of a combined
build.

Thanks for the original mod.
- hegoleg
```

Do **not** paste a private repository URL as the only link: the author cannot
open it. Offer to invite him or send a patch/ZIP on request.

## After the reply

- **Permission granted:** update `LICENSE` to a normal MIT license with both
  copyright lines (iwannabeaskel + hegoleg), update `NOTICE.md`, then make the
  repository public and publish a release.
- **Permission denied / no answer:** keep the repository private, or publish
  only the original changes as a patch, or do a clean-room rewrite.
- **No answer after ~7 days:** one polite comment/bump is enough; do not spam.
  Discord/mod-page comments are acceptable fallbacks, but avoid unsolicited DMs.
