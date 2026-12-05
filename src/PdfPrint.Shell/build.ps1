<#
.SYNOPSIS
    Builds PdfPrintShell.dll (x64) with whichever MSVC toolset vswhere finds.
.OUTPUTS
    Path of the built DLL.
#>
[CmdletBinding()]
param(
    [string] $OutDir
)

$ErrorActionPreference = 'Stop'
if (-not $OutDir) { $OutDir = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\shell' }

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) { throw "Visual Studio / Build Tools not found (no vswhere.exe). Install the 'Desktop development with C++' workload." }
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw "No MSVC C++ toolset found. Install the 'Desktop development with C++' workload." }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'

New-Item -ItemType Directory -Force $OutDir | Out-Null
$src = Join-Path $PSScriptRoot 'PdfPrintShell.cpp'
$def = Join-Path $PSScriptRoot 'PdfPrintShell.def'
$dll = Join-Path $OutDir 'PdfPrintShell.dll'

$cl = "cl /nologo /utf-8 /std:c++17 /EHsc /O2 /MT /W4 /WX /DUNICODE /D_UNICODE /LD `"$src`" " +
      "/Fo`"$OutDir\\`" /Fe`"$dll`" /link /DEF:`"$def`" user32.lib ole32.lib shell32.lib shlwapi.lib runtimeobject.lib"

$ErrorActionPreference = 'Continue'   # cl writes to stderr; don't let PowerShell 5.1 treat that as fatal
$output = cmd /c "`"$vcvars`" >nul 2>&1 && $cl 2>&1"
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $dll)) {
    $output | Write-Host
    throw "Building PdfPrintShell.dll failed."
}
$dll


