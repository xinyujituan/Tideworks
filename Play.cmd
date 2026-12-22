@echo off
setlocal
cd /d "%~dp0"
where pwsh.exe >nul 2>&1 || (echo Install PowerShell 7.4 or later from https://aka.ms/powershell-release ^& retry. & pause & exit /b 1)
pwsh.exe -NoProfile -File "%~dp0Deploy\Community.ps1" %*
if errorlevel 1 (pause & exit /b 1)
exit /b 0
