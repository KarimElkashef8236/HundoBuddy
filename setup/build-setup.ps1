# Builds dist\Subnautica-VR-Coop-Setup.zip: one zip that installs Nitrox, BepInEx, SubmersedVR and HundoBuddy.
# Build HundoBuddy first. Keep this file ASCII-only.
#
# The other mods' packages are downloaded from their own GitHub releases into setup\payload once, and checked
# against the checksums in scripts\install.ps1. They are never committed.
#
# To put your server's address in the read-me, write it in setup\host.local.txt. That file is never committed.

param([string]$Payload = (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'payload'))

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Setup = Split-Path -Parent $MyInvocation.MyCommand.Path
$Project = Split-Path -Parent $Setup
$Version = ([xml](Get-Content -LiteralPath (Join-Path $Project 'HundoBuddy.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$HundoZip = Join-Path $Project "dist\HundoBuddy-$Version.zip"
if (-not (Test-Path -LiteralPath $HundoZip)) { throw "Build HundoBuddy $Version first: $HundoZip is missing." }
function Get-Sha([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

$Sources = [ordered]@{
    'Tobey.s.BepInEx.Pack.for.Subnautica-5.4.23-pack.3.1.1.zip' = 'https://github.com/toebeann/BepInEx.Subnautica/releases/download/v5.4.23-pack.3.1.1/Tobey.s.BepInEx.Pack.for.Subnautica.zip'
    'SubmersedVR_0.2.1.zip' = 'https://github.com/Okabintaro/SubmersedVR/releases/download/0.2.1/SubmersedVR_0.2.1.zip'
    'Nitrox_1.8.1.0_win_x64.zip' = 'https://github.com/SubnauticaNitrox/Nitrox/releases/download/1.8.1.0/Nitrox_1.8.1.0_win_x64.zip'
}
$install = [IO.File]::ReadAllText((Join-Path $Setup 'scripts\install.ps1'))
New-Item -ItemType Directory -Force -Path $Payload | Out-Null
foreach ($name in $Sources.Keys) {
    $path = Join-Path $Payload $name
    if (-not (Test-Path -LiteralPath $path)) {
        Write-Host "Downloading $name"
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $Sources[$name] -OutFile $path -UseBasicParsing
    }
    if ($install -notmatch ([regex]::Escape("'$name'") + "; Sha256 = '([0-9a-f]{64})'")) { throw "install.ps1 has no checksum for $name." }
    if ((Get-Sha $path) -ne $Matches[1]) { throw "$name doesn't match its checksum." }
}

$hostFile = Join-Path $Setup 'host.local.txt'
$hostText = if (Test-Path -LiteralPath $hostFile) { ([IO.File]::ReadAllText($hostFile)).Trim() } else { '- Ask your host for the server address and port.' }
function Expand([string]$Text) { return $Text.Replace('@VERSION@', $Version).Replace('@SHA256@', (Get-Sha $HundoZip)).Replace('@HOST@', $hostText) }

$out = Join-Path $Project 'dist\Subnautica-VR-Coop-Setup.zip'
$root = 'Subnautica-VR-Coop-Setup'
$stream = [IO.File]::Create($out)
$zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($rel in 'Install.bat', 'Uninstall.bat', 'READ ME FIRST.txt', 'scripts/install.ps1', 'scripts/uninstall.ps1',
                     'licenses/SubmersedVR.txt', 'licenses/BepInEx.txt', 'licenses/BepInEx-pack-for-Subnautica.txt') {
        $text = (Expand ([IO.File]::ReadAllText((Join-Path $Setup $rel)))).Replace("`r`n", "`n").Replace("`n", "`r`n")
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($text)
        $s = $zip.CreateEntry("$root/$rel").Open(); $s.Write($bytes, 0, $bytes.Length); $s.Dispose()
    }
    foreach ($file in @($Sources.Keys | ForEach-Object { Join-Path $Payload $_ }) + $HundoZip) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, "$root/payload/$(Split-Path -Leaf $file)", [IO.Compression.CompressionLevel]::NoCompression)
    }
} finally { $zip.Dispose(); $stream.Dispose() }
Write-Host "Built $out with HundoBuddy $Version"
