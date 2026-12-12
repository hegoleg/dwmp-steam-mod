# DWMP Updater

`DWMP-Updater.exe` is a small WinForms app that updates the DWMP Steam Mod from
this GitHub repository. It replaces the Google Drive download step that some
antivirus products and Chrome flag as a false positive.

The updater is intentionally boring:

- it downloads only this repository's `updates/manifest.txt` and the update ZIP
  named by that manifest, both from `raw.githubusercontent.com`;
- it verifies the ZIP SHA-256 before touching the game;
- it writes two files, `DummyWar.Multiplayer.dll` and `version.txt`, and keeps a
  `.bak-<old-version>` copy of the old DLL;
- it does not touch `DummyWar_MP.ini`, `winhttp.dll`, `steam_api64.dll` or
  `steam_appid.txt`;
- it has no telemetry, registry persistence, startup entries or obfuscation.

## For players

1. Put `DWMP-Updater.exe` in the game folder next to `DummyWar.exe`, or anywhere
   else if you prefer.
2. Run `DWMP-Updater.exe`. On the first run it searches for the game. If it
   cannot find the folder, it asks once and saves the answer in
   `DWMP-Updater.ini` next to the updater.
3. Press **UPDATE**. The app downloads the update, verifies its SHA-256 and
   installs it. The old DLL is kept as
   `DummyWar.Multiplayer.dll.bak-<old-version>`.
4. Press **PLAY**. This runs `DummyWar_MP.bat` when present, otherwise
   `DummyWar.exe --doorstop-enabled true`.

Close the game before updating. If `DummyWar` is running, the updater asks before
closing it and asks again before force-closing it.

If Windows says access is denied, close the game first and run
`DWMP-Updater.exe` as administrator. If SmartScreen warns about an unsigned
program, choose **More info -> Run anyway**; the source is in
`tools/DWMP-Updater/` and can be rebuilt locally.

Russian quick instructions are shipped as `README_UPDATER_RU.txt` in the full
package.

## How the game folder is found

In order:

1. `--dir <folder>` from the command line, if supplied;
2. the updater's own folder, if it contains `DummyWar.exe`;
3. the saved `GameDir=` from `DWMP-Updater.ini` next to the updater;
4. `HKCU\Software\Valve\Steam\SteamPath`, then every library in
   `steamapps\libraryfolders.vdf`, looking for
   `steamapps\common\DummyWar*` with `DummyWar.exe` inside;
5. common locations: `C:\Games\DummyWar*`, the Steam `common` folders under
   `Program Files`/`Program Files (x86)`, and `Games`, `Steam` and
   `SteamLibrary` on fixed drives;
6. a folder picker, shown once, whose result is saved to `DWMP-Updater.ini`.

`DWMP-Updater.ini` can also contain a test override:

```ini
ManifestUrl=file:///C:/path/to/manifest.txt
```

Both the manifest request and the ZIP request get a `?t=<unix seconds>` query
when they use HTTP(S), so a fresh GitHub raw file is not hidden by its short
cache.

## Build

Requirements: Windows with .NET Framework 4.8 (the in-box compiler is enough).
No NuGet packages, no SDK, no Visual Studio.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-updater.ps1
```

The output is `dist\DWMP-Updater.exe`. The source is C# 5 on purpose: the
in-box `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` only supports
C# 5. The build script embeds `tools\DWMP-Updater\app.manifest` (asInvoker,
Windows 10/11 compatibility) and targets `winexe`, so no console window appears.

`scripts\package.ps1` rebuilds the updater and copies `DWMP-Updater.exe` plus
`README_UPDATER_RU.txt` into the full package. The minimal update ZIP stays
small and does **not** contain the updater.

## Publishing a new update

The update channel consists of two files tracked in the repository:

- `updates/DWMP-Steam-Mod-update.zip` - the payload: `DummyWar.Multiplayer.dll`,
  `version.txt`, `README_UPDATE_RU.txt`;
- `updates/manifest.txt` - version, ZIP name, SHA-256 and GitHub raw URL.

1. Build the new mod DLL and create the update ZIP. The ZIP must contain
   `DummyWar.Multiplayer.dll`, `version.txt` and `README_UPDATE_RU.txt`.
   Keep `version.txt` in the ZIP in sync with the root `version.txt`.
2. Copy the ZIP into the update channel and write the manifest:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-update.ps1 `
       -ZipPath C:\Dev\DummyWar-Mods\builds\DWMP-Steam-Mod-0.9.12-update.zip `
       -Version 0.9.12
   ```

   The script verifies that the ZIP contains a DLL and a matching `version.txt`,
   copies the ZIP to `updates/DWMP-Steam-Mod-update.zip`, computes SHA-256 and
   writes `updates/manifest.txt`. It does not commit or push.

3. Commit and push both files to `main`. The updater reads:

   ```text
   https://raw.githubusercontent.com/hegoleg/dwmp-steam-mod/main/updates/manifest.txt
   ```

4. Open the raw URL in a browser and confirm the new version and hash. The
   updater will see it immediately thanks to the cache-busting query.

Manifest format:

```text
version=0.9.12
file=DWMP-Steam-Mod-update.zip
sha256=<64 uppercase or lowercase hex characters>
url=https://raw.githubusercontent.com/hegoleg/dwmp-steam-mod/main/updates/DWMP-Steam-Mod-update.zip
```

The updater also accepts a relative `file=` when `url=` is omitted, but the
published manifest should keep the explicit URL.

## Command-line smoke test

`DWMP-Updater.exe --auto --dir <game folder>` performs the same check and update
without a window. It is used by the maintainers' local test and never kills a
running game. Exit codes:

| Code | Meaning |
| --- | --- |
| 0 | Up to date, or update installed |
| 1 | Network, manifest, hash, ZIP or file error |
| 2 | Game folder not found |
| 3 | DummyWar is running; nothing changed |
| 4 | Access denied |

`--auto` writes a short log to `%TEMP%\dwmp-updater\auto.log`.

## Local testing without pushing

Create a sandbox with a fake `DummyWar.exe`, an old
`DummyWar.Multiplayer.dll`, `version=0.9.10` in `version.txt`, and a fake
`DummyWar_MP.bat`. Put this in `DWMP-Updater.ini` next to the updater:

```ini
ManifestUrl=file:///C:/Dev/dwmp-steam-mod/.tmp-updater-test/manifest.txt
```

The test manifest can point at the local ZIP with
`url=file:///C:/Dev/dwmp-steam-mod/updates/DWMP-Steam-Mod-update.zip` and the
real SHA-256. Then run:

```powershell
.\DWMP-Updater.exe --auto --dir C:\Dev\dwmp-steam-mod\.tmp-updater-test\game
```

Expected result: `version.txt` becomes `0.9.11`, the DLL is replaced and
`DummyWar.Multiplayer.dll.bak-0.9.10` remains. A second run reports up to date
and exits 0.

`file://` downloads are allowed only when the manifest itself is a `file://`
manifest, so the production URL remains locked to this repository's GitHub raw
files.

## Security notes

- TLS 1.2 is pinned through `ServicePointManager.SecurityProtocol`.
- A manifest from GitHub may only point at
  `https://raw.githubusercontent.com/hegoleg/dwmp-steam-mod/...`.
- The ZIP hash is checked before extraction; a mismatch installs nothing.
- The updater never executes anything from the ZIP. It only extracts and copies
  the two known files.
- The optional `ManifestUrl=` ini override exists for testing. Do not ship it in
  the player package.
- The EXE is not code-signed. Windows SmartScreen may warn on first run.
