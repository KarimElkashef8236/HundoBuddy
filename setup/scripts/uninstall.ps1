# HundoBuddy friend setup: undoes what install.ps1 did, using the record it saved.
# Removes the mods and the Nitrox copy it installed, and puts back anything it replaced or moved.
# Your saves are never touched. The .NET runtime, if it was installed, is left in place.
# Windows PowerShell 5.1 compatible. Keep this file ASCII-only.

param(
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'HundoBuddySetup'),
    [string]$StateFile,
    [switch]$Unattended,
    # Testing only, against a fake game folder while the real game or Nitrox is open.
    [switch]$IgnoreRunning
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }
function Ok([string]$Text) { Write-Host "   OK  $Text" -ForegroundColor Green }
function Warn([string]$Text) { Write-Host "   !!  $Text" -ForegroundColor Yellow }
function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Test-Writable([string]$Dir) {
    $probe = Join-Path $Dir ('.hundobuddy-write-test-' + [guid]::NewGuid().ToString('N'))
    try { [IO.File]::WriteAllText($probe, 'x'); Remove-Item -LiteralPath $probe -Force; return $true } catch { return $false }
}

$exitCode = 0
try {
    Say ''
    Say 'HundoBuddy friend setup: uninstall' 'White'

    if (-not $StateFile) {
        $pointer = Join-Path $StateDir 'last-install.txt'
        if (-not (Test-Path -LiteralPath $pointer)) { throw 'No install record found, so there is nothing to undo.' }
        $StateFile = (Get-Content -LiteralPath $pointer -Raw).Trim()
    }
    if (-not (Test-Path -LiteralPath $StateFile)) { throw "The install record is missing: $StateFile" }
    $state = Get-Content -LiteralPath $StateFile -Raw | ConvertFrom-Json
    $game = $state.GameDir
    $backup = $state.BackupDir
    Say "   Undoing the install from $($state.InstalledAt)"
    Say "   Game folder: $game"

    if (-not (Test-Writable $game)) {
        Warn 'The game folder needs administrator permission. Windows will ask you to allow it.'
        $p = Start-Process -FilePath 'powershell.exe' -Verb RunAs -Wait -PassThru -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$($MyInvocation.MyCommand.Path)`"", '-StateFile', "`"$StateFile`"", '-StateDir', "`"$StateDir`"")
        $exitCode = $p.ExitCode
        return
    }

    while (-not $IgnoreRunning) {
        $running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -in @('Subnautica', 'Nitrox.Launcher', 'Nitrox.Server.Subnautica') })
        if ($running.Count -eq 0) { break }
        if ($Unattended) { throw 'Subnautica or Nitrox is running.' }
        Warn ("Please close: " + (($running | ForEach-Object { $_.ProcessName } | Select-Object -Unique) -join ', '))
        [void](Read-Host '   Press Enter once they are closed')
    }

    # Mod files
    $removed = 0; $restored = 0
    foreach ($f in $state.Files) {
        $dest = Join-Path $game $f.Rel
        if ($f.Action -eq 'added') {
            if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Force; $removed++ }
        } elseif ($f.Action -eq 'replaced') {
            Copy-Item -LiteralPath (Join-Path $backup $f.BackupRel) -Destination $dest -Force; $restored++
        }
    }
    $bep = Join-Path $game 'BepInEx'
    if (-not $state.BepInExExisted) {
        if (Test-Path -LiteralPath $bep) { Remove-Item -LiteralPath $bep -Recurse -Force }
    } elseif (Test-Path -LiteralPath $bep) {
        # Remove what BepInEx and the mods generated since the install, keeping what was there before.
        $keep = @{}
        foreach ($rel in @($state.BepInExBefore)) { $keep[$rel.ToLowerInvariant()] = $true }
        foreach ($file in @(Get-ChildItem -LiteralPath $bep -Recurse -File -Force)) {
            if (-not $keep.ContainsKey($file.FullName.Substring($game.Length + 1).ToLowerInvariant())) { Remove-Item -LiteralPath $file.FullName -Force }
        }
        foreach ($dir in @(Get-ChildItem -LiteralPath $bep -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending)) {
            if (-not (Get-ChildItem -LiteralPath $dir.FullName -Force)) { Remove-Item -LiteralPath $dir.FullName -Force }
        }
    }
    # Remove folders the install created that are now empty, deepest first.
    $dirs = @($state.Files | Where-Object { $_.Action -eq 'added' } | ForEach-Object { Split-Path -Parent (Join-Path $game $_.Rel) } | Select-Object -Unique |
              Sort-Object { $_.Length } -Descending)
    foreach ($d in $dirs) {
        $cur = $d
        while ($cur -and ($cur.Length -gt $game.Length) -and (Test-Path -LiteralPath $cur) -and -not (Get-ChildItem -LiteralPath $cur -Force)) {
            Remove-Item -LiteralPath $cur -Force
            $cur = Split-Path -Parent $cur
        }
    }
    Ok "Mod files: $removed removed, $restored originals put back."

    foreach ($m in $state.Moved) {
        $dst = Join-Path $game $m.Rel
        if (-not (Test-Path -LiteralPath $dst) -and (Test-Path -LiteralPath (Join-Path $backup $m.BackupRel))) {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
            Move-Item -LiteralPath (Join-Path $backup $m.BackupRel) -Destination $dst
            Ok "Put back $($m.Rel)."
        }
    }

    # Nitrox
    # A setup that stopped before this step left your own Nitrox where it was. Older records don't say.
    $prop = $state.PSObject.Properties['NitroxInstalled']
    if ($prop -and -not $prop.Value -and (Test-Path -LiteralPath $state.NitroxDir)) {
        Ok 'Your Nitrox folder was not changed.'
    } elseif (Test-Path -LiteralPath $state.NitroxDir) {
        Remove-Item -LiteralPath $state.NitroxDir -Recurse -Force
        Ok 'Removed the installed Nitrox.'
    }
    if (-not (Test-Path -LiteralPath $state.NitroxDir) -and $state.NitroxMovedTo -and (Test-Path -LiteralPath $state.NitroxMovedTo)) {
        Move-Item -LiteralPath $state.NitroxMovedTo -Destination $state.NitroxDir
        Ok 'Put your previous Nitrox folder back.'
    }

    # Nitrox registry settings
    if (Test-Path -Path $state.RegistryPath) {
        foreach ($r in $state.Registry) {
            if ($r.Existed) { Set-ItemProperty -Path $state.RegistryPath -Name $r.Name -Value $r.Previous -Type String }
            else { Remove-ItemProperty -Path $state.RegistryPath -Name $r.Name -ErrorAction SilentlyContinue }
        }
        $key = Get-Item -Path $state.RegistryPath
        if ($state.RegistryKeyCreated -and ($key.ValueCount -eq 0) -and ($key.SubKeyCount -eq 0)) {
            Remove-Item -Path $state.RegistryPath -Force
        }
    }
    Ok 'Nitrox settings restored.'

    $links = @($state.Shortcuts)
    $prop = $state.PSObject.Properties['ShortcutBackups']
    $linkBackups = @(if ($prop) { $prop.Value })
    for ($i = 0; $i -lt $links.Count; $i++) {
        $savedName = if ($i -lt $linkBackups.Count) { $linkBackups[$i] } else { '' }
        if (Test-Path -LiteralPath $links[$i]) { Remove-Item -LiteralPath $links[$i] -Force }
        if ($savedName) { Copy-Item -LiteralPath (Join-Path $backup $savedName) -Destination $links[$i] }
    }
    if ($links.Count -gt 0) { Ok 'Shortcuts removed, or put back as they were.' }
    if ($state.DotnetInstalled) { Say '   The .NET 9 runtime was left installed. Other apps may use it.' }

    # Older install records have no PreviousStateFile, so check before reading it.
    $previousState = $null
    $prop = $state.PSObject.Properties['PreviousStateFile']
    if ($prop -and $prop.Value -and (Test-Path -LiteralPath $prop.Value)) { $previousState = $prop.Value }
    $pointer = Join-Path $StateDir 'last-install.txt'
    New-Item -ItemType Directory -Force -Path $StateDir | Out-Null
    if ($previousState) { Set-Content -LiteralPath $pointer -Value $previousState -Encoding UTF8 }
    elseif (Test-Path -LiteralPath $pointer) { Remove-Item -LiteralPath $pointer -Force }
    Say ''
    Say 'Uninstall finished. Your saves were not touched.' 'Green'
    if ($previousState) {
        Say 'This undid the most recent install. Setup was installed more than once, so run Uninstall.bat again to undo the earlier install too.' 'Yellow'
    }
    Say "The backup folder is still at $backup. Delete it yourself once you're sure you don't need it."
} catch {
    $exitCode = 1
    Say ''
    Say "Uninstall stopped: $($_.Exception.Message)" 'Red'
} finally {
    if (-not $Unattended) { [void](Read-Host "`nPress Enter to close") }
}
exit $exitCode
