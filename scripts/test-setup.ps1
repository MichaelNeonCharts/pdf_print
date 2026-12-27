<#
.SYNOPSIS
    Installs, starts, upgrades and removes PDF View/Print with the setup file, and checks every step.
    For throwaway machines: it removes any copy of the current user and adds a test user, so it only
    runs in CI unless -Force is given. Needs admin itself; the setup file doesn't.
.PARAMETER OldSource
    A checkout of an earlier version, whose own install.ps1 makes the copy to upgrade from.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [string] $OldSource,
    [switch] $Force
)

$ErrorActionPreference = 'Stop'
if (-not $env:CI -and -not $Force) { throw 'This removes PDF View/Print from this account. Use -Force if that is what you want.' }

$repo = Split-Path -Parent $PSScriptRoot
$Setup = (Resolve-Path $Setup).Path
$logs = Join-Path $repo 'artifacts\setup-logs'
New-Item -ItemType Directory -Force $logs | Out-Null

$dir = Join-Path $env:LOCALAPPDATA 'Programs\PdfPrint'
$exe = Join-Path $dir 'PdfPrint.exe'
$programs = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$menuParent = 'HKCU:\Software\Classes\SystemFileAssociations\.pdf\shell'
$menu = "$menuParent\PdfPrint"
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D5B1F0A-3C7E-4E52-9B0D-6A4C2F7E91D3}_is1'
$settings = Join-Path $env:APPDATA 'PdfPrint\settings.json'
[xml] $props = Get-Content (Join-Path $repo 'Directory.Build.props')
$version = "$($props.Project.PropertyGroup.Version)".Trim()
$sample = Join-Path $repo 'samples\booklet-test-8-pages.pdf'

function Check([bool] $ok, [string] $what) {
    if (-not $ok) { throw "FAILED: $what" }
    Write-Host "  ok  $what"
}

function Certificates {
    @(Get-ChildItem Cert:\CurrentUser, Cert:\LocalMachine -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -like '*PdfPrint*' }).Count
}

function Shortcuts { (Get-ChildItem $programs -Filter 'PDF *.lnk' | ForEach-Object BaseName | Sort-Object) -join ', ' }
function Package { powershell -NoProfile -Command '(Get-AppxPackage -Name PdfPrint).Version' }

function Check-Names {
    Check ((Shortcuts) -eq 'PDF View and Print, PDF View and Print instructions') "the Start menu has the new names only ($(Shortcuts))"
}

function Check-ClassicMenu {
    Check (@(Get-ChildItem $menuParent).Count -eq 1) 'there is one entry in the right-click menu'
    Check ((Get-ItemProperty $menu).MUIVerb -eq 'PDF View/Print') "called '$((Get-ItemProperty $menu).MUIVerb)'"
    $items = (Get-ChildItem "$menu\shell" | Sort-Object PSChildName | ForEach-Object { (Get-ItemProperty $_.PSPath).MUIVerb }) -join ', '
    Check ($items -like 'View, Single-sided A4, Double-sided A4, Booklet (A3), Booklet (A4), Open PDF View/Print*') "with: $items"
}

