@echo off
rem Double-click to install Nitrox 1.8.1, BepInEx, SubmersedVR and HundoBuddy for Subnautica.
setlocal
title HundoBuddy setup
rem Started from a PowerShell 7 window, Windows PowerShell would inherit its module path and fail to load.
set "PSModulePath="
if not exist "%~dp0scripts\install.ps1" (
    echo Extract the whole zip first: right-click it, choose Extract All, then run this again from the new folder.
    pause
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1" %*
exit /b %errorlevel%
