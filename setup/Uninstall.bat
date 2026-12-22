@echo off
rem Double-click to remove everything Install.bat added and put back what it replaced.
setlocal
title HundoBuddy uninstall
rem Started from a PowerShell 7 window, Windows PowerShell would inherit its module path and fail to load.
set "PSModulePath="
if not exist "%~dp0scripts\uninstall.ps1" (
    echo Extract the whole zip first: right-click it, choose Extract All, then run this again from the new folder.
    pause
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\uninstall.ps1" %*
exit /b %errorlevel%
