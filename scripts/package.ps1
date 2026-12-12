param(
    [Parameter(Mandatory = $true)]
    [string]$GameDir,
    [Parameter(Mandatory = $true)]
    [string]$DoorstopDir,
    [Parameter(Mandatory = $true)]
    [string]$SteamApi64,
    [string]$Configuration = "Release",
    [string]$Version = "0.9.14",
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) {
    $OutDir = Join-Path $root "dist"
}

& (Join-Path $PSScriptRoot "build.ps1") -GameDir $GameDir -Configuration $Configuration
& (Join-Path $PSScriptRoot "build-updater.ps1")

$built = Join-Path $root "mod\DummyWar.Multiplayer\bin\$Configuration\net472\DummyWar.Multiplayer.dll"
if (-not (Test-Path $built)) {
    throw "Build output not found: $built"
}

$stage = Join-Path $OutDir "DWMP-Steam-Mod-$Version"
if (Test-Path $stage) {
    Remove-Item $stage -Recurse -Force
}
New-Item -ItemType Directory -Path $stage -Force | Out-Null

Copy-Item $built (Join-Path $stage "DummyWar.Multiplayer.dll") -Force
Copy-Item (Join-Path $root "packaging\DummyWar_MP.bat") $stage -Force
Copy-Item (Join-Path $root "packaging\INSTALL_RU.bat") $stage -Force
Copy-Item (Join-Path $root "steam_appid.txt") $stage -Force
Copy-Item (Join-Path $root "version.txt") $stage -Force
Copy-Item (Join-Path $root "DummyWar_MP.example.ini") (Join-Path $stage "DummyWar_MP.ini") -Force
Copy-Item (Join-Path $root "README.md") $stage -Force
Copy-Item (Join-Path $root "README.ru.md") $stage -Force
Copy-Item (Join-Path $root "AUTHORS.md") $stage -Force
Copy-Item (Join-Path $root "LICENSE") $stage -Force
Copy-Item (Join-Path $root "NOTICE.md") $stage -Force
Copy-Item (Join-Path $root "PERMISSION.md") $stage -Force
Copy-Item (Join-Path $root "THIRD_PARTY_NOTICES.md") $stage -Force
Copy-Item (Join-Path $root "docs\STEAM.md") $stage -Force
Copy-Item (Join-Path $root "packaging\START_HERE_RU.txt") $stage -Force
Copy-Item (Join-Path $root "packaging\README_UPDATER_RU.txt") $stage -Force
Copy-Item (Join-Path $root "dist\DWMP-Updater.exe") $stage -Force

# Checksums for the recipient.
$sums = foreach ($file in (Get-ChildItem $stage -File | Sort-Object Name)) {
    $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash
    "$hash  $($file.Name)"
}
$sums | Set-Content -Path (Join-Path $stage "SHA256SUMS.txt") -Encoding ASCII

$doorstopDll = Join-Path $DoorstopDir "winhttp.dll"
$doorstopIni = Join-Path $DoorstopDir "doorstop_config.ini"
if (-not (Test-Path $doorstopDll)) {
    throw "Doorstop winhttp.dll not found in $DoorstopDir"
}
if (-not (Test-Path $doorstopIni)) {
    $doorstopIni = Join-Path $root "packaging\doorstop_config.ini"
}
Copy-Item $doorstopDll $stage -Force
Copy-Item $doorstopIni $stage -Force

if (-not (Test-Path $SteamApi64)) {
    throw "steam_api64.dll not found: $SteamApi64"
}
Copy-Item $SteamApi64 $stage -Force

$zip = Join-Path $OutDir "DWMP-Steam-Mod-$Version.zip"
if (Test-Path $zip) {
    Remove-Item $zip -Force
}
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -Force

Write-Host ""
Write-Host "Package: $zip"
Write-Host "This package contains DWMP upstream code and Valve's steam_api64.dll."
Write-Host "Do not publish it until the upstream DWMP author grants permission"
Write-Host "and your use of the Steamworks SDK complies with Valve's terms."
