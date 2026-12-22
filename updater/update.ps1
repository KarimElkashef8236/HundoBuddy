# HundoBuddy updater: gets the newest HundoBuddy release from GitHub, so everyone you play with has the same version.
# Windows PowerShell 5.1 compatible. Keep this file ASCII-only.
#
# Two ways to run it:
#   - "Play.bat" next to this file, which the "Nitrox (Subnautica VR)" shortcut uses: updates if needed, then
#     opens Nitrox. No internet or a failed update never stops you from playing.
#   - "Update HundoBuddy.bat" from HundoBuddy-Updater.zip: updates (or installs) once, and points your shortcut
#     at Play.bat so it stays up to date from then on.
#
# What it may change: files in BepInEx\plugins\HundoBuddy, and Subnautica_Data\Managed\Valve.Newtonsoft.Json.dll.
# It only downloads from the one GitHub repository below, and checks the file against the checksum GitHub
# publishes for it. The previous version is kept in BepInEx\HundoBuddy-backup.

param(
    [switch]$Play,
    [switch]$Setup,
    [string]$NitroxExe,
    [string]$GameDir,
    [switch]$Unattended,
    # Used by the script itself, when the game folder needs administrator permission.
    [string]$InstallZip,
    [string]$InstallSha256,
    [string]$InstallVersion,
    # Testing only.
    [string]$Api = 'https://api.github.com/repos/KarimElkashef8236/HundoBuddy/releases/latest',
    [string]$DownloadPrefix = 'https://github.com/KarimElkashef8236/HundoBuddy/releases/download/',
    [string[]]$ShortcutFolders,
    [string]$LogDir = (Join-Path $env:LOCALAPPDATA 'HundoBuddySetup\logs'),
    [switch]$IgnoreRunning
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$ScriptPath = $MyInvocation.MyCommand.Path
$PluginRel = 'BepInEx\plugins\HundoBuddy'
$DllRel = "$PluginRel\HundoBuddy.dll"
$PlayRel = "$PluginRel\updater\Play.bat"
$AllowedExtra = 'Subnautica_Data\Managed\Valve.Newtonsoft.Json.dll'
$ShortcutName = 'Nitrox (Subnautica VR).lnk'
$MaxDownload = 20MB
$MaxUnpacked = 100MB

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }
function Ok([string]$Text) { Write-Host "   OK  $Text" -ForegroundColor Green }
function Warn([string]$Text) { Write-Host "   !!  $Text" -ForegroundColor Yellow }

function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return (($sha.ComputeHash($Bytes) | ForEach-Object { $_.ToString('x2') }) -join '') } finally { $sha.Dispose() }
}

# Downloads with a limit on the whole transfer. PowerShell's own time limit stops counting once the answer starts,
# so a connection that stalls halfway would keep Nitrox from opening for five minutes.
function Get-Url([string]$Url, [int]$Seconds) {
    $client = New-Object Net.WebClient
    $client.Headers.Add('User-Agent', 'HundoBuddy-Updater')
    try {
        $task = $client.DownloadDataTaskAsync($Url)
        if (-not ([IAsyncResult]$task).AsyncWaitHandle.WaitOne($Seconds * 1000)) {
            $client.CancelAsync()
            throw "No complete answer within $Seconds seconds."
        }
        if ($task.IsFaulted) { throw $task.Exception.GetBaseException().Message }
        return , $task.Result
    } finally { $client.Dispose() }
}

function Test-Subnautica([string]$Dir) {
    if (-not $Dir) { return $false }
    try {
        return ([IO.File]::Exists([IO.Path]::Combine($Dir, 'Subnautica.exe')) -and
                [IO.Directory]::Exists([IO.Path]::Combine($Dir, 'Subnautica_Data\Managed')))
    } catch { return $false }
}

