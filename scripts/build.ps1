param(
    [Parameter(Mandatory = $true)]
    [string]$GameDir,
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "mod\DummyWar.Multiplayer\DummyWar.Multiplayer.csproj"
if (-not (Test-Path $project)) {
    throw "Project not found: $project"
}
if (-not (Test-Path (Join-Path $GameDir "DummyWar_Data\Managed\Assembly-CSharp.dll"))) {
    throw "GameDir does not look like DummyWar 0.0.5: $GameDir"
}

$dotnetExe = $null
$localDotnet = Join-Path $env:LOCALAPPDATA "dotnet8\dotnet.exe"
if (Test-Path $localDotnet) {
    $dotnetExe = $localDotnet
} else {
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnetCommand) {
        $dotnetExe = $dotnetCommand.Source
    }
}
if (-not $dotnetExe) {
    throw "dotnet not found. Install .NET SDK 8 or add it to PATH."
}

Write-Host "Building with $dotnetExe"
& $dotnetExe build $project -c $Configuration -p:GameDir="$GameDir"
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

$output = Join-Path $root "mod\DummyWar.Multiplayer\bin\$Configuration\net472\DummyWar.Multiplayer.dll"
Write-Host ""
Write-Host "Built: $output"
