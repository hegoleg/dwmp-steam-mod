# Build

## Requirements

- Windows 10/11 x64;
- .NET SDK 8 (the project targets `net472` but builds with the .NET SDK
  because it references the game’s own `mscorlib`);
- **DummyWar Alpha 0.0.5 Hotfix1** installed. The project needs
  `DummyWar_Data/Managed/Assembly-CSharp.dll` and the Unity assemblies.

## Command

From the repository root:

```powershell
dotnet build mod/DummyWar.Multiplayer/DummyWar.Multiplayer.csproj `
  -c Release `
  -p:GameDir="C:\Games\DummyWar Alpha 0.0.5 Hotfix1"
```

or:

```powershell
scripts/build.ps1 -GameDir "C:\Games\DummyWar Alpha 0.0.5 Hotfix1"
```

Output:

```
mod/DummyWar.Multiplayer/bin/Release/net472/DummyWar.Multiplayer.dll
```

The build is repeatable; no NuGet packages are required.

## How the project references the game

`DummyWar.Multiplayer.csproj` sets:

- `TargetFramework=net472`;
- `DisableImplicitFrameworkReferences=true` and `NoStdLib=true`;
- `ManagedDir=$(GameDir)/DummyWar_Data/Managed`;
- references `Assembly-CSharp`, `mscorlib`, `System`, `System.Core` and the
  required `UnityEngine.*` modules from `ManagedDir`.

If `GameDir` is missing, the build stops with a clear error.

## Running the mod

The DLL is loaded by **UnityDoorstop**. You need:

- `winhttp.dll` and `doorstop_config.ini` from
  [UnityDoorstop](https://github.com/NeighTools/UnityDoorstop) next to
  `DummyWar.exe`;
- our `DummyWar.Multiplayer.dll` next to `DummyWar.exe`;
- launch with `--doorstop-enabled true` (the provided
  `packaging/DummyWar_MP.bat` does this).

The `doorstop_config.ini` must point at `DummyWar.Multiplayer.dll` and enable
the loader.

## Steam P2P build/run

No additional managed dependency is needed: the mod calls the flat Steamworks
API in `steam_api64.dll` directly.

For a Steam test you also need:

- `steam_api64.dll` next to `DummyWar.exe` (not committed; Valve proprietary);
- `steam_appid.txt` containing `480` (committed);
- Steam running and signed in.

See `docs/STEAM.md`.

## Packaging

`scripts/package.ps1` builds a test ZIP with the DLL, Doorstop scripts, the
Steam loader files and the notices. It requires paths to Doorstop and
`steam_api64.dll`, because those binaries are not in this repository.

Do not publish a combined package until the upstream DWMP author has granted
permission; see `NOTICE.md` and `PERMISSION_REQUEST.md`.
