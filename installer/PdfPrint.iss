; PDF View/Print setup, built with Inno Setup 6 (https://jrsoftware.org/isinfo.php) by scripts\build-setup.ps1.
;
; Installs for the current user, without admin rights, into the same folder as scripts\install.ps1.
; It is not signed, and it never creates, trusts or ships a certificate. That is why it uses the
; classic right-click menu: the top-level Windows 11 menu needs a signed package.

#ifndef AppVersion
  #error Run scripts\build-setup.ps1, which passes in AppVersion and SourceDir
#endif

[Setup]
AppId={{8D5B1F0A-3C7E-4E52-9B0D-6A4C2F7E91D3}
AppName=PDF View/Print
AppVersion={#AppVersion}
AppVerName=PDF View/Print {#AppVersion}
AppCopyright=Copyright (c) 2026 Michael Reeves
AppPublisher=Michael Reeves
VersionInfoVersion={#AppVersion}
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\PdfPrint
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=PdfViewPrint-Setup-{#AppVersion}
SetupIconFile=..\src\PdfPrint.App\PdfPrint.ico
UninstallDisplayName=PDF View/Print
UninstallDisplayIcon={app}\PdfPrint.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; Closes a running copy (after asking, unless silent) so that its files can be replaced.
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes

[InstallDelete]
; Files an earlier version had and this one may not. Never unins*.*, which belong to this setup.
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.json"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\*.old"
; Shortcuts from before the name changed.
Type: files; Name: "{userprograms}\PDF Print.lnk"
Type: files; Name: "{userprograms}\PDF Print instructions.lnk"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\PDF View and Print"; Filename: "{app}\PdfPrint.exe"; Comment: "View PDFs, and print them single-sided, double-sided or as a booklet"
Name: "{userprograms}\PDF View and Print instructions"; Filename: "{app}\Instructions.html"

[Run]
Filename: "{app}\PdfPrint.exe"; Parameters: "--register --quiet"; StatusMsg: "Adding the right-click menu..."; Flags: runhidden
Filename: "{app}\PdfPrint.exe"; Description: "Open PDF View/Print"; Flags: postinstall nowait skipifsilent
Filename: "{app}\Instructions.html"; Description: "Read the instructions"; Flags: postinstall nowait skipifsilent shellexec unchecked

[UninstallRun]
Filename: "{app}\PdfPrint.exe"; Parameters: "--unregister --quiet"; Flags: runhidden; RunOnceId: "Unregister"

[UninstallDelete]
Type: files; Name: "{app}\*.old"
Type: dirifempty; Name: "{app}"

[Messages]
WelcomeLabel2=This will install [name/ver] for you on this computer. It doesn't need admin rights.%n%nTo print or view a PDF from File Explorer afterwards, right-click it, then choose Show more options, PDF View/Print.
FinishedLabel=[name] is installed. Open it from the Start menu, or right-click a PDF, then choose Show more options, PDF View/Print.

[Code]
{ A copy installed by scripts\install.ps1 has a package for the Windows 11 menu and its handler DLL.
  Both go, or "PDF View/Print" would show twice. The certificate that script made is left alone, because
  removing it needs admin rights: scripts\uninstall.ps1 -RemoveCertificate does that. }
procedure RemoveScriptInstall;
var
  Handler: String;
  Code: Integer;
begin
  Handler := ExpandConstant('{app}\PdfPrintShell.dll');
  if not FileExists(Handler) then
    exit;
  Log('Found a copy installed by install.ps1; removing its Windows 11 menu package.');
  if not Exec('powershell.exe',
    '-NoProfile -NonInteractive -Command "Get-AppxPackage -Name PdfPrint -Publisher ''CN=PdfPrint Dev'' | Remove-AppxPackage"',
    '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    Log(Format('Removing the package returned %d.', [Code]));
  { Explorer may still hold the DLL. It can be renamed then, and goes at the next install or uninstall. }
  if not DeleteFile(Handler) then
    RenameFile(Handler, Handler + '.' + GetDateTimeString('yyyymmddhhnnss', #0, #0) + '.old');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    RemoveScriptInstall;
end;
