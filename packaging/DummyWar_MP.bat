@echo off
setlocal
cd /d "%~dp0"
if not exist "DummyWar.exe" (
  echo DummyWar.exe was not found in this folder.
  pause
  exit /b 1
)
start "" "DummyWar.exe" --doorstop-enabled true
endlocal
