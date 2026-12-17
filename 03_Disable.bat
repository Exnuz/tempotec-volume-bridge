@echo off
chcp 65001 >nul
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Manage.ps1" -Action Disable
set "result=%errorlevel%"
if /i "%~1"=="--quiet" exit /b %result%
echo.
pause
exit /b %result%