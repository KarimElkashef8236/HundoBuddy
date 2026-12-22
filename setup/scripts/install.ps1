# HundoBuddy friend setup: installs Nitrox 1.8.1, BepInEx, SubmersedVR and HundoBuddy for Subnautica.
# Started by Install.bat. Everything it changes is backed up first and can be undone with Uninstall.bat.
# Windows PowerShell 5.1 compatible. Keep this file ASCII-only.

param(
    [string]$GameDir,
    [string]$NitroxDir = (Join-Path $env:LOCALAPPDATA 'Programs\Nitrox'),
    [string]$BackupRoot = $env:USERPROFILE,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'HundoBuddySetup'),
    [string]$RegistryPath = 'HKCU:\SOFTWARE\Nitrox',
    [switch]$NoShortcuts,
    [switch]$SkipDotnet,
    [switch]$DetectOnly,
    [switch]$Unattended,
    # Testing only: a fake game folder while the real game or Nitrox is open, and other places for the shortcuts.
    [switch]$IgnoreRunning,
    [string[]]$ShortcutFolders
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem

# build-setup.ps1 fills in the HundoBuddy version and checksum.
$SetupVersion = '@VERSION@'
$ScriptPath = $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent (Split-Path -Parent $ScriptPath)
$Payload = Join-Path $Root 'payload'

$Files = [ordered]@{
    BepInEx    = @{ Name = 'Tobey.s.BepInEx.Pack.for.Subnautica-5.4.23-pack.3.1.1.zip'; Sha256 = '21a1fd6ec22253a6cf05ccf1f6407f6055c95971a7dda7545b33481069a4dd3e' }
    Submersed  = @{ Name = 'SubmersedVR_0.2.1.zip'; Sha256 = '66837e5e61d4abfe93e3e18101bd6a03bbcdbc7b1f6c8d24ee118d3eedcc0c55' }
    HundoBuddy = @{ Name = 'HundoBuddy-@VERSION@.zip'; Sha256 = '@SHA256@' }
    Nitrox     = @{ Name = 'Nitrox_1.8.1.0_win_x64.zip'; Sha256 = '1b9cd0f1e9f0ed9a072d18a1a548ea3b307b5f94b25559e0a58bff3c8a986adc' }
}
$ModOrder = @('BepInEx', 'Submersed', 'HundoBuddy')

$DotnetVersion = '9.0.23'
$DotnetUrl = 'https://builds.dotnet.microsoft.com/dotnet/Runtime/9.0.23/dotnet-runtime-9.0.23-win-x64.exe'
$DotnetSha512 = '55ad102673177f6cc562e23c2dbc08aec6c83168bd0cef2f153c0fa5854e91248609568e3a2cd45c00902e286503094004c59e25938c5d7276e162ab7233de38'

$LaunchArguments = '-vrmode openvr'
$ShortcutName = 'Nitrox (Subnautica VR).lnk'
$SteamAppId = '264710'
$Conflicts = @('BepInEx\plugins\NitroxVrCompat', 'BepInEx\patchers\Tobey')

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }
function Step([string]$Text) { Write-Host ''; Write-Host "== $Text" -ForegroundColor Cyan }
function Ok([string]$Text) { Write-Host "   OK  $Text" -ForegroundColor Green }
function Warn([string]$Text) { Write-Host "   !!  $Text" -ForegroundColor Yellow }

function Ask([string]$Question) {
    if ($Unattended) { throw "Needed an answer but running unattended: $Question" }
    return Read-Host "   $Question"
}

