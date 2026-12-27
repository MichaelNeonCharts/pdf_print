<#
.SYNOPSIS
    Builds PDF View/Print and installs it for the current user.

.DESCRIPTION
    1. Builds PdfPrintShell.dll (Windows 11 context menu handler) and publishes the app.
    2. Copies everything to %LOCALAPPDATA%\Programs\PdfPrint and adds a Start menu shortcut.
    3. Registers a signed *sparse package* so "PDF View/Print" appears on the Windows 11 top-level
       right-click menu for PDFs. The first time, a self-signed certificate is created and
       trusted, which needs ONE admin (UAC) prompt. Later installs reuse it.
    4. Registers the "Open with" entry (HKCU). If the package step fails or -Classic is given, the
       classic registry menu (under "Show more options") is used instead.

.PARAMETER Classic
    Skip the package and use only the classic registry menu (no admin needed).
#>
[CmdletBinding()]
param(
    [string] $InstallDir,
    [switch] $Classic
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $InstallDir) { $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\PdfPrint' }
$project = Join-Path $repo 'src\PdfPrint.App\PdfPrint.App.csproj'
$artifacts = Join-Path $repo 'artifacts'
$staging = Join-Path $repo 'publish'
$packageName = 'PdfPrint'
$publisher = 'CN=PdfPrint Dev'

function Write-Step([string] $text) { Write-Host "==> $text" -ForegroundColor Cyan }

# ---- 0. Preconditions ------------------------------------------------------------------------

$running = Get-Process -Name PdfPrint -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$InstallDir*" }
if ($running) { throw "PDF View/Print is running from $InstallDir. Close it and try again." }

# ---- 1. Build --------------------------------------------------------------------------------

$shellDll = $null
if (-not $Classic) {
    Write-Step 'Building Windows 11 context menu handler'
    try {
        $shellDll = & (Join-Path $repo 'src\PdfPrint.Shell\build.ps1') -OutDir (Join-Path $artifacts 'shell')
    } catch {
        Write-Warning "Couldn't build PdfPrintShell.dll ($($_.Exception.Message)). Falling back to the classic menu."
        $Classic = $true
    }
}

Write-Step 'Publishing app'
dotnet publish $project -c Release -r win-x64 --self-contained true -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# ---- 2. Copy files ---------------------------------------------------------------------------

Write-Step "Installing to $InstallDir"
$existing = Get-AppxPackage -Name $packageName -ErrorAction SilentlyContinue
if ($existing) { $existing | Remove-AppxPackage }

# A copy from the setup file is listed in Windows Settings; let its own uninstaller take it off.
$uninstaller = Join-Path $InstallDir 'unins000.exe'
if (Test-Path $uninstaller) {
    Start-Process $uninstaller -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
    for ($i = 0; $i -lt 60 -and (Test-Path $uninstaller); $i++) { Start-Sleep -Milliseconds 500 }
}

New-Item -ItemType Directory -Force $InstallDir | Out-Null
# Explorer may still have the old handler loaded; a loaded DLL can be renamed but not deleted.
Get-ChildItem $InstallDir -Filter 'PdfPrintShell.dll*' -ErrorAction SilentlyContinue | ForEach-Object {
    try { Remove-Item $_.FullName -Force }
    catch { Rename-Item $_.FullName "$($_.Name).$([DateTime]::Now.Ticks).old" -ErrorAction SilentlyContinue }
}
Get-ChildItem $InstallDir -Exclude '*.old' | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item -Recurse -Force (Join-Path $staging '*') $InstallDir
if ($shellDll) { Copy-Item -Force $shellDll $InstallDir }

$exe = Join-Path $InstallDir 'PdfPrint.exe'

$programs = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
# Shortcuts from before the name changed.
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $programs 'PDF Print.lnk'), (Join-Path $programs 'PDF Print instructions.lnk')
$startMenu = Join-Path $programs 'PDF View and Print.lnk'
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut($startMenu)
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $InstallDir
$lnk.IconLocation = "$exe,0"
$lnk.Description = 'View PDFs, and print them single-sided, double-sided or as a booklet'
$lnk.Save()
$lnk = $shell.CreateShortcut((Join-Path $programs 'PDF View and Print instructions.lnk'))
$lnk.TargetPath = Join-Path $InstallDir 'Instructions.html'
$lnk.Save()

