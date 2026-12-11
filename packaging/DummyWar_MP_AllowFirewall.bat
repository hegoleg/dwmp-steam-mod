@echo off
setlocal
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
cd /d "%~dp0"
netsh advfirewall firewall delete rule name="DummyWar Multiplayer LAN" >nul 2>&1
netsh advfirewall firewall add rule name="DummyWar Multiplayer LAN" dir=in action=allow program="%~dp0DummyWar.exe" protocol=TCP localport=47821 profile=any enable=yes
if %errorlevel% neq 0 (
  echo Could not add the firewall rule.
) else (
  echo Firewall rule added: DummyWar.exe, TCP port 47821.
)
pause
endlocal
