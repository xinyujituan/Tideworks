@echo off
setlocal
cd /d "%~dp0"
pwsh.exe -NoProfile -File "%~dp0Deploy\Stop.ps1" -Instance community -Nodes A -StopDatabase
if errorlevel 1 (pause & exit /b 1)
exit /b 0