# ---- 3. Sparse package -----------------------------------------------------------------------

function Find-SdkTool([string] $name) {
    $tool = Get-ChildItem (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin') -Recurse -Filter $name -ErrorAction SilentlyContinue |
        Where-Object { $_.DirectoryName -match '\\x64$' } | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $tool) { throw "$name not found. Install the Windows 10/11 SDK." }
    $tool.FullName
}

function Get-SigningCertificate {
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object {
        $_.Subject -eq $publisher -and $_.NotAfter -gt (Get-Date).AddDays(30) -and $_.HasPrivateKey
    } | Sort-Object NotAfter -Descending | Select-Object -First 1
    if (-not $cert) {
        Write-Step 'Creating self-signed signing certificate'
        $cert = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature `
            -FriendlyName 'PDF Print (local package signing)' -CertStoreLocation Cert:\CurrentUser\My `
            -NotAfter (Get-Date).AddYears(5) `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    }
    $cert
}

$packaged = $false
if (-not $Classic) {
    try {
        Write-Step 'Building sparse package'
        $makeappx = Find-SdkTool 'makeappx.exe'
        $signtool = Find-SdkTool 'signtool.exe'

        [xml] $props = Get-Content (Join-Path $repo 'Directory.Build.props')
        $version = "$($props.Project.PropertyGroup.Version).0"

        $pkgDir = Join-Path $artifacts 'package'
        if (Test-Path $pkgDir) { Remove-Item -Recurse -Force $pkgDir }
        New-Item -ItemType Directory -Force $pkgDir | Out-Null
        Copy-Item -Recurse (Join-Path $repo 'src\PdfPrint.Shell\Package\Assets') $pkgDir
        (Get-Content (Join-Path $repo 'src\PdfPrint.Shell\Package\AppxManifest.xml') -Raw).
            Replace('{VERSION}', $version).Replace('{PUBLISHER}', $publisher) |
            Set-Content -Encoding UTF8 (Join-Path $pkgDir 'AppxManifest.xml')

        $msix = Join-Path $artifacts 'PdfPrint.msix'
        & $makeappx pack /d $pkgDir /p $msix /nv /o | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'makeappx failed.' }

        $cert = Get-SigningCertificate
        & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint /s My $msix | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'signtool failed.' }

        if (-not (Test-Path "Cert:\LocalMachine\TrustedPeople\$($cert.Thumbprint)")) {
            Write-Step 'Trusting the signing certificate (one-time; approve the UAC prompt)'
            $cer = Join-Path $artifacts 'PdfPrint-signing.cer'
            Export-Certificate -Cert $cert -FilePath $cer | Out-Null
            $cmd = "Import-Certificate -FilePath '$cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null"
            Start-Process powershell -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', $cmd
            if (-not (Test-Path "Cert:\LocalMachine\TrustedPeople\$($cert.Thumbprint)")) {
                throw 'The certificate was not trusted (UAC prompt declined?).'
            }
        }

        Write-Step 'Registering package'
        Add-AppxPackage -Path $msix -ExternalLocation $InstallDir
        $packaged = $true
    } catch {
        Write-Warning "Windows 11 menu not installed: $($_.Exception.Message)"
        Write-Warning 'Using the classic menu (under "Show more options") instead.'
    }
}

# ---- 4. HKCU registration ---------------------------------------------------------------------

Write-Step 'Registering Explorer integration'
$regArgs = @('--register', '--quiet')
if ($packaged) { $regArgs += '--no-classic-menu' }
Start-Process -FilePath $exe -ArgumentList $regArgs -Wait

if ($packaged) {
    Write-Host 'Done. Right-click a PDF -> PDF View/Print.' -ForegroundColor Green
} else {
    Write-Host 'Done. Right-click a PDF -> Show more options -> PDF View/Print.' -ForegroundColor Green
}