function Find-Subnautica {
    # The copy this script is installed in, then the one Nitrox uses, then Steam's libraries, then Epic's default.
    $candidates = @()
    try { $candidates += [IO.Path]::GetFullPath([IO.Path]::Combine((Split-Path -Parent $ScriptPath), '..\..\..\..')) } catch { }
    try { $candidates += (Get-ItemProperty -Path 'HKCU:\SOFTWARE\Nitrox' -Name PreferredGamePath -ErrorAction Stop).PreferredGamePath } catch { }
    try {
        $steam = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction Stop).SteamPath.Replace('/', '\')
        $candidates += [IO.Path]::Combine($steam, 'steamapps\common\Subnautica')
        foreach ($line in [IO.File]::ReadAllLines([IO.Path]::Combine($steam, 'steamapps\libraryfolders.vdf'))) {
            if ($line -match '^\s*"path"\s+"(.+)"\s*$') { $candidates += [IO.Path]::Combine($Matches[1].Replace('\\', '\'), 'steamapps\common\Subnautica') }
        }
    } catch { }
    $candidates += [IO.Path]::Combine($env:ProgramFiles, 'Epic Games\Subnautica')
    foreach ($dir in $candidates) { if (Test-Subnautica $dir) { return $dir.TrimEnd('\') } }
    return $null
}

function Test-Writable([string]$Dir) {
    $probe = Join-Path $Dir ('.hundobuddy-write-test-' + [guid]::NewGuid().ToString('N'))
    try { [IO.File]::WriteAllText($probe, 'x'); Remove-Item -LiteralPath $probe -Force; return $true } catch { return $false }
}

function Test-IsAdmin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-DllVersion([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($Path)
    return New-Object Version($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart)
}

function Get-RunningGame {
    if ($IgnoreRunning) { return @() }
    return @(Get-Process -ErrorAction SilentlyContinue |
             Where-Object { $_.ProcessName -in @('Subnautica', 'Nitrox.Launcher', 'Nitrox.Server.Subnautica') } |
             ForEach-Object { $_.ProcessName } | Select-Object -Unique)
}

# The newest release: its version, download address and checksum. Throws when offline or if anything looks off.
function Get-LatestRelease {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $release = [Text.Encoding]::UTF8.GetString((Get-Url $Api 8)) | ConvertFrom-Json
    if ([string]$release.tag_name -notmatch '^v(\d{1,3})\.(\d{1,3})\.(\d{1,3})$') { throw "Unexpected release name '$($release.tag_name)'." }
    $version = New-Object Version([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    $name = "HundoBuddy-$version.zip"
    $asset = @($release.assets | Where-Object { $_.name -ceq $name })
    if ($asset.Count -ne 1) { throw "Release $version has no $name." }
    $asset = $asset[0]
    $url = [string]$asset.browser_download_url
    if ($url -cne "$DownloadPrefix$($release.tag_name)/$name") { throw 'The download address is not the expected one.' }
    if ([string]$asset.digest -notmatch '^sha256:([0-9a-f]{64})$') { throw 'GitHub gave no checksum for the download.' }
    $sha = $Matches[1]
    if ([long]$asset.size -gt $MaxDownload) { throw 'The download is far bigger than expected.' }
    return @{ Version = $version; Url = $url; Sha256 = $sha }
}

# Installs a downloaded release zip. All or nothing: if anything fails, the old files are put back.
function Install-Release([byte[]]$Bytes, [Version]$Version, [string]$Game) {
    $stage = Join-Path $Game 'BepInEx\HundoBuddy-update'
    $backup = Join-Path $Game 'BepInEx\HundoBuddy-backup'
    $files = @()
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    try {
        # Unpack next to the game first. Any file outside the allowed places stops the update.
        $zip = New-Object IO.Compression.ZipArchive((New-Object IO.MemoryStream(, $Bytes)), [IO.Compression.ZipArchiveMode]::Read)
        try {
            $total = 0
            foreach ($entry in $zip.Entries) {
                $rel = $entry.FullName.Replace('/', '\')
                if ($rel.EndsWith('\')) { continue }
                $inPlugin = $rel -match '^BepInEx\\plugins\\HundoBuddy(\\[A-Za-z0-9_][A-Za-z0-9 ._-]*)+$'
                if (($rel -match '\.\.') -or -not ($inPlugin -or ($rel -eq $AllowedExtra))) { throw "The download contains an unexpected file: $rel" }
                $total += $entry.Length
                if ($total -gt $MaxUnpacked) { throw 'The download unpacks to far more than expected.' }
                $dest = Join-Path $stage $rel
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
                $files += $rel
            }
        } finally { $zip.Dispose() }
        $inside = Get-DllVersion (Join-Path $stage $DllRel)
        if ($inside -ne $Version) { throw "The download contains HundoBuddy '$inside' instead of $Version." }

        if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Recurse -Force }
        # The DLL carries the version number, so it goes last: an update cut off halfway is then done again next time.
        $files = @($files | Where-Object { $_ -ne $DllRel }) + $DllRel
        $done = @()
        try {
            foreach ($rel in $files) {
                $dest = Join-Path $Game $rel
                $saved = $null
                if (Test-Path -LiteralPath $dest) {
                    $saved = Join-Path $backup $rel
                    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $saved) | Out-Null
                    Copy-Item -LiteralPath $dest -Destination $saved -Force
                }
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
                $done += , @($dest, $saved)
                Copy-Item -LiteralPath (Join-Path $stage $rel) -Destination $dest -Force
            }
        } catch {
            $problem = $_.Exception.Message
            foreach ($pair in $done) {
                try {
                    if ($pair[1]) { Copy-Item -LiteralPath $pair[1] -Destination $pair[0] -Force }
                    elseif (Test-Path -LiteralPath $pair[0]) { Remove-Item -LiteralPath $pair[0] -Force }
                } catch { $problem += " Could not put back $($pair[0]); a copy is in $backup." }
            }
            throw $problem
        }
    } finally {
        if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# Asks Windows for permission and runs just the install step as administrator. The checksum goes along on the
# command line and is checked again there, so swapping the downloaded file in between achieves nothing.
function Install-Elevated([byte[]]$Bytes, $Release, [string]$Game) {
    Warn 'The game folder needs administrator permission. Windows will ask you to allow it.'
    $temp = Join-Path ([IO.Path]::GetTempPath()) ("HundoBuddy-" + [guid]::NewGuid().ToString('N') + '.zip')
    [IO.File]::WriteAllBytes($temp, $Bytes)
    try {
        $p = Start-Process -FilePath 'powershell.exe' -Verb RunAs -Wait -PassThru -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$ScriptPath`"", '-GameDir', "`"$Game`"", '-InstallZip', "`"$temp`"",
            '-InstallSha256', $Release.Sha256, '-InstallVersion', "$($Release.Version)")
        if ($p.ExitCode -ne 0) { throw 'The update could not be installed with administrator permission.' }
    } finally { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
}

# Whether the installed updater is all there, judging by the last line of both files. A damaged one can't repair
# itself, so it has to be replaced even if the version is right.
function Test-Updater([string]$Game) {
    try {
        $dir = Join-Path $Game "$PluginRel\updater"
        return (([IO.File]::ReadAllText((Join-Path $dir 'update.ps1')) -match '\nexit \$exitCode\s*\z') -and
                ([IO.File]::ReadAllText((Join-Path $dir 'Play.bat')) -match '\n\)\s*\z'))
    } catch { return $false }
}

function Install-Update($Release, [string]$Game) {
    # Opened twice by accident: the second one waits, because two updates at once would undo each other.
    $name = 'Local\HundoBuddyUpdater-' + (Get-BytesSha256 ([Text.Encoding]::UTF8.GetBytes($Game.ToLowerInvariant()))).Substring(0, 16)
    $mutex = New-Object Threading.Mutex($false, $name)
    try {
        try {
            $mine = $mutex.WaitOne(0)
            if (-not $mine) { Say '   Waiting for the update in the other HundoBuddy window...'; $mine = $mutex.WaitOne(60000) }
        } catch [Threading.AbandonedMutexException] { $mine = $true }
        if (-not $mine) { throw 'The update in the other HundoBuddy window has not finished.' }
        try {
            # The other window may just have done it.
            if (((Get-DllVersion (Join-Path $Game $DllRel)) -eq $Release.Version) -and (Test-Updater $Game)) { return }
            $bytes = Get-Url $Release.Url 30
            if ((Get-BytesSha256 $bytes) -cne $Release.Sha256) { throw 'The download is damaged: its checksum does not match.' }
            if ((Test-Writable $Game) -or (Test-IsAdmin)) { Install-Release $bytes $Release.Version $Game }
            else { Install-Elevated $bytes $Release $Game }
        } finally { $mutex.ReleaseMutex() }
    } finally { $mutex.Dispose() }
}

# Returns the version that is installed afterwards.
function Update-HundoBuddy([string]$Game) {
    $installed = Get-DllVersion (Join-Path $Game $DllRel)
    Say 'Checking for a new HundoBuddy version...'
    $release = Get-LatestRelease
    $complete = Test-Updater $Game
    if ($installed -and (($installed -gt $release.Version) -or (($installed -eq $release.Version) -and $complete))) {
        Ok "HundoBuddy $installed is up to date."
        return $installed
    }
    if ($installed) { Say "   Updating HundoBuddy $installed to $($release.Version)..." } else { Say "   Installing HundoBuddy $($release.Version)..." }

    while ($true) {
        $running = @(Get-RunningGame)
        if ($running.Count -eq 0) { break }
        if ($Unattended) { throw "$($running -join ', ') is running, so the update has to wait." }
        Warn "Please close: $($running -join ', ')"
        $answer = Read-Host '   Press Enter once closed, or type S and Enter to skip the update'
        if ($answer -match '^\s*s') { throw 'Update skipped.' }
    }

    Install-Update $release $Game
    $now = Get-DllVersion (Join-Path $Game $DllRel)
    if ($now -ne $release.Version) { throw "HundoBuddy is still at version '$now'." }
    Ok "HundoBuddy is now $now."
    return $now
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

# Points the "Nitrox (Subnautica VR)" shortcuts at Play.bat, keeping the Nitrox they opened before.
function Set-Shortcuts([string]$Game) {
    $play = Join-Path $Game $PlayRel
    if (-not (Test-Path -LiteralPath $play)) { throw 'This HundoBuddy version has no updater inside.' }
    $folders = $ShortcutFolders
    if (-not $folders) { $folders = @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) }
    $shell = New-Object -ComObject Shell.Application

    $nitrox = $NitroxExe
    foreach ($folder in $folders) {
        $path = Join-Path $folder $ShortcutName
        if ($nitrox -or -not (Test-Path -LiteralPath $path)) { continue }
        try { $link = $shell.NameSpace([string]$folder).ParseName($ShortcutName).GetLink } catch { continue }
        if ($link.Path -like '*\Nitrox.Launcher.exe') { $nitrox = $link.Path }
        elseif ($link.Arguments -match '"([^"]+\\Nitrox\.Launcher\.exe)"') { $nitrox = $Matches[1] }
    }
    if (-not $nitrox) { $nitrox = Join-Path $env:LOCALAPPDATA 'Programs\Nitrox\Nitrox.Launcher.exe' }
    while (-not $Unattended -and -not (Test-Path -LiteralPath $nitrox)) {
        $answer = (Read-Host '   Where is Nitrox? Paste the folder that contains Nitrox.Launcher.exe, or press Enter to skip').Trim('"', ' ')
        if (-not $answer) { break }
        $nitrox = if ($answer -like '*.exe') { $answer } else { [IO.Path]::Combine($answer, 'Nitrox.Launcher.exe') }
    }
    if (-not (Test-Path -LiteralPath $nitrox)) {
        Warn "Nitrox wasn't found, so no shortcut was made. Run this again with -NitroxExe and the path of Nitrox.Launcher.exe."
        return
    }
    foreach ($folder in $folders) {
        $path = Join-Path $folder $ShortcutName
        $before = if (Test-Path -LiteralPath $path) { [IO.File]::ReadAllBytes($path) } else { $null }
        # It starts in the game folder: an open window would otherwise keep the Nitrox folder from being removed.
        try { Save-Shortcut $path $play "`"$nitrox`"" $Game $nitrox 'Updates HundoBuddy, then opens Nitrox for Subnautica VR' }
        catch {
            if ($before) { [IO.File]::WriteAllBytes($path, $before) } else { Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue }
            Warn "The shortcut could not be made: $($_.Exception.Message)"
            Warn "To play, open $play"
            return
        }
    }
    Ok "The shortcut '$($ShortcutName.Replace('.lnk', ''))' on your desktop now updates HundoBuddy before it opens Nitrox."
}

function Open-Nitrox {
    if (-not $NitroxExe) { $script:NitroxExe = Join-Path $env:LOCALAPPDATA 'Programs\Nitrox\Nitrox.Launcher.exe' }
    if (-not (Test-Path -LiteralPath $NitroxExe)) { throw "Nitrox wasn't found at $NitroxExe." }
    Say 'Opening Nitrox...'
    Start-Process -FilePath $NitroxExe -WorkingDirectory (Split-Path -Parent $NitroxExe)
}

$exitCode = 0

# The administrator part: check the file again, install it, done.
if ($InstallZip) {
    try {
        if (-not (Test-Subnautica $GameDir)) { throw "Subnautica wasn't found in $GameDir." }
        $bytes = [IO.File]::ReadAllBytes($InstallZip)
        if ((Get-BytesSha256 $bytes) -ne $InstallSha256) { throw 'The downloaded file changed before it could be installed.' }
        Install-Release $bytes (New-Object Version($InstallVersion)) $GameDir.TrimEnd('\')
    } catch {
        Warn $_.Exception.Message
        Start-Sleep -Seconds 5
        $exitCode = 1
    }
    exit $exitCode
}

$transcript = $false
try {
    New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
    Start-Transcript -LiteralPath (Join-Path $LogDir 'update.log') -Force | Out-Null
    $transcript = $true
} catch { }

try {
    try {
        if (-not $GameDir) { $GameDir = Find-Subnautica }
        if (-not (Test-Subnautica $GameDir)) { throw "Subnautica wasn't found. Run this again with -GameDir and the folder that contains Subnautica.exe." }
        $GameDir = $GameDir.TrimEnd('\')
        if (-not (Test-Path -LiteralPath (Join-Path $GameDir 'BepInEx\core\BepInEx.dll'))) {
            throw 'BepInEx is not installed in this game. HundoBuddy needs BepInEx, SubmersedVR and Nitrox first.'
        }
        [void](Update-HundoBuddy $GameDir)
        if ($Setup) { Set-Shortcuts $GameDir }
    } catch {
        $exitCode = 1
        Warn "No update this time: $($_.Exception.Message)"
        if ($Play) {
            Say '   Starting anyway. If a friend has another version, hands may not show until you both match.'
            if (-not $Unattended) { Start-Sleep -Seconds 4 }
        }
    }
    if ($Play) { Open-Nitrox; $exitCode = 0 }
} catch {
    $exitCode = 1
    Warn $_.Exception.Message
    if ($Play -and -not $Unattended) { [void](Read-Host "`nPress Enter to close") }
} finally {
    if ($transcript) { try { Stop-Transcript | Out-Null } catch { } }
    if (-not $Play -and -not $Unattended) { [void](Read-Host "`nPress Enter to close") }
}
# Play.bat and Test-Updater look for this last line, to notice a damaged file.
exit $exitCode
