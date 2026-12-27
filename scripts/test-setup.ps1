<#
.SYNOPSIS
    Installs, starts, upgrades and removes PDF Print with the setup file, and checks every step.
    For throwaway machines: it removes any PDF Print of the current user, so it only runs in CI
    unless -Force is given.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Setup,
    [switch] $Force
)

$ErrorActionPreference = 'Stop'
if (-not $env:CI -and -not $Force) { throw 'This removes PDF Print from this account. Use -Force if that is what you want.' }

$repo = Split-Path -Parent $PSScriptRoot
$Setup = (Resolve-Path $Setup).Path
$logs = Join-Path $repo 'artifacts\setup-logs'
New-Item -ItemType Directory -Force $logs | Out-Null

$dir = Join-Path $env:LOCALAPPDATA 'Programs\PdfPrint'
$exe = Join-Path $dir 'PdfPrint.exe'
$link = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\PDF Print.lnk'
$menu = 'HKCU:\Software\Classes\SystemFileAssociations\.pdf\shell\PdfPrint'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D5B1F0A-3C7E-4E52-9B0D-6A4C2F7E91D3}_is1'
[xml] $props = Get-Content (Join-Path $repo 'Directory.Build.props')
$version = "$($props.Project.PropertyGroup.Version)".Trim()

function Check([bool] $ok, [string] $what) {
    if (-not $ok) { throw "FAILED: $what" }
    Write-Host "  ok  $what"
}

function Certificates {
    @(Get-ChildItem Cert:\CurrentUser, Cert:\LocalMachine -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -like '*PdfPrint*' }).Count
}

function Install([string] $name) {
    Write-Host "== $name"
    $p = Start-Process $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$logs\$name.log`"" -Wait -PassThru
    Check ($p.ExitCode -eq 0) "setup finished (exit code $($p.ExitCode))"
    Check (Test-Path $exe) 'the program is there'
    Check ((Get-Item $exe).VersionInfo.LegalCopyright -like '*2026 Michael Reeves*') 'its details carry the copyright'
    Check ((Test-Path "$dir\LICENSE.txt") -and (Test-Path "$dir\THIRD-PARTY-NOTICES.txt")) 'the licence and notices are there'
    Check (Test-Path $link) 'the Start menu has it'
    Check ((Get-ItemProperty $entry).DisplayVersion -eq $version) "Windows Settings lists version $version"
    Check (-not (Test-Path $entry.Replace('HKCU:', 'HKLM:'))) 'nothing was installed for all users'
    Check ((Get-ChildItem "$menu\shell").Count -eq 5) 'the right-click menu has its 5 items'
    Check ((Get-ItemProperty "$menu\shell\4booklet-a4\command").'(default)' -like "*$exe*--mode booklet-a4*") 'and they start this copy'
}

function Start-App {
    $app = Start-Process $exe -ArgumentList "`"$repo\samples\booklet-test-8-pages.pdf`"" -PassThru
    for ($i = 0; $i -lt 120 -and $app.MainWindowTitle -notlike '*booklet-test-8-pages*'; $i++) { Start-Sleep -Milliseconds 500; $app.Refresh() }
    Check ($app.MainWindowTitle -like '*booklet-test-8-pages*') "it starts and opens a PDF (window: '$($app.MainWindowTitle)')"
    $app
}

function Uninstall([string] $name) {
    Write-Host "== $name"
    # As Windows Settings does it, plus /VERYSILENT. The uninstaller hands over to a copy of itself.
    $command = (Get-ItemProperty $entry).QuietUninstallString
    Check ([bool] $command) 'Windows Settings has an uninstall command'
    Start-Process (Join-Path $dir 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
    for ($i = 0; $i -lt 60 -and (Test-Path $dir); $i++) { Start-Sleep -Milliseconds 500 }
    if (Test-Path $dir) { Get-ChildItem -Recurse $dir | Select-Object -First 20 | Out-Host }
    Check (-not (Test-Path $dir)) 'the program folder is gone'
    Check (-not (Test-Path $link)) 'the Start menu entry is gone'
    Check (-not (Test-Path $menu)) 'the right-click menu is gone'
    Check (-not (Test-Path $entry)) 'Windows Settings no longer lists it'
}

$certificates = Certificates
Install '1-new'
$app = Start-App

Install '2-over-a-running-copy'
$app.Refresh()
Check $app.HasExited 'the running copy was closed first'
$app = Start-App
$null = $app.CloseMainWindow()
Check $app.WaitForExit(20000) 'it closes normally'

Uninstall '3-uninstall'
Check ((Certificates) -eq $certificates) 'no certificate was added'

Write-Host '== 4-install.ps1, the developer way'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'install.ps1') | Out-Host
Check (Test-Path $exe) 'install.ps1 installed it'
$package = [bool] (powershell -NoProfile -Command 'Get-AppxPackage -Name PdfPrint')
Check (Test-Path "$dir\PdfPrintShell.dll") "with the Windows 11 menu handler (package registered: $package)"
Set-Content "$dir\left-over.dll" 'from an older version'

Install '5-over-install.ps1'
Check (-not (powershell -NoProfile -Command 'Get-AppxPackage -Name PdfPrint')) 'the old Windows 11 menu package is gone'
Check (-not (Test-Path "$dir\PdfPrintShell.dll")) 'and so is its handler'
Check (-not (Test-Path "$dir\left-over.dll")) 'left-over files are gone'
$app = Start-App
$null = $app.CloseMainWindow()
Check $app.WaitForExit(20000) 'it closes normally'

Write-Host '== 6-install.ps1 over the setup version'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'install.ps1') -Classic | Out-Host
Check (Test-Path $exe) 'install.ps1 installed it'
Check (-not (Test-Path $entry)) 'and Windows Settings has no stale entry'

Install '7-and-back'
Uninstall '8-uninstall'
Write-Host 'All setup checks passed.' -ForegroundColor Green
