<#
    End-to-end smoke tests run by CI on a Windows runner.
    SUPERBATTERY_INSTALL_DIR keeps the test install out of the real profile folder.
#>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$ExpectedVersion
)
$ErrorActionPreference = 'Stop'

$root = Join-Path ([IO.Path]::GetTempPath()) ('superbattery-smoke-' + [guid]::NewGuid().ToString('N'))
$env:SUPERBATTERY_INSTALL_DIR = Join-Path $root 'install'
$installed = Join-Path $env:SUPERBATTERY_INSTALL_DIR 'SuperBattery.exe'
$log = Join-Path $env:SUPERBATTERY_INSTALL_DIR 'SuperBattery.log'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SuperBattery'
$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'SuperBattery.lnk'
$Exe = (Resolve-Path $Exe).Path

function Fail([string]$Message) {
    if (Test-Path $log) { Write-Host '--- SuperBattery.log ---'; Get-Content $log | Write-Host }
    throw $Message
}
function Step([string]$Name) { Write-Host "==> $Name" -ForegroundColor Cyan }

# Waits for the process itself only (Start-Process -Wait would also wait for the tray app the installer starts).
function Invoke-App([string]$Path, [string[]]$Arguments, [int]$TimeoutSeconds = 120) {
    $out = Join-Path $root ('out-' + [guid]::NewGuid().ToString('N') + '.txt')
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    $p = Start-Process -FilePath $Path -ArgumentList $Arguments -PassThru -RedirectStandardOutput $out
    $null = $p.Handle
    if (-not $p.WaitForExit($TimeoutSeconds * 1000)) { $p.Kill(); Fail "SuperBattery $($Arguments -join ' ') did not exit within $TimeoutSeconds s" }
    if ((Test-Path $out) -and (Get-Item $out).Length -gt 0) { Get-Content $out | ForEach-Object { Write-Host "    $_" } }
    return $p.ExitCode
}
function Get-Running { Get-Process SuperBattery -ErrorAction SilentlyContinue | Where-Object { try { $_.Path -eq $installed } catch { $false } } }

Step 'Version'
$fileVersion = (Get-Item $Exe).VersionInfo.ProductVersion
if (-not $fileVersion.StartsWith($ExpectedVersion)) { Fail "exe version is $fileVersion, expected $ExpectedVersion" }

Step 'Self-test (strings, estimates, icons, battery and process readers)'
$code = Invoke-App $Exe @('--selftest')
if ($code -ne 0) { Fail "--selftest exited with $code" }

Step 'Install (--install --quiet --no-launch)'
$code = Invoke-App $Exe @('--install', '--quiet', '--no-launch')
if ($code -ne 0) { Fail "--install exited with $code" }
if (-not (Test-Path $installed)) { Fail 'exe not copied to the install folder' }
$run = Get-ItemProperty $runKey -Name SuperBattery -ErrorAction SilentlyContinue
if (-not $run -or $run.SuperBattery -notlike "*$installed*") { Fail 'autostart (HKCU Run) not registered' }
$entry = Get-ItemProperty $uninstallKey -ErrorAction SilentlyContinue
if (-not $entry) { Fail '"Installed apps" entry missing' }
if ($entry.DisplayVersion -ne $ExpectedVersion) { Fail "DisplayVersion is $($entry.DisplayVersion), expected $ExpectedVersion" }
if ($entry.UninstallString -notlike "*--uninstall*") { Fail 'UninstallString is wrong' }
if (-not (Test-Path $lnk)) { Fail 'Start menu shortcut missing' }

Step 'Install again with launch, like install.ps1 (must return while SuperBattery keeps running)'
$code = Invoke-App $Exe @('--install', '--quiet') 60
if ($code -ne 0) { Fail "--install with launch exited with $code" }
Start-Sleep -Seconds 5
$running = Get-Running
if ($running) {
    Write-Host ('    the installed copy is running, working set {0:N1} MB' -f ($running.WorkingSet64 / 1MB))
}
else { Write-Host '    warning: the installed copy is not running (no interactive desktop on this runner?)' -ForegroundColor Yellow }

Step 'Update over a running copy (--install --quiet --no-launch)'
$code = Invoke-App $Exe @('--install', '--quiet', '--no-launch')
if ($code -ne 0) { Fail "update over a running copy exited with $code" }
if (Get-Running) { Fail 'the running copy was not stopped by the update' }
if (-not (Get-ItemProperty $runKey -Name SuperBattery -ErrorAction SilentlyContinue)) { Fail 'autostart lost during the update' }

Step 'Uninstall (--uninstall --quiet)'
$code = Invoke-App $installed @('--uninstall', '--quiet')
if ($code -ne 0) { Fail "--uninstall exited with $code" }
Start-Sleep -Seconds 8
if (Get-ItemProperty $runKey -Name SuperBattery -ErrorAction SilentlyContinue) { Fail 'autostart still registered' }
if (Test-Path $uninstallKey) { Fail '"Installed apps" entry still present' }
if (Test-Path $lnk) { Fail 'shortcut still present' }
if (Test-Path 'HKCU:\Software\BinaryRulez\SuperBattery') { Fail 'settings still present' }
if (Get-ChildItem ([IO.Path]::GetTempPath()) -Filter 'SuperBattery-uninstalled-*.exe' -ErrorAction SilentlyContinue) { Write-Host '    the uninstalled exe was parked in %TEMP% (removed by the next install)' }
if (Get-Running) { Fail 'a copy is still running' }
if (Test-Path $env:SUPERBATTERY_INSTALL_DIR) { Fail 'install folder not removed' }

Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'All smoke tests passed.' -ForegroundColor Green
