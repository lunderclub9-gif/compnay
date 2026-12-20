; COMPANY GUARD Windows installer
#define AppName "COMPANY GUARD"
#define AppVersion "1.0.0-preview.2"
#define AppPublisher "COMPANY GUARD"
#define DesktopExe "CompanyGuard.Desktop.exe"
#define ServiceExe "CompanyGuard.Service.exe"

[Setup]
AppId={{B9D8D0C2-74E5-4B18-8D8C-4A8E65B9B30A}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\COMPANY GUARD
DefaultGroupName=COMPANY GUARD
OutputDir=.
OutputBaseFilename=COMPANY-GUARD-Setup-Windows-x64
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
Uninstallable=yes
SetupLogging=yes

[Dirs]
Name: "{commonappdata}\CompanyGuard"; Permissions: users-modify

[Files]
; The script is in installer/, while publish/ is at the repository root.
Source: "..\publish\desktop\*"; DestDir: "{app}\Desktop"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\publish\server\*"; DestDir: "{app}\Service"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\COMPANY GUARD"; Filename: "{app}\Desktop\{#DesktopExe}"
Name: "{autodesktop}\COMPANY GUARD"; Filename: "{app}\Desktop\{#DesktopExe}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Créer une icône sur le Bureau"; GroupDescription: "Raccourcis supplémentaires :"; Flags: checkedonce

[Run]
Filename: "{sys}\sc.exe"; Parameters: "create CompanyGuardService binPath= """"{app}\Service\{#ServiceExe}"""" start= auto obj= LocalSystem"; Flags: runhidden waituntilterminated
Filename: "{sys}\sc.exe"; Parameters: "description CompanyGuardService ""COMPANY GUARD local application server"""; Flags: runhidden waituntilterminated
Filename: "{sys}\sc.exe"; Parameters: "start CompanyGuardService"; Flags: runhidden waituntilterminated; StatusMsg: "Démarrage du serveur COMPANY GUARD..."

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop CompanyGuardService"; Flags: runhidden waituntilterminated
Filename: "{sys}\sc.exe"; Parameters: "delete CompanyGuardService"; Flags: runhidden waituntilterminated

[Code]
function InitializeSetup(): Boolean;
begin
  Result := IsWin64;
  if not Result then
    MsgBox('COMPANY GUARD nécessite Windows 64 bits.', mbError, MB_OK);
end;
