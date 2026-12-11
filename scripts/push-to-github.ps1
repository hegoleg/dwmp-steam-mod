param(
    [string]$RepoName = "dwmp-steam-mod",
    [switch]$Public
)

$ErrorActionPreference = "Stop"

# The portable Git/gh used on this machine are not in the global PATH.
# Prepending them lets gh find git and its credential helper.
$env:PATH = "C:\Dev\tools\mingit\cmd;C:\Dev\tools\gh\bin;" + $env:PATH

$repoRoot = Split-Path $PSScriptRoot -Parent
Push-Location $repoRoot
try {
    $ghExe = $null
    $ghCommand = Get-Command gh -ErrorAction SilentlyContinue
    if ($ghCommand) {
        $ghExe = $ghCommand.Source
    } else {
        $portable = "C:\Dev\tools\gh\bin\gh.exe"
        if (Test-Path $portable) {
            $ghExe = $portable
        }
    }
    if (-not $ghExe) {
        throw "GitHub CLI (gh) not found. Install it or run C:\Dev\tools\gh\bin\gh.exe."
    }

    & $ghExe auth status 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "You are not signed in to GitHub. Run:"
        Write-Host "  `"$ghExe`" auth login"
        Write-Host "Then run this script again."
        exit 1
    }

    $remote = & "C:\Dev\tools\mingit\cmd\git.exe" remote -v
    if ($remote) {
        Write-Host "A remote already exists:"
        $remote | Out-Host
        & "C:\Dev\tools\mingit\cmd\git.exe" push -u origin main
        exit $LASTEXITCODE
    }

    $visibility = if ($Public) { "--public" } else { "--private" }
    if ($Public) {
        Write-Host "WARNING: the upstream DWMP has no license. Do not make the combined"
        Write-Host "repository public until iwannabeaskel grants permission. See NOTICE.md."
    } else {
        Write-Host "Creating a PRIVATE repository (recommended until permission is granted)."
    }

    & $ghExe repo create $RepoName $visibility --source . --push
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
