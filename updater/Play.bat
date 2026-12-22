@echo off
rem Updates HundoBuddy if there is a new version, then opens Nitrox. The "Nitrox (Subnautica VR)" shortcut runs this
rem and passes the path of Nitrox.Launcher.exe.
setlocal
title HundoBuddy
rem Started from a PowerShell 7 window, Windows PowerShell would inherit its module path and fail to load.
set "PSModulePath="
rem One block, so it is read completely before it runs: the update can replace this file while it is open.
rem If update.ps1 is missing or damaged (its last line isn't there), or it can't run, Nitrox opens without it.
(
    findstr /b /c:"exit $exitCode" "%~dp0update.ps1" >nul 2>nul && powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0update.ps1" -Play -NitroxExe "%~1" || if exist "%~1" start "" /d "%~dp1." "%~1"
    exit /b
)
