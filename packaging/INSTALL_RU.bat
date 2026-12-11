@echo off
setlocal
echo.
echo DWMP Steam Mod 0.9.1 - installer
echo.
echo Enter the folder that contains DummyWar.exe
echo (DummyWar Alpha 0.0.5 Hotfix1).
echo Example: C:\Games\DummyWar Alpha 0.0.5 Hotfix1
echo.
set /p "GAME=Game folder: "
set "GAME=%GAME:"=%"
if not exist "%GAME%\DummyWar.exe" (
  echo.
  echo DummyWar.exe was not found there. Check the path and run again.
  pause
  exit /b 1
)
copy /Y "%~dp0DummyWar.Multiplayer.dll" "%GAME%\" >nul
copy /Y "%~dp0winhttp.dll" "%GAME%\" >nul
copy /Y "%~dp0doorstop_config.ini" "%GAME%\" >nul
copy /Y "%~dp0steam_api64.dll" "%GAME%\" >nul
copy /Y "%~dp0steam_appid.txt" "%GAME%\" >nul
copy /Y "%~dp0DummyWar_MP.ini" "%GAME%\" >nul
copy /Y "%~dp0DummyWar_MP.bat" "%GAME%\" >nul
echo.
echo Done. Files copied to:
echo %GAME%
echo.
echo Run DummyWar_MP.bat in that folder.
pause
endlocal
