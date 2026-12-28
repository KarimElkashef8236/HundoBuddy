# Builds HundoBuddy and runs all tests, side by side. See README.md. Keep this file ASCII-only.
Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
$Tests = Split-Path -Parent $MyInvocation.MyCommand.Path

$buildArgs = @('build', (Join-Path $Tests 'HundoBuddyTests.csproj'), '-c', 'Release', '-v', 'q', '-nologo')
if ($env:SUBNAUTICA_DIR) { $buildArgs += "-p:SubnauticaDir=$env:SUBNAUTICA_DIR" }
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { exit 1 }

$exe = Join-Path $Tests 'bin\Release\net472\HundoBuddyTests.exe'
$runs = @()
# As many parts as the PC can work on, but no more than there are long tests.
$shares = [Math]::Max(2, [Math]::Min(12, [Environment]::ProcessorCount - 2))
foreach ($part in @(1..$shares | ForEach-Object { "all-$_/$shares" }) + @('art', 'hooks-vr', 'hooks-flat')) { $runs += @{ Name = "plugin $part"; File = $exe; Args = $part } }
foreach ($part in 'use', 'stops', 'play') {
    $runs += @{ Name = "updater $part"; File = 'powershell.exe'; Args = "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $Tests 'updater.tests.ps1')`" -Part $part" }
}
foreach ($part in 'twice', 'stops') {
    $runs += @{ Name = "setup $part"; File = 'powershell.exe'; Args = "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $Tests 'setup.tests.ps1')`" -Part $part" }
}
foreach ($run in $runs) {
    $psi = New-Object Diagnostics.ProcessStartInfo($run.File, $run.Args)
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.CreateNoWindow = $true
    # Started from a PowerShell 7 window, Windows PowerShell would inherit its module path and fail to load.
    [void]$psi.EnvironmentVariables.Remove('PSModulePath')
    $run.Process = [Diagnostics.Process]::Start($psi)
    $run.Output = $run.Process.StandardOutput.ReadToEndAsync()
}
$failed = 0
foreach ($run in $runs) {
    $run.Process.WaitForExit()
    $text = $run.Output.Result.TrimEnd()
    if ($run.Process.ExitCode -ne 0) { $failed++; Write-Host $text } else { Write-Host ($text -split "`n")[-1] }
}
if ($failed -eq 0) { Write-Host 'All tests passed.' -ForegroundColor Green; exit 0 }
Write-Host "$failed of $($runs.Count) parts failed." -ForegroundColor Red
exit 1
