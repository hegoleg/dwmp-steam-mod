param(
    [Parameter(Mandatory = $true)]
    [string]$ZipPath,
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$DownloadUrl = "https://raw.githubusercontent.com/hegoleg/dwmp-steam-mod/main/updates/DWMP-Steam-Mod-update.zip",
    [string]$RepoRoot = ""
)

$ErrorActionPreference = "Stop"

if (-not $RepoRoot) {
    $RepoRoot = Split-Path $PSScriptRoot -Parent
}

$version = $Version.Trim()
if ($version.StartsWith("v") -or $version.StartsWith("V")) {
    $version = $version.Substring(1)
}
if ($version -notmatch '^\d+(\.\d+){1,3}$') {
    throw "Version must look like 0.9.12 (got: $Version)"
}

if (-not (Test-Path $ZipPath)) {
    throw "Update ZIP not found: $ZipPath"
}
$sourceZip = (Resolve-Path $ZipPath).Path

Add-Type -AssemblyName System.IO.Compression.FileSystem

$archive = [System.IO.Compression.ZipFile]::OpenRead($sourceZip)
try {
    $versionEntry = $archive.Entries |
        Where-Object { $_.Name -ieq "version.txt" } |
        Select-Object -First 1
    if (-not $versionEntry) {
        throw "The update ZIP does not contain version.txt."
    }

    $dllEntry = $archive.Entries |
        Where-Object { $_.Name -ieq "DummyWar.Multiplayer.dll" } |
        Select-Object -First 1
    if (-not $dllEntry) {
        throw "The update ZIP does not contain DummyWar.Multiplayer.dll."
    }

    $readmeEntry = $archive.Entries |
        Where-Object { $_.Name -ieq "README_UPDATE_RU.txt" } |
        Select-Object -First 1
    if (-not $readmeEntry) {
        Write-Warning "The update ZIP has no README_UPDATE_RU.txt (not fatal, but the release convention includes it)."
    }

    $reader = New-Object System.IO.StreamReader($versionEntry.Open(), [System.Text.Encoding]::UTF8)
    try {
        $versionText = $reader.ReadToEnd()
    }
    finally {
        $reader.Dispose()
    }

    $match = [regex]::Match($versionText, '(?im)^\s*version\s*=\s*([^\s;#]+)')
    if (-not $match.Success) {
        throw "The version.txt inside the update ZIP has no version= line."
    }

    $zipVersion = $match.Groups[1].Value.Trim()
    if ($zipVersion -ne $version) {
        throw "Version mismatch: ZIP contains $zipVersion, but -Version is $version."
    }
}
finally {
    $archive.Dispose()
}

$updatesDir = Join-Path $RepoRoot "updates"
New-Item -ItemType Directory -Path $updatesDir -Force | Out-Null

$targetZip = Join-Path $updatesDir "DWMP-Steam-Mod-update.zip"
Copy-Item $sourceZip $targetZip -Force

$sourceHash = (Get-FileHash $sourceZip -Algorithm SHA256).Hash
$targetHash = (Get-FileHash $targetZip -Algorithm SHA256).Hash
if ($sourceHash -ne $targetHash) {
    throw "Copy verification failed: source and target hashes differ."
}

$manifest = @(
    "version=$version",
    "file=DWMP-Steam-Mod-update.zip",
    "sha256=$targetHash",
    "url=$DownloadUrl"
) -join "`r`n"

$manifestPath = Join-Path $updatesDir "manifest.txt"
[System.IO.File]::WriteAllText(
    $manifestPath,
    $manifest + "`r`n",
    (New-Object System.Text.UTF8Encoding($false))
)

Write-Host ""
Write-Host "Published to the local update channel:"
Write-Host "  ZIP:      $targetZip"
Write-Host "  SHA-256:  $targetHash"
Write-Host "  Manifest: $manifestPath"
Write-Host ""
Write-Host "Nothing was committed or pushed. To publish:"
Write-Host "  git add updates/manifest.txt updates/DWMP-Steam-Mod-update.zip"
Write-Host "  git commit -m `"Publish updater payload $version`""
Write-Host "  git push origin main"
Write-Host ""
Write-Host "The updater downloads from:"
Write-Host "  $DownloadUrl"