function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Get-EntrySha256($Entry) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $stream = $Entry.Open()
    try { return (($sha.ComputeHash($stream) | ForEach-Object { $_.ToString('x2') }) -join '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function Test-Writable([string]$Dir) {
    $probe = Join-Path $Dir ('.hundobuddy-write-test-' + [guid]::NewGuid().ToString('N'))
    try { [IO.File]::WriteAllText($probe, 'x'); Remove-Item -LiteralPath $probe -Force; return $true }
    catch { return $false }
}

function Test-IsAdmin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Plain .NET path calls on purpose: Join-Path and Test-Path throw for drives that don't exist,
# such as an unplugged drive still listed as a Steam library.
function Test-Subnautica([string]$Dir) {
    if (-not $Dir) { return $false }
    try {
        return ([IO.File]::Exists([IO.Path]::Combine($Dir, 'Subnautica.exe')) -and
                [IO.File]::Exists([IO.Path]::Combine($Dir, 'Subnautica_Data\Managed\Assembly-CSharp.dll')))
    } catch { return $false }
}

function Find-Subnautica {
    $found = @()
    $steam = $null
    try { $steam = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction Stop).SteamPath } catch { }
    if ($steam) {
        $steam = $steam.Replace('/', '\')
        $libraries = @($steam)
        $vdf = [IO.Path]::Combine($steam, 'steamapps\libraryfolders.vdf')
        if ([IO.File]::Exists($vdf)) {
            foreach ($line in [IO.File]::ReadAllLines($vdf)) {
                if ($line -match '^\s*"path"\s+"(.+)"\s*$') { $libraries += $Matches[1].Replace('\\', '\') }
            }
        }
        foreach ($lib in ($libraries | Select-Object -Unique)) {
            try {
                $manifest = [IO.Path]::Combine($lib, "steamapps\appmanifest_$SteamAppId.acf")
                if (-not [IO.File]::Exists($manifest)) { continue }
                $installDir = 'Subnautica'
                foreach ($line in [IO.File]::ReadAllLines($manifest)) {
                    if ($line -match '^\s*"installdir"\s+"(.+)"\s*$') { $installDir = $Matches[1] }
                }
                $candidate = [IO.Path]::Combine($lib, "steamapps\common\$installDir")
                if (Test-Subnautica $candidate) { $found += $candidate }
            } catch { continue }
        }
    }
    foreach ($epic in @("$env:ProgramFiles\Epic Games\Subnautica", 'C:\Program Files\Epic Games\Subnautica')) {
        if (Test-Subnautica $epic) { $found += $epic }
    }
    # Windows paths ignore case, and Steam reports the same library in different cases.
    $unique = [ordered]@{}
    foreach ($dir in $found) {
        $key = [IO.Path]::GetFullPath($dir).TrimEnd('\').ToLowerInvariant()
        if (-not $unique.Contains($key) -or ($unique[$key] -ceq $unique[$key].ToLowerInvariant())) { $unique[$key] = [IO.Path]::GetFullPath($dir).TrimEnd('\') }
    }
    return @($unique.Values)
}

function Test-Dotnet9 {
    $dir = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.NETCore.App'
    if (-not (Test-Path -LiteralPath $dir)) { return $false }
    return [bool](Get-ChildItem -LiteralPath $dir -Directory | Where-Object { $_.Name -like '9.*' })
}

function Get-RunningGameProcesses {
    return @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -in @('Subnautica', 'Nitrox.Launcher', 'Nitrox.Server.Subnautica', 'NitroxServer-Subnautica')
    })
}

# Writes a shortcut through Explorer's own object. The usual WScript.Shell fails when a folder name has letters
# from another alphabet than the one Windows is set to.
function Save-Shortcut([string]$Path, [string]$Target, [string]$Arguments, [string]$WorkingDirectory, [string]$Icon, [string]$Description) {
    [IO.File]::WriteAllBytes($Path, (New-Object byte[] 0))
    $link = (New-Object -ComObject Shell.Application).NameSpace([string](Split-Path -Parent $Path)).ParseName([string](Split-Path -Leaf $Path)).GetLink
    $link.Path = $Target
    $link.Arguments = $Arguments
    $link.WorkingDirectory = $WorkingDirectory
    $link.Description = $Description
    $link.SetIconLocation($Icon, 0)
    $link.Save()
}

# Uninstall.bat works from this record. It is saved before each change, never after, so a setup that stops halfway
# can be undone too.
function Save-State {
    $script:state | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $script:stateFile -Encoding UTF8
}

$state = $null
$logDir = Join-Path $StateDir 'logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$logFile = Join-Path $logDir ("install-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')
Start-Transcript -LiteralPath $logFile -Append | Out-Null
$exitCode = 0

try {
    Say ''
    Say "HundoBuddy friend setup $SetupVersion" 'White'
    Say 'Installs Nitrox 1.8.1, BepInEx, SubmersedVR and HundoBuddy for Subnautica VR co-op.'

    # 1. Files in this package
    Step 'Checking the setup files'
    if (-not (Test-Path -LiteralPath $Payload)) {
        throw 'The payload folder is missing. Extract the whole zip first (right-click it, Extract All), then run Install.bat from the extracted folder.'
    }
    foreach ($key in $Files.Keys) {
        $path = Join-Path $Payload $Files[$key].Name
        if (-not (Test-Path -LiteralPath $path)) { throw "Missing $($Files[$key].Name). Re-extract the zip." }
        if ((Get-Sha256 $path) -ne $Files[$key].Sha256) { throw "$($Files[$key].Name) is damaged or was changed. Download the zip again." }
        $Files[$key].Path = $path
    }
    Ok 'All 4 packages are present and match their checksums.'

    # 2. Find the game
    Step 'Finding Subnautica'
    if ($GameDir) {
        if (-not (Test-Subnautica $GameDir)) { throw "Subnautica wasn't found in $GameDir." }
    } else {
        $candidates = @(Find-Subnautica)
        if ($candidates.Count -eq 1) {
            $GameDir = $candidates[0]
        } elseif ($candidates.Count -gt 1) {
            Say '   Found more than one copy:'
            for ($i = 0; $i -lt $candidates.Count; $i++) { Say "     [$($i + 1)] $($candidates[$i])" }
            $pick = Ask "Type the number of the copy you play"
            $GameDir = $candidates[[int]$pick - 1]
        } else {
            Warn "Couldn't find Subnautica automatically."
            $GameDir = (Ask 'Paste the folder that contains Subnautica.exe').Trim('"', ' ')
            if (-not (Test-Subnautica $GameDir)) { throw "Subnautica wasn't found in $GameDir." }
        }
    }
    $GameDir = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
    if ($GameDir -match '\\WindowsApps\\') { throw 'This is the Microsoft Store version, which SubmersedVR does not support. Use the Steam or Epic version.' }
    Ok "Subnautica: $GameDir"

    $dotnetPresent = Test-Dotnet9
    if ($DetectOnly) {
        Ok ".NET 9 runtime installed: $dotnetPresent"
        Ok "Nitrox would be installed to: $NitroxDir"
        Say ''
        Say 'Detect-only run: nothing was changed.' 'White'
        return
    }

    # 3. Permissions
    if (-not (Test-Writable $GameDir)) {
        if (Test-IsAdmin) { throw "Can't write to $GameDir even as administrator." }
        Warn 'The game folder needs administrator permission. Windows will ask you to allow it.'
        $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$ScriptPath`"", '-GameDir', "`"$GameDir`"",
                     '-NitroxDir', "`"$NitroxDir`"", '-BackupRoot', "`"$BackupRoot`"", '-StateDir', "`"$StateDir`"", '-RegistryPath', "`"$RegistryPath`"")
        if ($NoShortcuts) { $argList += '-NoShortcuts' }
        if ($SkipDotnet) { $argList += '-SkipDotnet' }
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList $argList -Verb RunAs -Wait -PassThru
        $exitCode = $p.ExitCode
        return
    }

    # 4. Close the game and Nitrox
    Step 'Checking nothing is running'
    while (-not $IgnoreRunning) {
        $running = @(Get-RunningGameProcesses)
        if ($running.Count -eq 0) { break }
        $names = ($running | ForEach-Object { $_.ProcessName } | Select-Object -Unique) -join ', '
        Warn "Please close: $names"
        [void](Ask 'Press Enter once they are closed')
    }
    Ok 'Subnautica and Nitrox are closed.'

    # 5. Back up
    Step 'Backing up your saves and settings'
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $backup = Join-Path $BackupRoot "Subnautica-Mod-Backup-$stamp"
    New-Item -ItemType Directory -Force -Path $backup | Out-Null
    $snap = Join-Path $GameDir 'SNAppData'
    if (Test-Path -LiteralPath $snap) { Copy-Item -LiteralPath $snap -Destination (Join-Path $backup 'game-SNAppData') -Recurse }
    $lowSaves = Join-Path $env:USERPROFILE 'AppData\LocalLow\Unknown Worlds\Subnautica'
    if (Test-Path -LiteralPath $lowSaves) {
        $size = [long](Get-ChildItem -LiteralPath $lowSaves -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
        if ($size -lt 500MB) { Copy-Item -LiteralPath $lowSaves -Destination (Join-Path $backup 'LocalLow-Subnautica') -Recurse }
        else { Warn 'Skipped backing up LocalLow\Unknown Worlds\Subnautica (over 500 MB).' }
    }
    # A newer Nitrox converts older multiplayer worlds the first time it opens them.
    $worlds = Join-Path $env:APPDATA 'Nitrox\saves'
    if (Test-Path -LiteralPath $worlds) {
        $size = [long](Get-ChildItem -LiteralPath $worlds -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
        if ($size -lt 500MB) { Copy-Item -LiteralPath $worlds -Destination (Join-Path $backup 'Nitrox-saves') -Recurse }
        else { Warn "Skipped backing up your Nitrox worlds (over 500 MB): $worlds" }
    }
    $state = [ordered]@{
        SetupVersion = $SetupVersion; InstalledAt = (Get-Date).ToString('s'); GameDir = $GameDir; NitroxDir = $NitroxDir
        RegistryPath = $RegistryPath; BackupDir = $backup; BepInExExisted = (Test-Path -LiteralPath (Join-Path $GameDir 'BepInEx'))
        Files = @(); Moved = @(); NitroxInstalled = $false; NitroxMovedTo = $null; RegistryKeyCreated = $false; Registry = @()
        Shortcuts = @(); ShortcutBackups = @(); DotnetInstalled = $false; BepInExBefore = @(); PreviousStateFile = $null
    }
    # BepInEx writes logs, caches and configs while the game runs. Remember what was there before,
    # so Uninstall.bat can remove only what appeared afterwards.
    $bepDir = Join-Path $GameDir 'BepInEx'
    if ($state.BepInExExisted) {
        $state.BepInExBefore = @(Get-ChildItem -LiteralPath $bepDir -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($GameDir.Length + 1) })
    }
    $stateFile = Join-Path $backup 'install-state.json'
    # Chain to any earlier install, so running Uninstall.bat again undoes that one too.
    $pointerFile = Join-Path $StateDir 'last-install.txt'
    if (Test-Path -LiteralPath $pointerFile) {
        $previous = (Get-Content -LiteralPath $pointerFile -Raw).Trim()
        if ($previous -and (Test-Path -LiteralPath $previous)) { $state.PreviousStateFile = $previous }
    }
    Save-State
    Set-Content -LiteralPath $pointerFile -Value $stateFile -Encoding UTF8
    Ok "Backup folder: $backup"

    # 6. Move old conflicting mods aside
    Step 'Removing old conflicting mods'
    $state.Moved = @($Conflicts | Where-Object { Test-Path -LiteralPath (Join-Path $GameDir $_) } | ForEach-Object { [ordered]@{ Rel = $_; BackupRel = "moved\$_" } })
    Save-State
    foreach ($m in $state.Moved) {
        $dst = Join-Path $backup $m.BackupRel
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
        Move-Item -LiteralPath (Join-Path $GameDir $m.Rel) -Destination $dst
        Ok "Moved $($m.Rel) into the backup."
    }
    if ($state.Moved.Count -eq 0) { Ok 'None found.' }

    # 7. Install the mods into the game folder
    Step 'Installing BepInEx, SubmersedVR and HundoBuddy'
    $written = @{}
    foreach ($key in $ModOrder) {
        $zip = [IO.Compression.ZipFile]::OpenRead($Files[$key].Path)
        try {
            # First look at every file and back up what gets replaced, then save the record, then write.
            $count = 0; $todo = @()
            foreach ($entry in $zip.Entries) {
                if ($entry.FullName.EndsWith('/')) { continue }
                $rel = $entry.FullName.Replace('/', '\')
                $dest = [IO.Path]::GetFullPath((Join-Path $GameDir $rel))
                if (-not $dest.StartsWith($GameDir + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Unsafe path in $($Files[$key].Name): $rel" }
                $hash = Get-EntrySha256 $entry
                if ($written.ContainsKey($rel)) {
                    if ($written[$rel] -ne $hash) { throw "$rel differs between two packages." }
                    continue
                }
                $action = 'added'; $backupRel = $null
                if (Test-Path -LiteralPath $dest) {
                    if ((Get-Sha256 $dest) -eq $hash) {
                        $action = 'unchanged'
                    } else {
                        $action = 'replaced'; $backupRel = "game-files\$rel"
                        $saved = Join-Path $backup $backupRel
                        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $saved) | Out-Null
                        Copy-Item -LiteralPath $dest -Destination $saved
                    }
                }
                if ($action -ne 'unchanged') { $todo += @{ Entry = $entry; Dest = $dest; Hash = $hash; Rel = $rel } }
                $written[$rel] = $hash
                $state.Files += [ordered]@{ Rel = $rel; Sha256 = $hash; Action = $action; BackupRel = $backupRel; Package = $Files[$key].Name }
                $count++
            }
            Save-State
            foreach ($t in $todo) {
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $t.Dest) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($t.Entry, $t.Dest, $true)
                if ((Get-Sha256 $t.Dest) -ne $t.Hash) { throw "Verification failed for $($t.Rel)." }
            }
            Ok "$($Files[$key].Name): $count files"
        } finally { $zip.Dispose() }
    }

    # 8. Install Nitrox
    Step 'Installing Nitrox 1.8.1'
    if (Test-Path -LiteralPath $NitroxDir) {
        $old = Join-Path $backup 'previous-Nitrox'
        $state.NitroxMovedTo = $old
        Save-State
        Move-Item -LiteralPath $NitroxDir -Destination $old
        Ok 'Moved your existing Nitrox folder into the backup.'
    }
    $state.NitroxInstalled = $true
    Save-State
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $NitroxDir) | Out-Null
    [IO.Compression.ZipFile]::ExtractToDirectory($Files.Nitrox.Path, $NitroxDir)
    $launcher = Join-Path $NitroxDir 'Nitrox.Launcher.exe'
    if (-not (Test-Path -LiteralPath $launcher)) { throw 'Nitrox.Launcher.exe is missing after extraction.' }
    Ok "Nitrox installed to $NitroxDir"

    # 9. Nitrox settings: game folder and VR launch option
    Step 'Setting Nitrox options'
    $settings = [ordered]@{ PreferredGamePath = $GameDir; SubnauticaLaunchArguments = $LaunchArguments }
    $state.RegistryKeyCreated = -not (Test-Path -Path $RegistryPath)
    foreach ($name in $settings.Keys) {
        $previous = $null; $existed = $false
        try { $previous = (Get-ItemProperty -Path $RegistryPath -Name $name -ErrorAction Stop).$name; $existed = $true } catch { }
        $state.Registry += [ordered]@{ Name = $name; Existed = $existed; Previous = $previous }
    }
    Save-State
    if ($state.RegistryKeyCreated) { New-Item -Path $RegistryPath -Force | Out-Null }
    foreach ($name in $settings.Keys) { Set-ItemProperty -Path $RegistryPath -Name $name -Value $settings[$name] -Type String }
    Ok "Game folder set, and launch arguments set to $LaunchArguments"

    # 10. .NET 9 runtime for the Nitrox launcher
    Step 'Checking the .NET 9 runtime (needed by the Nitrox launcher)'
    if ($dotnetPresent) {
        Ok 'Already installed.'
    } elseif ($SkipDotnet) {
        Warn 'Skipped by request.'
    } else {
        $exe = Join-Path $env:TEMP "dotnet-runtime-$DotnetVersion-win-x64.exe"
        try {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Say "   Downloading .NET $DotnetVersion from Microsoft..."
            Invoke-WebRequest -Uri $DotnetUrl -OutFile $exe -UseBasicParsing
            if ((Get-FileHash -LiteralPath $exe -Algorithm SHA512).Hash.ToLowerInvariant() -ne $DotnetSha512) { throw 'The downloaded file failed its checksum.' }
            Say '   Installing. Windows may ask for permission.'
            $p = Start-Process -FilePath $exe -ArgumentList '/install', '/quiet', '/norestart' -Verb RunAs -Wait -PassThru
            if (($p.ExitCode -ne 0) -and ($p.ExitCode -ne 3010)) { throw "The installer exited with code $($p.ExitCode)." }
            if (-not (Test-Dotnet9)) { throw 'It still is not detected after installing.' }
            $state.DotnetInstalled = $true
            Ok ".NET $DotnetVersion installed."
        } catch {
            Warn ".NET 9 could not be installed automatically: $($_.Exception.Message)"
            Warn 'Install the .NET 9 Runtime (x64) from https://dotnet.microsoft.com/download/dotnet/9.0 before opening Nitrox.'
        } finally {
            if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force -ErrorAction SilentlyContinue }
        }
    }

    # 11. Shortcuts
    if (-not $NoShortcuts) {
        Step 'Adding shortcuts'
        # Play.bat updates HundoBuddy if there is a new version, then opens Nitrox.
        $play = Join-Path $GameDir 'BepInEx\plugins\HundoBuddy\updater\Play.bat'
        if (-not $ShortcutFolders) { $ShortcutFolders = @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) }
        foreach ($folder in $ShortcutFolders) {
            $lnkPath = Join-Path $folder $ShortcutName
            $savedName = ''
            if (Test-Path -LiteralPath $lnkPath) {
                $savedName = "shortcut-$($state.Shortcuts.Count).lnk"
                Copy-Item -LiteralPath $lnkPath -Destination (Join-Path $backup $savedName)
            }
            $state.Shortcuts += $lnkPath
            $state.ShortcutBackups += $savedName
        }
        Save-State
        try {
            # They start in the game folder: an open window would otherwise keep Uninstall.bat from removing Nitrox.
            foreach ($lnkPath in $state.Shortcuts) {
                Save-Shortcut $lnkPath $play "`"$launcher`"" $GameDir $launcher 'Updates HundoBuddy, then opens Nitrox for Subnautica VR'
            }
            Ok "Desktop and Start menu: $($ShortcutName.Replace('.lnk', ''))"
        } catch {
            Warn "The shortcuts could not be made: $($_.Exception.Message)"
            Warn "Everything else is installed. Start the game with $play"
        }
    }

    # 12. The complete record
    Save-State

    $added = @($state.Files | Where-Object { $_.Action -eq 'added' }).Count
    $replaced = @($state.Files | Where-Object { $_.Action -eq 'replaced' }).Count
    Say ''
    Say 'All done.' 'Green'
    Say "   Mod files: $added added, $replaced replaced (originals kept in the backup)."
    Say "   Backup and undo info: $backup"
    Say ''
    Say 'To play:' 'White'
    Say '   1. Start Steam, and do the "Before you play" steps in READ ME FIRST.txt.'
    Say '   2. For VR, connect your headset to SteamVR first (Virtual Desktop or Steam Link).'
    Say "   3. Open 'Nitrox (Subnautica VR)' from your desktop and press Play."
    Say '      It also keeps HundoBuddy up to date, so always start it from there.'
    Say '   4. In the game, open Multiplayer, choose Add server, and enter the address and port your host sent you.'
    Say ''
    Say 'To undo everything, run Uninstall.bat.'
} catch {
    $exitCode = 1
    Say ''
    Say "Setup stopped: $($_.Exception.Message)" 'Red'
    if ($state) { Say 'Fix the problem and run Install.bat again, or run Uninstall.bat to undo what was done so far.' 'Red' }
    else { Say 'Nothing was changed.' 'Red' }
    Say "Log file: $logFile" 'Red'
} finally {
    Stop-Transcript | Out-Null
    if (-not $Unattended) { [void](Read-Host "`nPress Enter to close") }
}
exit $exitCode
