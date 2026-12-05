<#
.SYNOPSIS
    Removes PDF Print for the current user: right-click menu, Start menu shortcut and program files.
    Settings (%APPDATA%\PdfPrint) and logs (%LOCALAPPDATA%\PdfPrint) are kept unless -RemoveData.
#>
[CmdletBinding()]
param(
    [string] $InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\PdfPrint'),
    [switch] $RemoveData
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $InstallDir 'PdfPrint.exe'

if (Test-Path $exe) {
    Start-Process -FilePath $exe -ArgumentList '--unregister', '--quiet' -Wait
}

Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\PDF Print.lnk')
if (Test-Path $InstallDir) { Remove-Item -Recurse -Force $InstallDir }

if ($RemoveData) {
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'PdfPrint')
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue (Join-Path $env:LOCALAPPDATA 'PdfPrint')
}

Write-Host "PDF Print removed."
