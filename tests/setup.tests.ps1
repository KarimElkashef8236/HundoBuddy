# Tests setup\Install.bat, Uninstall.bat and their scripts with small stand-in packages, a fake game folder, fake
# shortcut folders and its own registry key. Nothing of yours is touched. Keep this file ASCII-only.
param([ValidateSet('all', 'twice', 'stops')][string]$Part = 'all')

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Setup = Join-Path (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)) 'setup'
$Id = [guid]::NewGuid().ToString('N').Substring(0, 8)
$Work = Join-Path ([IO.Path]::GetTempPath()) "HundoBuddySetupTests-$Id"
$KeyRoot = "HKCU:\SOFTWARE\HundoBuddySetupTests-$Id"
$LinkName = 'Nitrox (Subnautica VR).lnk'
$script:Passed = 0; $script:Failed = 0; $script:Number = 0

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if ($Ok) { $script:Passed++; Write-Host "PASS  $Name" } else { $script:Failed++; Write-Host "FAIL  $Name`n$Detail" }
}
function New-Folder([string]$Path) { New-Item -ItemType Directory -Force -Path $Path | Out-Null; return $Path }
function Write-File([string]$Path, [string]$Text) { [void](New-Folder (Split-Path -Parent $Path)); [IO.File]::WriteAllText($Path, $Text) }
function New-Zip([string]$Path, $Entries) {
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $Entries.Keys) {
            $bytes = [Text.Encoding]::ASCII.GetBytes($Entries[$name]); $s = $zip.CreateEntry($name).Open(); $s.Write($bytes, 0, $bytes.Length); $s.Dispose()
        }
    } finally { $zip.Dispose() }
}
# Every file below a folder with its contents, as one text to compare.
function Get-Fingerprint([string]$Dir) {
    return (@(Get-ChildItem -LiteralPath $Dir -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
        $_.FullName.Substring($Dir.Length) + '=' + (Get-FileHash -LiteralPath $_.FullName).Hash }) -join "`n")
}
function Read-Link([string]$Path) {
    return (New-Object -ComObject Shell.Application).NameSpace([string](Split-Path -Parent $Path)).ParseName((Split-Path -Leaf $Path)).GetLink
}
function Start-Hidden([string]$File, [string]$Arguments, [string]$UserDir) {
    $psi = New-Object Diagnostics.ProcessStartInfo($File, $Arguments)
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardInput = $true; $psi.CreateNoWindow = $true
    # Your real saves live below these two, so the scripts get made-up ones.
    if ($UserDir) { $psi.EnvironmentVariables['USERPROFILE'] = $UserDir; $psi.EnvironmentVariables['APPDATA'] = Join-Path $UserDir 'Roaming' }
    $p = [Diagnostics.Process]::Start($psi); $p.StandardInput.Close()
    $text = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
    return @{ Code = $p.ExitCode; Text = $text }
}

