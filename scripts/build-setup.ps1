<#
.SYNOPSIS
    Builds artifacts\PdfViewPrint-Setup-<version>.exe, a setup file for people without developer tools.
    Needs the .NET SDK and Inno Setup 6 (https://jrsoftware.org/isdl.php). The result isn't signed.
.OUTPUTS
    Path of the setup file.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repo 'artifacts'
$source = Join-Path $artifacts 'setup-files'

$iscc = @(
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it from https://jrsoftware.org/isdl.php' }

[xml] $props = Get-Content (Join-Path $repo 'Directory.Build.props')
$version = "$($props.Project.PropertyGroup.Version)".Trim()

if (Test-Path $source) { Remove-Item -Recurse -Force $source }
dotnet publish (Join-Path $repo 'src\PdfPrint.App\PdfPrint.App.csproj') -c Release -r win-x64 --self-contained true -o $source --nologo -v quiet | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

foreach ($file in 'PdfPrint.exe', 'pdfium.dll', 'Instructions.html', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt') {
    if (-not (Test-Path (Join-Path $source $file))) { throw "$file is missing from the published app." }
}

& $iscc /Qp "/DAppVersion=$version" "/DSourceDir=$source" "/O$artifacts" (Join-Path $repo 'installer\PdfPrint.iss') | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }

$setup = Get-Item (Join-Path $artifacts "PdfViewPrint-Setup-$version.exe")
Write-Host ("Built {0} ({1:N0} MB)" -f $setup.Name, ($setup.Length / 1MB)) -ForegroundColor Green
$setup.FullName
