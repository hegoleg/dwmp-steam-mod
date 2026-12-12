param(
    [string]$OutDir = "",
    [string]$CscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
)

$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) {
    $OutDir = Join-Path $root "dist"
}

if (-not (Test-Path $CscPath)) {
    throw "C# compiler not found: $CscPath"
}

$sourceDir = Join-Path $root "tools\DWMP-Updater"
$manifest = Join-Path $sourceDir "app.manifest"
if (-not (Test-Path $manifest)) {
    throw "Application manifest not found: $manifest"
}

$sources = @(Get-ChildItem -Path $sourceDir -Filter *.cs -File | Sort-Object Name)
if ($sources.Count -eq 0) {
    throw "No C# sources found in $sourceDir"
}

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$output = Join-Path $OutDir "DWMP-Updater.exe"
if (Test-Path $output) {
    Remove-Item $output -Force
}

# The in-box .NET Framework compiler only supports C# 5. The source is kept
# C# 5 compatible on purpose so the updater can be built on any Windows box.
$arguments = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/debug-",
    "/langversion:5",
    "/win32manifest:$manifest",
    "/out:$output",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.IO.Compression.dll",
    "/reference:System.IO.Compression.FileSystem.dll",
    "/reference:System.Security.dll"
)

foreach ($source in $sources) {
    $arguments += $source.FullName
}

Write-Host "Compiling DWMP-Updater.exe with $CscPath"
& $CscPath @arguments
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}
if (-not (Test-Path $output)) {
    throw "Compiler reported success but did not produce $output"
}

$file = Get-Item $output
Write-Host ""
Write-Host ("Built: {0} ({1} bytes)" -f $file.FullName, $file.Length)