# A made-up PC: a game with another mod and an old conflicting one, an older Nitrox, a world and a desktop shortcut.
function New-Pc([string]$GameName = "Games (x86) & Co's\Subnautica", [switch]$Fresh) {
    $script:Number++
    $dir = New-Folder (Join-Path $Work "pc$script:Number")
    $pc = @{ Dir = $dir; Game = (Join-Path $dir $GameName); Nitrox = (Join-Path $dir 'Local\Nitrox'); User = (New-Folder (Join-Path $dir 'user'))
             State = (Join-Path $dir 'state'); Desktop = (New-Folder (Join-Path $dir 'Desktop')); Menu = (New-Folder (Join-Path $dir 'Menu')); Key = "$KeyRoot\$script:Number" }
    Write-File (Join-Path $pc.Game 'Subnautica.exe') 'game'
    Write-File (Join-Path $pc.Game 'Subnautica_Data\Managed\Assembly-CSharp.dll') 'game code'
    if (-not $Fresh) {
        Write-File (Join-Path $pc.Game 'BepInEx\plugins\OtherMod\Other.dll') 'other mod'
        Write-File (Join-Path $pc.Game 'BepInEx\plugins\HundoBuddy\HundoBuddy.dll') 'older HundoBuddy'
        Write-File (Join-Path $pc.Game 'BepInEx\plugins\NitroxVrCompat\Old.dll') 'conflicting mod'
        Write-File (Join-Path $pc.Nitrox 'Nitrox.Launcher.exe') 'older Nitrox'
        Write-File (Join-Path $pc.User 'Roaming\Nitrox\saves\My World\WorldData.json') 'world'
        Write-File (Join-Path $pc.Desktop $LinkName) 'the shortcut from before'
    }
    return $pc
}
function Install($Pc) {
    function Quote([string]$Text) { return "'" + $Text.Replace("'", "''") + "'" }
    $command = "& $(Quote $Installer) -GameDir $(Quote $Pc.Game) -NitroxDir $(Quote $Pc.Nitrox) -BackupRoot $(Quote (Join-Path $Pc.Dir 'backups')) -StateDir $(Quote $Pc.State)" +
        " -RegistryPath $(Quote $Pc.Key) -ShortcutFolders $(Quote $Pc.Desktop), $(Quote $Pc.Menu) -SkipDotnet -Unattended -IgnoreRunning; exit `$LASTEXITCODE"
    Start-Sleep -Milliseconds 1100   # The backup folder is named after the second.
    # Lists can't be passed to a script from outside PowerShell, so a small script passes them on.
    $file = Join-Path $Pc.Dir 'install.ps1'
    [IO.File]::WriteAllText($file, $command, (New-Object Text.UTF8Encoding($true)))
    return Start-Hidden 'powershell.exe' "-NoProfile -ExecutionPolicy Bypass -File `"$file`"" $Pc.User
}
function Uninstall($Pc) {
    return Start-Hidden 'powershell.exe' "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $Package 'scripts\uninstall.ps1')`" -StateDir `"$($Pc.State)`" -Unattended -IgnoreRunning" $Pc.User
}
function Get-Everything($Pc) {
    return (@($Pc.Game, $Pc.Nitrox, $Pc.Desktop, $Pc.Menu) | ForEach-Object { if (Test-Path -LiteralPath $_) { Get-Fingerprint $_ } else { 'missing' } }) -join "`n---`n"
}

try {
    # ---------- The package, with tiny stand-ins for the four downloads ----------
    $Package = New-Folder (Join-Path $Work 'Setup (new)')
    [void](New-Folder (Join-Path $Package 'scripts')); $payload = New-Folder (Join-Path $Package 'payload')
    $plugin = 'BepInEx/plugins/HundoBuddy'
    $zips = [ordered]@{
        'Tobey.s.BepInEx.Pack.for.Subnautica-5.4.23-pack.3.1.1.zip' = [ordered]@{ 'winhttp.dll' = 'loader'; 'BepInEx/core/BepInEx.dll' = 'bepinex' }
        'SubmersedVR_0.2.1.zip' = [ordered]@{ 'BepInEx/plugins/SubmersedVR.dll' = 'submersed' }
        'HundoBuddy-7.7.7.zip' = [ordered]@{ "$plugin/HundoBuddy.dll" = 'new HundoBuddy'; "$plugin/updater/Play.bat" = 'play' }
        'Nitrox_1.8.1.0_win_x64.zip' = [ordered]@{ 'Nitrox.Launcher.exe' = 'new Nitrox'; 'lib/a.dll' = 'a' }
    }
    $script = [IO.File]::ReadAllText((Join-Path $Setup 'scripts\install.ps1')).Replace('@VERSION@', '7.7.7')
    foreach ($name in $zips.Keys) {
        New-Zip (Join-Path $payload $name) $zips[$name]
        $script = [regex]::Replace($script, [regex]::Escape("'$name'") + "; Sha256 = '[^']+'", "'$name'; Sha256 = '$((Get-FileHash -LiteralPath (Join-Path $payload $name)).Hash.ToLowerInvariant())'")
    }
    $Installer = Join-Path $Package 'scripts\install.ps1'
    [IO.File]::WriteAllText($Installer, $script)
    Copy-Item -LiteralPath (Join-Path $Setup 'scripts\uninstall.ps1') -Destination (Join-Path $Package 'scripts')

    if ($Part -in 'all', 'twice') {
        # ---------- Install, install again, undo both ----------
        $pc = New-Pc; $before = Get-Everything $pc
        $r = Install $pc
        $dll = Join-Path $pc.Game 'BepInEx\plugins\HundoBuddy\HundoBuddy.dll'
        Check 'installs everything over an older setup' (($r.Code -eq 0) -and ([IO.File]::ReadAllText($dll) -eq 'new HundoBuddy') -and
            ([IO.File]::ReadAllText((Join-Path $pc.Nitrox 'Nitrox.Launcher.exe')) -eq 'new Nitrox') -and -not (Test-Path -LiteralPath (Join-Path $pc.Game 'BepInEx\plugins\NitroxVrCompat')) -and
            ((Get-ItemProperty -Path $pc.Key).SubnauticaLaunchArguments -eq '-vrmode openvr')) $r.Text
        $links = @(Read-Link (Join-Path $pc.Desktop $LinkName)), @(Read-Link (Join-Path $pc.Menu $LinkName)) | ForEach-Object { $_ }
        Check 'both shortcuts open Play.bat with the Nitrox path' (@($links | Where-Object {
            ($_.Path -eq (Join-Path $pc.Game 'BepInEx\plugins\HundoBuddy\updater\Play.bat')) -and ($_.Arguments -eq "`"$(Join-Path $pc.Nitrox 'Nitrox.Launcher.exe')`"") -and
            ($_.WorkingDirectory -eq $pc.Game) }).Count -eq 2) ($links | ForEach-Object { "$($_.Path) | $($_.Arguments) | $($_.WorkingDirectory)" } | Out-String)
        Check 'backs up Nitrox worlds' (@(Get-ChildItem -LiteralPath (Join-Path $pc.Dir 'backups') -Recurse -Filter 'WorldData.json').Count -eq 1)
        $first = Get-Everything $pc
        $r = Install $pc
        $r2 = Uninstall $pc
        Check 'undoing the second install gives back the first, shortcuts included' (($r.Code -eq 0) -and ($r2.Code -eq 0) -and ((Get-Everything $pc) -eq $first)) ($r.Text + $r2.Text)
        # Things the game and the updater leave behind.
        Write-File (Join-Path $pc.Game 'BepInEx\LogOutput.log') 'log'; Write-File (Join-Path $pc.Game 'BepInEx\HundoBuddy-backup\x.dll') 'x'; Write-File $dll 'updated since'
        $r = Uninstall $pc
        Check 'undoing the first install gives back the PC from before' (($r.Code -eq 0) -and ((Get-Everything $pc) -eq $before) -and -not (Test-Path -Path $pc.Key)) $r.Text
        $r = Uninstall $pc
        Check 'a third time there is nothing left to undo' (($r.Code -eq 1) -and ($r.Text -match 'nothing to undo')) $r.Text

        # ---------- The batch files on their own ----------
        $alone = New-Folder (Join-Path $Work 'Only (bat)')
        foreach ($name in 'Install.bat', 'Uninstall.bat') {
            Copy-Item -LiteralPath (Join-Path $Setup $name) -Destination $alone
            $r = Start-Hidden 'cmd.exe' "/c `"`"$(Join-Path $alone $name)`"`"" ''
            Check "$name asks to extract the zip first" (($r.Code -eq 1) -and ($r.Text -match 'Extract the whole zip first')) $r.Text
        }
    }

    if ($Part -in 'all', 'stops') {
        # ---------- Setup stops halfway because something uses the old Nitrox ----------
        $pc = New-Pc; $before = Get-Everything $pc
        $lock = [IO.File]::Open((Join-Path $pc.Nitrox 'Nitrox.Launcher.exe'), 'Open', 'Read', 'Read')
        try { $r = Install $pc } finally { $lock.Dispose() }
        Check 'a setup that stops says how to go on' (($r.Code -eq 1) -and ($r.Text -match 'run Uninstall\.bat to undo')) $r.Text
        $r = Uninstall $pc
        Check 'a setup that stopped halfway can be undone' (($r.Code -eq 0) -and ((Get-Everything $pc) -eq $before)) $r.Text

        $lock = [IO.File]::Open((Join-Path $pc.Nitrox 'Nitrox.Launcher.exe'), 'Open', 'Read', 'Read')
        try { [void](Install $pc) } finally { $lock.Dispose() }
        $r = Install $pc; $r1 = Uninstall $pc; $r2 = Uninstall $pc
        Check 'stopped, then installed, then undone: nothing stays behind' (($r.Code -eq 0) -and ($r1.Code -eq 0) -and ($r2.Code -eq 0) -and ((Get-Everything $pc) -eq $before)) ($r.Text + $r1.Text + $r2.Text)

        # ---------- A folder name in another alphabet, on a PC with nothing installed ----------
        $pc = New-Pc ([string][char]0x0418 + [char]0x0433 + [char]0x0440 + [char]0x044B + '\' + [char]0x6E38 + [char]0x620F) -Fresh; $before = Get-Everything $pc
        $r = Install $pc
        $link = Read-Link (Join-Path $pc.Desktop $LinkName)
        Check 'works in a folder named in another alphabet' (($r.Code -eq 0) -and ($r.Text -notmatch 'could not be made') -and
            ($link.Path -eq (Join-Path $pc.Game 'BepInEx\plugins\HundoBuddy\updater\Play.bat')) -and ($link.WorkingDirectory -eq $pc.Game)) $r.Text
        # Records from setups before 0.2.0 lack these.
        $record = [IO.File]::ReadAllText((Join-Path $pc.State 'last-install.txt')).Trim()
        $json = Get-Content -LiteralPath $record -Raw -Encoding UTF8 | ConvertFrom-Json
        $json.PSObject.Properties.Remove('NitroxInstalled'); $json.PSObject.Properties.Remove('ShortcutBackups')
        $json | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $record -Encoding UTF8
        $r = Uninstall $pc
        Check 'undoes an install made by an older setup' (($r.Code -eq 0) -and ((Get-Everything $pc) -eq $before)) $r.Text
    }
} finally {
    if (Test-Path -Path $KeyRoot) { Remove-Item -Path $KeyRoot -Recurse -Force }
    Remove-Item -LiteralPath $Work -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host "setup ($Part): $script:Passed passed, $script:Failed failed"
exit $(if ($script:Failed -eq 0) { 0 } else { 1 })