function Install([string] $name) {
    Write-Host "== $name"
    $p = Start-Process $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$logs\$name.log`"" -Wait -PassThru
    Check ($p.ExitCode -eq 0) "setup finished (exit code $($p.ExitCode))"
    Check (Test-Path $exe) 'the program is there'
    Check ((Get-Item $exe).VersionInfo.LegalCopyright -like '*2026 Michael Reeves*') 'its details carry the copyright'
    Check ((Test-Path "$dir\LICENSE.txt") -and (Test-Path "$dir\THIRD-PARTY-NOTICES.txt")) 'the licence and notices are there'
    Check (Test-Path "$dir\Instructions.html") 'so are the instructions'
    $listed = Get-ItemProperty $entry
    Check ($listed.DisplayVersion -eq $version -and $listed.DisplayName -eq 'PDF View/Print') "Windows Settings lists '$($listed.DisplayName)' $($listed.DisplayVersion)"
    Check (-not (Test-Path $entry.Replace('HKCU:', 'HKLM:'))) 'nothing was installed for all users'
    Check-Names
    Check-ClassicMenu
}

function Start-App([string] $title, [string[]] $arguments) {
    $app = Start-Process $exe -ArgumentList $arguments -PassThru
    for ($i = 0; $i -lt 120 -and $app.MainWindowTitle -ne $title; $i++) { Start-Sleep -Milliseconds 500; $app.Refresh() }
    Check ($app.MainWindowTitle -eq $title) "it starts (window: '$($app.MainWindowTitle)')"
    $app
}

function Stop-App($app) {
    $null = $app.CloseMainWindow()
    Check $app.WaitForExit(20000) 'it closes normally'
}

function Uninstall([string] $name) {
    Write-Host "== $name"
    Check ([bool] (Get-ItemProperty $entry).QuietUninstallString) 'Windows Settings has an uninstall command'
    Start-Process (Join-Path $dir 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
    for ($i = 0; $i -lt 60 -and (Test-Path $dir); $i++) { Start-Sleep -Milliseconds 500 }
    if (Test-Path $dir) { Get-ChildItem -Recurse $dir | Select-Object -First 20 | Out-Host }
    Check (-not (Test-Path $dir)) 'the program folder is gone'
    Check (-not (Shortcuts)) 'the Start menu entries are gone'
    Check (-not (Test-Path $menu)) 'the right-click menu is gone'
    Check (-not (Test-Path $entry)) 'Windows Settings no longer lists it'
}

function Install-FromSource([string] $source, [string[]] $options) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'scripts\install.ps1') @options | Out-Host
    Check (Test-Path $exe) 'install.ps1 installed it'
}

$certificates = Certificates
Install '1-new'
$app = Start-App "PDF View/Print – booklet-test-8-pages.pdf" "`"$sample`""

Install '2-over-a-running-copy'
$app.Refresh()
Check $app.HasExited 'the running copy was closed first'
# The menu's View command, exactly as registered
$command = (Get-ItemProperty "$menu\shell\1view\command").'(default)'
Check ($command -eq "`"$exe`" --view `"%1`"") "View runs: $command"
Stop-App (Start-App "booklet-test-8-pages.pdf – PDF View/Print" '--view', "`"$sample`"")
Uninstall '3-uninstall'
Check ((Certificates) -eq $certificates) 'no certificate was added'

Write-Host '== 4-the earlier version, from its own install.ps1'
Install-FromSource $OldSource
Check ((Shortcuts) -eq 'PDF Print') 'with the old name in the Start menu'
Check ((Test-Path "$dir\PdfPrintShell.dll") -and (Package)) "and the Windows 11 menu package ($(Package))"
New-Item -ItemType Directory -Force (Split-Path $settings) | Out-Null
Set-Content $settings '{ "LastPrinter": "Kept", "LastMode": "BookletA3", "BookletFlipBackSides": true }'

Install '5-setup-over-the-earlier-version'
Check (-not (Package)) 'the old Windows 11 menu package is gone'
Check (-not (Test-Path "$dir\PdfPrintShell.dll")) 'and so is its handler'
Check ((Get-Content $settings -Raw) -like '*"Kept"*"BookletA3"*') 'the settings were kept'
Stop-App (Start-App "PDF View/Print – booklet-test-8-pages.pdf" "`"$sample`"")

Write-Host '== 6-this install.ps1 over the setup version'
Install-FromSource $repo
Check (-not (Test-Path $entry)) 'Windows Settings has no stale entry'
Check (-not (Test-Path $menu)) 'the classic menu is gone, because'
Check ((Package) -eq "$version.0") "the Windows 11 menu package is there ($(Package))"
Check-Names

Write-Host '== 7-this install.ps1 over the earlier version'
Install-FromSource $OldSource
Install-FromSource $repo
Check ((Package) -eq "$version.0") "there is one package, the new one ($(Package))"
Check (-not (Test-Path $menu)) 'and no second menu entry'
Check-Names
Check ((Get-ItemProperty 'HKCU:\Software\Classes\Applications\PdfPrint.exe').FriendlyAppName -eq 'PDF View/Print') '"Open with" has the new name'

Install '8-setup-again'
Check (-not (Package)) 'the Windows 11 menu package is gone'
Uninstall '9-uninstall'

Write-Host '== 10-someone who is not an admin'
$name = 'pdfprinttest'
$secret = ConvertTo-SecureString ([guid]::NewGuid().ToString('N') + 'aA1!') -AsPlainText -Force
New-LocalUser $name -Password $secret | Out-Null
Add-LocalGroupMember -Group 'Users' -Member $name -ErrorAction SilentlyContinue
Check (-not (Get-LocalGroupMember 'Administrators' | Where-Object Name -like "*\$name")) 'the test user is no admin'
$shared = Join-Path $env:PUBLIC 'Setup.exe'
Copy-Item $Setup $shared
$p = Start-Process $shared -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru `
    -Credential ([pscredential]::new($name, $secret)) -LoadUserProfile -UseNewEnvironment -WorkingDirectory $env:PUBLIC
Check ($p.ExitCode -eq 0) "setup finished (exit code $($p.ExitCode))"
Check (Test-Path "$env:SystemDrive\Users\$name\AppData\Local\Programs\PdfPrint\PdfPrint.exe") "the program is in that user's own folder"

Write-Host 'All setup checks passed.' -ForegroundColor Green
