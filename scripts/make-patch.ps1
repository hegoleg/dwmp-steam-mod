param(
    [string]$OutFile = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path $PSScriptRoot -Parent
$git = "C:\Dev\tools\mingit\cmd\git.exe"
if (-not (Test-Path $git)) {
    $cmd = Get-Command git -ErrorAction SilentlyContinue
    if ($cmd) { $git = $cmd.Source } else { throw "git not found" }
}

$temp = Join-Path $env:TEMP "dwmp-upstream-base"
$upstreamZip = Join-Path $env:TEMP "dwmp-upstream.zip"
if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
New-Item -ItemType Directory -Path $temp -Force | Out-Null

Invoke-WebRequest -Uri "https://github.com/IWANNABEASKEL/DummyWar-Multiplayer/archive/refs/heads/main.zip" -OutFile $upstreamZip -UseBasicParsing
Expand-Archive -Path $upstreamZip -DestinationPath $temp -Force
$upstreamSrc = Get-ChildItem $temp -Directory | Select-Object -First 1
$upstreamMod = Join-Path $upstreamSrc.FullName "mod\DummyWar.Multiplayer"
$localMod = Join-Path $repoRoot "mod\DummyWar.Multiplayer"

if (-not (Test-Path $upstreamMod)) {
    throw "Upstream source not found: $upstreamMod"
}
if (-not $OutFile) {
    $dist = Join-Path $repoRoot "dist"
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $OutFile = Join-Path $dist "dwmp-steam-mod-0.9.1.patch"
}

& $git diff --no-index --binary --src-prefix=a/ --dst-prefix=b/ -- "$upstreamMod" "$localMod" |
    Out-File -FilePath $OutFile -Encoding utf8
# git diff --no-index exits 1 when there are differences; that is expected.
if (Test-Path $OutFile) {
    Write-Host "Patch written: $OutFile"
    Write-Host "This patch contains only the changes relative to the upstream DWMP source."
} else {
    throw "Patch was not created."
}
