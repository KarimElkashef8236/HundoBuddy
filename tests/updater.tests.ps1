# Tests for updater\update.ps1 and Play.bat, against a fake game folder and a fake release server on this PC.
# Nothing here touches the real game, the real shortcuts or the internet. Run it with Windows PowerShell:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\updater.tests.ps1
# The parts don't depend on each other, so they can run at the same time: -Part use, -Part stops or -Part play.
# Keep this file ASCII-only.

param([ValidateSet('all', 'use', 'stops', 'play')][string]$Part = 'all')

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Project = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$Updater = Join-Path $Project 'updater\update.ps1'
$Work = Join-Path ([IO.Path]::GetTempPath()) ('HundoBuddyUpdaterTests-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$script:Passed = 0
$script:Failed = 0

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if ($Ok) { $script:Passed++ } else { $script:Failed++ }
    $line = $(if ($Ok) { 'PASS  ' } else { 'FAIL  ' }) + $Name
    if (-not $Ok -and $Detail) { $line += "`n----- output`n$Detail`n-----" }
    Write-Host $line
}

function New-Folder([string]$Path) { New-Item -ItemType Directory -Force -Path $Path | Out-Null; return $Path }

# A small DLL with a version number, standing in for HundoBuddy.dll.
function New-FakeDll([string]$Path, [string]$Version) {
    $name = 'V' + $Version.Replace('.', '_')
    Add-Type -TypeDefinition "[assembly: System.Reflection.AssemblyFileVersion(`"$Version.0`")] public class $name {}" -OutputAssembly $Path -OutputType Library
}

# Builds a release zip from a table of "path in the zip" -> "file or text to put there".
function New-Zip([string]$Path, $Entries) {
    $stream = [IO.File]::Create($Path)
    $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $Entries.Keys) {
            $entry = $zip.CreateEntry($name)
            $value = $Entries[$name]
            if (Test-Path -LiteralPath $value -ErrorAction SilentlyContinue) { $bytes = [IO.File]::ReadAllBytes($value) } else { $bytes = [Text.Encoding]::ASCII.GetBytes($value) }
            $s = $entry.Open(); $s.Write($bytes, 0, $bytes.Length); $s.Dispose()
        }
    } finally { $zip.Dispose(); $stream.Dispose() }
}

function Get-Sha([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

New-Folder $Work | Out-Null
$server = $null
try {
    # ---------- Fake release server ----------
    $probe = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0); $probe.Start(); $port = $probe.LocalEndpoint.Port; $probe.Stop()
    $web = New-Folder (Join-Path $Work 'web')
    $base = "http://localhost:$port/"
    $server = [PowerShell]::Create()
    [void]$server.AddScript({
        param($base, $web)
        $l = New-Object Net.HttpListener; $l.Prefixes.Add($base); $l.Start(); $stalled = @()
        while ($l.IsListening) {
            $c = $l.GetContext()
            if ($c.Request.Url.AbsolutePath -eq '/quit') { $c.Response.Close(); $l.Stop(); break }
            if ($c.Request.Url.AbsolutePath -like '*stall*') {
                # Starts to answer, then goes quiet.
                $c.Response.ContentLength64 = 5000; $c.Response.OutputStream.Write((New-Object byte[] 20), 0, 20); $c.Response.OutputStream.Flush()
                $stalled += $c; continue
            }
            $file = Join-Path $web ($c.Request.Url.AbsolutePath.TrimStart('/').Replace('/', '\'))
            if ([IO.File]::Exists($file)) { $b = [IO.File]::ReadAllBytes($file); $c.Response.ContentType = 'application/json'; $c.Response.OutputStream.Write($b, 0, $b.Length) }
            else { $c.Response.StatusCode = 404 }
            $c.Response.Close()
        }
    }).AddArgument($base).AddArgument($web)
    [void]$server.BeginInvoke()

    # Publishes a fake release and returns the parameters that make the updater use it.
    function Publish([string]$Name, [string]$Version, [string]$Zip, [string]$Digest = '', [string]$Tag = '', [string]$Url = '') {
        if (-not $Tag) { $Tag = "v$Version" }
        if (-not $Digest) { $Digest = 'sha256:' + (Get-Sha $Zip) }
        $dir = New-Folder (Join-Path $web "$Name\download\$Tag")
        Copy-Item -LiteralPath $Zip -Destination (Join-Path $dir "HundoBuddy-$Version.zip")
        if (-not $Url) { $Url = "$base$Name/download/$Tag/HundoBuddy-$Version.zip" }
        $json = @{ tag_name = $Tag; assets = @(@{ name = "HundoBuddy-$Version.zip"; digest = $Digest; size = (Get-Item -LiteralPath $Zip).Length; browser_download_url = $Url },
                                               @{ name = 'HundoBuddy-Updater.zip'; digest = 'sha256:00'; size = 1; browser_download_url = 'x' }) } | ConvertTo-Json -Depth 5
        [IO.File]::WriteAllText((Join-Path $web "$Name\latest"), $json)
        return @('-Api', "$base$Name/latest", '-DownloadPrefix', "$base$Name/download/")
    }

    # ---------- Fake files ----------
    $bin = New-Folder (Join-Path $Work 'bin')
    foreach ($v in '0.1.3', '0.2.0', '9.9.9') { New-FakeDll (Join-Path $bin "$v.dll") $v }
    $marker = Join-Path $Work 'nitrox-started.txt'
    $nitroxDir = New-Folder (Join-Path $Work 'Nitrox (app)')
    $nitrox = Join-Path $nitroxDir 'Nitrox.Launcher.exe'
    Add-Type -TypeDefinition "public class FakeNitrox { public static void Main() { System.IO.File.AppendAllText(@`"$marker`", System.Environment.CurrentDirectory + `"\n`"); } }" -OutputAssembly $nitrox -OutputType WindowsApplication

    $p = 'BepInEx/plugins/HundoBuddy'
    function Get-GoodEntries([string]$Dll) {
        return [ordered]@{ "$p/HundoBuddy.dll" = $Dll; "$p/README.md" = 'new readme'; "$p/updater/update.ps1" = $Updater
                           "$p/updater/Play.bat" = (Join-Path $Project 'updater\Play.bat'); 'Subnautica_Data/Managed/Valve.Newtonsoft.Json.dll' = 'json' }
    }
    $good = Join-Path $Work 'good.zip'
    New-Zip $good (Get-GoodEntries (Join-Path $bin '9.9.9.dll'))

    # A folder name with the characters that usually break scripts.
    $script:GameNumber = 0
    function New-Game([string]$Installed) {
        $script:GameNumber++
        $game = New-Folder (Join-Path $Work "Games (x86) & Co's\$script:GameNumber\Subnautica")
        New-Folder (Join-Path $game 'Subnautica_Data\Managed') | Out-Null
        New-Folder (Join-Path $game 'BepInEx\core') | Out-Null
        New-Folder (Join-Path $game 'BepInEx\config') | Out-Null
        Set-Content -LiteralPath (Join-Path $game 'Subnautica.exe') -Value 'x'
        Set-Content -LiteralPath (Join-Path $game 'BepInEx\core\BepInEx.dll') -Value 'x'
        Set-Content -LiteralPath (Join-Path $game 'BepInEx\config\gg.hundobuddy.nitroxvr.cfg') -Value 'my settings'
        if ($Installed) {
            New-Folder (Join-Path $game 'BepInEx\plugins\HundoBuddy') | Out-Null
            Copy-Item -LiteralPath (Join-Path $bin "$Installed.dll") -Destination (Join-Path $game 'BepInEx\plugins\HundoBuddy\HundoBuddy.dll')
            Set-Content -LiteralPath (Join-Path $game 'BepInEx\plugins\HundoBuddy\README.md') -Value 'old readme'
        }
        return $game
    }
    function Get-Installed([string]$Game) {
        $dll = Join-Path $Game 'BepInEx\plugins\HundoBuddy\HundoBuddy.dll'
        if (-not (Test-Path -LiteralPath $dll)) { return '' }
        $i = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll); return "$($i.FileMajorPart).$($i.FileMinorPart).$($i.FileBuildPart)"
    }
    # Every file in the game folder with its checksum, to prove that nothing changed.
    function Get-Fingerprint([string]$Game) {
        return (Get-ChildItem -LiteralPath $Game -Recurse -File -Force | Sort-Object FullName | ForEach-Object { $_.FullName + ' ' + (Get-Sha $_.FullName) }) -join "`n"
    }
    $logs = Join-Path $Work 'logs'
    function Start-Updater([string]$Game, [string[]]$More) {
        $quoted = @($More | ForEach-Object { if ($_ -match '^-\w+$') { $_ } else { "`"$_`"" } }) -join ' '
        $psi = New-Object Diagnostics.ProcessStartInfo('powershell.exe', "-NoProfile -ExecutionPolicy Bypass -File `"$Updater`" -GameDir `"$Game`" -LogDir `"$logs`" -IgnoreRunning -Unattended $quoted")
        $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
        $proc = [Diagnostics.Process]::Start($psi)
        return @{ Process = $proc; Out = $proc.StandardOutput.ReadToEndAsync(); Err = $proc.StandardError.ReadToEndAsync() }
    }
    function Wait-Updater($Run) {
        $Run.Process.WaitForExit()
        return @{ Code = $Run.Process.ExitCode; Text = $Run.Out.Result + $Run.Err.Result }
    }
    function Invoke-Updater([string]$Game, [string[]]$More) { return Wait-Updater (Start-Updater $Game $More) }

    $release = Publish 'good' '9.9.9' $good

    if ($Part -in 'all', 'use') {
    # ---------- Normal use ----------
    $game = New-Game '0.1.3'
    $r = Invoke-Updater $game $release
    $plugin = Join-Path $game 'BepInEx\plugins\HundoBuddy'
    Check 'updates an older version' (($r.Code -eq 0) -and ((Get-Installed $game) -eq '9.9.9') -and ((Get-Content -LiteralPath (Join-Path $plugin 'README.md') -Raw) -eq 'new readme')) $r.Text
    Check 'brings its own updater along' ((Test-Path -LiteralPath (Join-Path $plugin 'updater\update.ps1')) -and (Test-Path -LiteralPath (Join-Path $plugin 'updater\Play.bat')))
    Check 'keeps the old version as a backup' ((Get-Item -LiteralPath (Join-Path $game 'BepInEx\HundoBuddy-backup\BepInEx\plugins\HundoBuddy\HundoBuddy.dll')).VersionInfo.FileVersion -eq '0.1.3.0')
    Check 'the backup is outside the folder BepInEx loads mods from' (-not (Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\plugins') -Recurse -Filter *.dll | Where-Object { $_.FullName -notlike "$plugin\HundoBuddy.dll" }))
    Check 'leaves your settings alone' ((Get-Content -LiteralPath (Join-Path $game 'BepInEx\config\gg.hundobuddy.nitroxvr.cfg')) -eq 'my settings')
    Check 'cleans up after itself' (-not (Test-Path -LiteralPath (Join-Path $game 'BepInEx\HundoBuddy-update')))

    $before = Get-Fingerprint $game
    $r = Invoke-Updater $game $release
    Check 'does nothing when up to date' (($r.Code -eq 0) -and ($r.Text -match 'up to date') -and ((Get-Fingerprint $game) -eq $before)) $r.Text

    $installedUpdater = Join-Path $plugin 'updater\update.ps1'
    $psi = @($release) + @('-LogDir', $logs, '-IgnoreRunning', '-Unattended')
    $text = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installedUpdater @psi 2>&1 | Out-String
    Check 'the installed updater finds the game it is in' (($LASTEXITCODE -eq 0) -and ($text -match '9\.9\.9 is up to date')) $text

    Remove-Item -LiteralPath (Join-Path $plugin 'updater\Play.bat')
    $r = Invoke-Updater $game $release
    Check 'repairs an install that was cut off' (($r.Code -eq 0) -and (Test-Path -LiteralPath (Join-Path $plugin 'updater\Play.bat')) -and ((Get-Installed $game) -eq '9.9.9')) $r.Text

    foreach ($damage in 'empty', 'cut off', 'zeros') {
        $file = Join-Path $plugin 'updater\update.ps1'
        $bytes = [IO.File]::ReadAllBytes($file)
        if ($damage -eq 'empty') { $bytes = New-Object byte[] 0 } elseif ($damage -eq 'zeros') { $bytes = New-Object byte[] $bytes.Length } else { $bytes = $bytes[0..8000] }
        [IO.File]::WriteAllBytes($file, $bytes)
        $r = Invoke-Updater $game $release
        Check "repairs a damaged updater ($damage)" (($r.Code -eq 0) -and ((Get-Sha $file) -eq (Get-Sha $Updater))) $r.Text
    }
    $r = Invoke-Updater $game $release
    Check 'then has nothing left to do' (($r.Code -eq 0) -and ($r.Text -match 'is up to date')) $r.Text

    $game = New-Game '0.1.3'
    $both = @((Start-Updater $game $release), (Start-Updater $game $release)) | ForEach-Object { Wait-Updater $_ }
    Check 'opened twice at once: both finish, updated once' (($both[0].Code -eq 0) -and ($both[1].Code -eq 0) -and ((Get-Installed $game) -eq '9.9.9') -and
        # The backup holds the version from before. After a second install it would hold the new one.
        ((Get-Installed (Join-Path $game 'BepInEx\HundoBuddy-backup')) -eq '0.1.3')) ($both[0].Text + $both[1].Text)

    $game = New-Game ''
    $r = Invoke-Updater $game $release
    Check 'installs when HundoBuddy is missing' (($r.Code -eq 0) -and ((Get-Installed $game) -eq '9.9.9')) $r.Text

    $old = Join-Path $Work 'old.zip'; New-Zip $old (Get-GoodEntries (Join-Path $bin '0.1.3.dll'))
    $game = New-Game '0.2.0'; $before = Get-Fingerprint $game
    $r = Invoke-Updater $game (Publish 'older' '0.1.3' $old)
    Check 'never goes back to an older version' (($r.Code -eq 0) -and ((Get-Fingerprint $game) -eq $before)) $r.Text

    }

    if ($Part -in 'all', 'stops') {
    # ---------- Things that must stop the update and change nothing ----------
    $cases = @(
        @{ Name = 'a wrong checksum'; Args = (Publish 'badsha' '9.9.9' $good ('sha256:' + ('0' * 64))) }
        @{ Name = 'a missing checksum'; Args = (Publish 'nosha' '9.9.9' $good 'none') }
        @{ Name = 'a download from another address'; Args = (Publish 'badurl' '9.9.9' $good '' '' "${base}good/download/v9.9.9/HundoBuddy-9.9.9.zip") }
        @{ Name = 'an odd version name'; Args = (Publish 'badtag' '9.9.9' $good '' 'v9.9.9-beta') }
        @{ Name = 'no internet'; Args = @('-Api', 'http://localhost:1/latest') }
        @{ Name = 'a missing release'; Args = @('-Api', "${base}nothing/latest") }
    )
    $n = 0
    foreach ($bad in 'BepInEx/plugins/evil.dll', 'BepInEx/plugins/HundoBuddy/../evil.dll', '../evil.dll', 'BepInEx/plugins/HundoBuddy/x/../../../core/BepInEx.dll', 'Subnautica_Data/Managed/Assembly-CSharp.dll', 'C:/evil.dll', 'BepInEx/plugins/HundoBuddy/a:b.dll') {
        $n++
        $entries = Get-GoodEntries (Join-Path $bin '9.9.9.dll'); $entries[$bad] = 'evil'
        $zip = Join-Path $Work "bad$n.zip"; New-Zip $zip $entries
        $cases += @{ Name = "a file outside its folder ($bad)"; Args = (Publish "bad$n" '9.9.9' $zip) }
    }
    $wrong = Join-Path $Work 'wrong.zip'; New-Zip $wrong (Get-GoodEntries (Join-Path $bin '0.2.0.dll'))
    $cases += @{ Name = 'a download with another version inside'; Args = (Publish 'wrongdll' '9.9.9' $wrong) }
    $notzip = Join-Path $Work 'notzip.zip'; Set-Content -LiteralPath $notzip -Value 'this is not a zip'
    $cases += @{ Name = 'a broken zip'; Args = (Publish 'notzip' '9.9.9' $notzip) }
    # Each case has its own game folder, so four can run at a time.
    for ($i = 0; $i -lt $cases.Count; $i += 4) {
        $batch = @($cases[$i..([Math]::Min($i + 3, $cases.Count - 1))])
        foreach ($case in $batch) {
            $case.Game = New-Game '0.2.0'; $case.Before = Get-Fingerprint $case.Game
            $case.Run = Start-Updater $case.Game $case.Args
        }
        foreach ($case in $batch) {
            $r = Wait-Updater $case.Run
            Check "stopped by $($case.Name)" (($r.Code -eq 1) -and ($r.Text -match 'No update this time') -and ((Get-Fingerprint $case.Game) -eq $case.Before)) $r.Text
        }
    }

    # The JSON DLL comes last, so by the time it fails the others are already replaced.
    $game = New-Game '0.2.0'
    $json = Join-Path $game 'Subnautica_Data\Managed\Valve.Newtonsoft.Json.dll'; Set-Content -LiteralPath $json -Value 'old json'
    $before = Get-Fingerprint $game
    $lock = [IO.File]::Open($json, 'Open', 'Read', 'Read')
    try { $r = Invoke-Updater $game $release } finally { $lock.Dispose() }
    $after = (Get-Fingerprint $game) -split "`n" | Where-Object { $_ -notmatch 'HundoBuddy-backup' }
    Check 'puts everything back when a file is in use' (($r.Code -eq 1) -and (($after -join "`n") -eq $before)) $r.Text

    $game = New-Game '0.2.0'; Remove-Item -LiteralPath (Join-Path $game 'BepInEx\core') -Recurse
    $r = Invoke-Updater $game $release
    Check 'says so when BepInEx is missing' (($r.Code -eq 1) -and ($r.Text -match 'BepInEx is not installed')) $r.Text

    # ---------- The administrator step ----------
    $game = New-Game '0.2.0'; $before = Get-Fingerprint $game
    $r = Invoke-Updater $game @('-InstallZip', $good, '-InstallSha256', ('1' * 64), '-InstallVersion', '9.9.9')
    Check 'administrator step: refuses a swapped file' (($r.Code -eq 1) -and ((Get-Fingerprint $game) -eq $before)) $r.Text
    $r = Invoke-Updater $game @('-InstallZip', $good, '-InstallSha256', (Get-Sha $good), '-InstallVersion', '9.9.9')
    Check 'administrator step: installs the checked file' (($r.Code -eq 0) -and ((Get-Installed $game) -eq '9.9.9')) $r.Text

    }

    if ($Part -in 'all', 'play') {
    # These two wait for real time limits, so they start first and are checked last.
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $stallApi = Start-Updater (New-Game '0.2.0') @('-Api', "${base}stall/latest")
    $stallGame = New-Game '0.2.0'; $stallBefore = Get-Fingerprint $stallGame
    $stallArgs = Publish 'halfway' '9.9.9' $good
    $json = [IO.File]::ReadAllText((Join-Path $web 'halfway\latest')).Replace('halfway/download', 'stall/download')
    [IO.File]::WriteAllText((Join-Path $web 'halfway\latest'), $json)
    $stallArgs[3] = "${base}stall/download/"
    $stallDownload = Start-Updater $stallGame $stallArgs

    # ---------- Opening Nitrox ----------
    function Wait-Marker { for ($i = 0; $i -lt 50; $i++) { if (Test-Path -LiteralPath $marker) { Start-Sleep -Milliseconds 100; $t = Get-Content -LiteralPath $marker; Remove-Item -LiteralPath $marker; return $t }; Start-Sleep -Milliseconds 100 }; return '' }
    $game = New-Game '0.2.0'
    $r = Invoke-Updater $game (@($release) + @('-Play', '-NitroxExe', $nitrox))
    Check 'updates, then opens Nitrox in its own folder' (((Get-Installed $game) -eq '9.9.9') -and ((Wait-Marker) -eq $nitroxDir)) $r.Text
    $game = New-Game '0.2.0'
    $r = Invoke-Updater $game @('-Api', 'http://localhost:1/latest', '-Play', '-NitroxExe', $nitrox)
    Check 'still opens Nitrox without internet' (($r.Code -eq 0) -and ((Wait-Marker) -eq $nitroxDir)) $r.Text

    # ---------- Shortcuts ----------
    $desk = New-Folder (Join-Path $Work 'Desktop'); $menu = New-Folder (Join-Path $Work 'Menu')
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut((Join-Path $desk 'Nitrox (Subnautica VR).lnk')); $link.TargetPath = $nitrox; $link.Save()
    $game = New-Game '0.1.3'
    # -ShortcutFolders takes a list, which only works from inside PowerShell.
    $command = "& '$($Updater.Replace("'", "''"))' -Setup -GameDir '$($game.Replace("'", "''"))' -ShortcutFolders '$desk','$menu' -LogDir '$logs' -IgnoreRunning -Unattended -Api '$($release[1])' -DownloadPrefix '$($release[3])'"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    foreach ($round in 'first', 'second') {
        $text = & powershell.exe -NoProfile -ExecutionPolicy Bypass -EncodedCommand $encoded 2>$null | Out-String
        $ok = $true
        foreach ($folder in $desk, $menu) {
            $l = $shell.CreateShortcut((Join-Path $folder 'Nitrox (Subnautica VR).lnk'))
            $ok = $ok -and ($l.TargetPath -eq (Join-Path $game 'BepInEx\plugins\HundoBuddy\updater\Play.bat')) -and ($l.Arguments -eq "`"$nitrox`"") -and ($l.IconLocation -eq "$nitrox,0")
        }
        Check "points the shortcuts at Play.bat and remembers your Nitrox ($round run)" $ok $text
    }

    # The same with folder names in another alphabet, which WScript.Shell can't handle.
    $foreign = New-Folder (Join-Path $Work ([string][char]0x0418 + [char]0x0433 + [char]0x0440 + [char]0x044B + [char]0x6E38))
    $game = New-Game '0.1.3'; Move-Item -LiteralPath $game -Destination $foreign; $game = Join-Path $foreign (Split-Path -Leaf $game)
    $foreignNitrox = Join-Path (New-Folder (Join-Path $foreign 'Nitrox')) 'Nitrox.Launcher.exe'; Copy-Item -LiteralPath $nitrox -Destination $foreignNitrox
    $desk = New-Folder (Join-Path $foreign 'Desktop')
    $command = "& '$Updater' -Setup -GameDir '$($game.Replace("'", "''"))' -ShortcutFolders '$desk' -LogDir '$logs' -IgnoreRunning -Unattended -Api '$($release[1])' -DownloadPrefix '$($release[3])'"
    foreach ($more in " -NitroxExe '$foreignNitrox'", '') {
        $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command + $more))
        $text = & powershell.exe -NoProfile -ExecutionPolicy Bypass -OutputFormat Text -EncodedCommand $encoded 2>$null | Out-String
        $l = (New-Object -ComObject Shell.Application).NameSpace([string]$desk).ParseName('Nitrox (Subnautica VR).lnk').GetLink
        Check "shortcuts work in another alphabet ($(if ($more) { 'new' } else { 'again, remembering Nitrox' }))" (($l.Path -eq (Join-Path $game 'BepInEx\plugins\HundoBuddy\updater\Play.bat')) -and
            ($l.Arguments -eq "`"$foreignNitrox`"") -and ($l.WorkingDirectory -eq $game)) "$text $($l.Path) $($l.Arguments)"
    }

    # ---------- Play.bat replacing itself while it runs ----------
    $game = New-Game '0.1.3'
    $dir = New-Folder (Join-Path $game 'BepInEx\plugins\HundoBuddy\updater')
    Copy-Item -LiteralPath $Updater -Destination $dir
    $bat = [IO.File]::ReadAllText((Join-Path $Project 'updater\Play.bat'))
    $extra = "-NitroxExe `"%~1`" -LogDir `"$logs`" -IgnoreRunning -Unattended -Api $($release[1]) -DownloadPrefix $($release[3])"
    [IO.File]::WriteAllText((Join-Path $dir 'Play.bat'), $bat.Replace('-NitroxExe "%~1"', $extra))
    $entries = Get-GoodEntries (Join-Path $bin '9.9.9.dll'); $entries["$p/updater/Play.bat"] = "@echo off`r`n" + ("echo WRONG PLACE`r`n" * 80)
    $self = Join-Path $Work 'self.zip'; New-Zip $self $entries
    [void](Publish 'good' '9.9.9' $self)
    $psi = New-Object Diagnostics.ProcessStartInfo('cmd.exe', "/c `"`"$(Join-Path $dir 'Play.bat')`" `"$nitrox`"`"")
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.CreateNoWindow = $true
    $proc = [Diagnostics.Process]::Start($psi); $text = $proc.StandardOutput.ReadToEnd(); $proc.WaitForExit()
    $replaced = (Get-Content -LiteralPath (Join-Path $dir 'Play.bat') -Raw) -match 'WRONG PLACE'
    Check 'Play.bat can be replaced while it runs' ($replaced -and ($text -notmatch 'WRONG PLACE') -and ((Get-Installed $game) -eq '9.9.9') -and ((Wait-Marker) -eq $nitroxDir)) $text

    $r = Wait-Updater $stallApi
    Check 'gives up on a stalled version check' (($r.Code -eq 1) -and ($r.Text -match 'within 8 seconds')) $r.Text
    $r = Wait-Updater $stallDownload
    Check 'gives up on a stalled download' (($r.Code -eq 1) -and ($r.Text -match 'within 30 seconds') -and ($clock.Elapsed.TotalSeconds -lt 60) -and ((Get-Fingerprint $stallGame) -eq $stallBefore)) $r.Text

    # ---------- The batch files on their own ----------
    $alone = New-Folder (Join-Path $Work 'Only (bat)')
    Copy-Item -LiteralPath (Join-Path $Project 'updater\Play.bat'), (Join-Path $Project 'updater\Update HundoBuddy.bat') -Destination $alone
    function Invoke-Bat([string]$Name, [string]$More) {
        $psi = New-Object Diagnostics.ProcessStartInfo('cmd.exe', "/c `"`"$(Join-Path $alone $Name)`"$More`"")
        $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardInput = $true; $psi.CreateNoWindow = $true
        $p = [Diagnostics.Process]::Start($psi); $p.StandardInput.Close(); $t = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
        return @{ Code = $p.ExitCode; Text = $t }
    }
    $r = Invoke-Bat 'Update HundoBuddy.bat'
    Check 'Update HundoBuddy.bat asks to extract the zip first' (($r.Code -eq 1) -and ($r.Text -match 'Extract the whole zip first')) $r.Text
    $r = Invoke-Bat 'Play.bat' " `"$nitrox`""
    Check 'Play.bat opens Nitrox even when update.ps1 is gone' ((Wait-Marker) -eq $nitroxDir) $r.Text
    $whole = [IO.File]::ReadAllBytes($Updater)
    foreach ($damage in @{ Name = 'is empty'; Bytes = (New-Object byte[] 0) }, @{ Name = 'is cut off'; Bytes = $whole[0..8000] }, @{ Name = 'is all zeros'; Bytes = (New-Object byte[] 9000) },
                        @{ Name = 'stops with an error'; Bytes = [Text.Encoding]::ASCII.GetBytes("throw 'broken'`r`nexit `$exitCode`r`n") }) {
        [IO.File]::WriteAllBytes((Join-Path $alone 'update.ps1'), $damage.Bytes)
        $r = Invoke-Bat 'Play.bat' " `"$nitrox`""
        Start-Sleep -Milliseconds 300
        $started = @(if (Test-Path -LiteralPath $marker) { Get-Content -LiteralPath $marker })
        [void](Wait-Marker)
        Check "Play.bat opens Nitrox once when update.ps1 $($damage.Name)" (($started.Count -eq 1) -and ($started[0] -eq $nitroxDir)) ($r.Text + ($started -join '|'))
    }
    }
} finally {
    # Ask the server to stop. PowerShell's own Stop() would wait forever for a request that never comes.
    if ($server) { try { [void](Invoke-WebRequest -Uri "${base}quit" -UseBasicParsing -TimeoutSec 5) } catch { } }
    Remove-Item -LiteralPath $Work -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host "updater ($Part): $script:Passed passed, $script:Failed failed"
exit $(if ($script:Failed -eq 0) { 0 } else { 1 })
