@echo off
rem Double-click to get the newest HundoBuddy. Needs update.ps1 next to it, so extract the whole zip first.
setlocal
title HundoBuddy updater
rem Started from a PowerShell 7 window, Windows PowerShell would inherit its module path and fail to load.
set "PSModulePath="
if not exist "%~dp0update.ps1" (
    echo Extract the whole zip first: right-click it, choose Extract All, then run this again from the new folder.
    pause
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0update.ps1" -Setup %*
exit /b %errorlevel%
