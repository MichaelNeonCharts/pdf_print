<#
.SYNOPSIS
    Builds PDF Print and installs it for the current user (no admin needed).

.DESCRIPTION
    Publishes a self-contained build to %LOCALAPPDATA%\Programs\PdfPrint, adds a Start menu
    shortcut and registers the Explorer right-click menu (HKCU only).
#>
[CmdletBinding()]
param(
    [string] $InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\PdfPrint'),
    [switch] $NoRegister
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src\PdfPrint.App\PdfPrint.App.csproj'
$staging = Join-Path $repo 'publish'

$running = Get-Process -Name PdfPrint -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$InstallDir*" }
if ($running) {
    throw "PDF Print is running from $InstallDir. Close it and try again."
}

Write-Host "Publishing..."
dotnet publish $project -c Release -r win-x64 --self-contained true -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

Write-Host "Installing to $InstallDir"
if (Test-Path $InstallDir) { Remove-Item -Recurse -Force $InstallDir }
New-Item -ItemType Directory -Force $InstallDir | Out-Null
Copy-Item -Recurse -Force (Join-Path $staging '*') $InstallDir

$exe = Join-Path $InstallDir 'PdfPrint.exe'

# Start menu shortcut (also a drag-and-drop target if pinned to the taskbar or desktop)
$startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\PDF Print.lnk'
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut($startMenu)
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $InstallDir
$lnk.IconLocation = 'shell32.dll,16'
$lnk.Description = 'Print PDFs single-sided, double-sided or as an A3 booklet'
$lnk.Save()

if (-not $NoRegister) {
    Write-Host "Registering Explorer right-click menu..."
    Start-Process -FilePath $exe -ArgumentList '--register', '--quiet' -Wait
}

Write-Host "Done. Right-click a PDF -> Show more options -> PDF Print."
