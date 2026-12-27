<#
.SYNOPSIS
    Removes PDF Print for the current user: package, right-click menu, Start menu shortcut and
    program files. Settings (%APPDATA%\PdfPrint) and logs (%LOCALAPPDATA%\PdfPrint) are kept
    unless -RemoveData. The signing certificate is kept unless -RemoveCertificate (needs admin).
#>
[CmdletBinding()]
param(
    [string] $InstallDir,
    [switch] $RemoveData,
    [switch] $RemoveCertificate
)

$ErrorActionPreference = 'Stop'
if (-not $InstallDir) { $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\PdfPrint' }
$exe = Join-Path $InstallDir 'PdfPrint.exe'

Get-AppxPackage -Name PdfPrint -ErrorAction SilentlyContinue | Remove-AppxPackage

if (Test-Path $exe) {
    Start-Process -FilePath $exe -ArgumentList '--unregister', '--quiet' -Wait
}

Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\PDF Print.lnk')
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\PDF Print instructions.lnk')

if (Test-Path $InstallDir) {
    Remove-Item -Recurse -Force $InstallDir -ErrorAction SilentlyContinue
    if (Test-Path $InstallDir) {
        Write-Warning "Some files in $InstallDir are still in use by Explorer (the menu handler). Sign out and back in, then delete the folder."
    }
}

if ($RemoveData) {
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'PdfPrint')
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue (Join-Path $env:LOCALAPPDATA 'PdfPrint')
}

if ($RemoveCertificate) {
    $certs = Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -eq 'CN=PdfPrint Dev'
    foreach ($c in $certs) {
        $cmd = "Remove-Item -Force 'Cert:\LocalMachine\TrustedPeople\$($c.Thumbprint)' -ErrorAction SilentlyContinue"
        Start-Process powershell -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', $cmd
        Remove-Item -Force $c.PSPath
    }
}

Write-Host 'PDF Print removed.'
