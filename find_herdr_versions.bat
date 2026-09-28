@echo off
:: Launcher for find_herdr_versions.ps1 (keeps double-click support)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0find_herdr_versions.ps1" %*
set "EXIT_CODE=%errorlevel%"
pause
exit /b %EXIT_CODE%
