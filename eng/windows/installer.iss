; The Windows installer, compiled by eng/windows/package-installer.ps1 with Inno Setup 6.
;
; It installs for the current user, without administrator rights; the first dialog offers "for all users".
; The four file types are offered under "Open with", as the Store package does: which application opens
; them by default stays the user's choice.

#ifndef AppVersion
  #error AppVersion, NumericVersion, Architecture, Source and Output are set by package-installer.ps1
#endif

[Setup]
; Never change the AppId: updates find the installed version by it, and the WinGet manifest names it.
AppId={{1CE90563-65D0-4363-81F0-8E3D0C11D3BC}
AppName=EdsDcf Studio
AppVersion={#AppVersion}
AppVerName=EdsDcf Studio {#AppVersion}
AppPublisher=Dietmar Borgards
AppPublisherURL=https://studio.eds-dcf.net/
AppSupportURL=https://github.com/dborgards/eds-dcf-studio/issues
AppUpdatesURL=https://github.com/dborgards/eds-dcf-studio/releases/latest
AppCopyright=Copyright (c) 2026 Dietmar Borgards
VersionInfoVersion={#NumericVersion}
UninstallDisplayName=EdsDcf Studio
UninstallDisplayIcon={app}\EdsDcfStudio.exe
DefaultDirName={autopf}\EdsDcf Studio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
MinVersion=10.0.19041
ArchitecturesAllowed={#Architecture}
ArchitecturesInstallIn64BitMode={#Architecture}
ChangesAssociations=yes
; Asks a running application to close; it can refuse while there are unsaved changes.
CloseApplications=yes
SetupIconFile=..\..\src\EdsDcfStudio.App\Assets\EdsDcfStudio.ico
WizardStyle=modern dynamic
Compression=lzma2/max
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename={#OutputName}

; The languages of the application, except Chinese: Inno Setup has no translation of its own for it.
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; An update must not leave files of the version before.
Type: filesandordirs; Name: "{app}\Licenses"
Type: filesandordirs; Name: "{app}\Manual"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\EdsDcf Studio"; Filename: "{app}\EdsDcfStudio.exe"
Name: "{autodesktop}\EdsDcf Studio"; Filename: "{app}\EdsDcfStudio.exe"; Tasks: desktopicon

[Registry]
; "edsdcf-studio" in the Run dialog and with "start", the command of the Store package.
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\edsdcf-studio.exe"; ValueType: string; ValueData: "{app}\EdsDcfStudio.exe"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "EdsDcf Studio"; ValueData: "Software\EdsDcfStudio\Capabilities"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\EdsDcfStudio"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\EdsDcfStudio\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "EdsDcf Studio"
Root: HKA; Subkey: "Software\EdsDcfStudio\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Editor and validator for CANopen device descriptions"
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.eds"; ValueType: string; ValueData: "Electronic data sheet (EDS)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.eds\DefaultIcon"; ValueType: string; ValueData: "{app}\EdsDcfStudio.exe,0"
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.eds\shell\open\command"; ValueType: string; ValueData: """{app}\EdsDcfStudio.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.eds\OpenWithProgids"; ValueType: string; ValueName: "EdsDcfStudio.eds"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\EdsDcfStudio\Capabilities\FileAssociations"; ValueType: string; ValueName: ".eds"; ValueData: "EdsDcfStudio.eds"

Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.dcf"; ValueType: string; ValueData: "Device configuration file (DCF)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.dcf\DefaultIcon"; ValueType: string; ValueData: "{app}\EdsDcfStudio.exe,0"
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.dcf\shell\open\command"; ValueType: string; ValueData: """{app}\EdsDcfStudio.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.dcf\OpenWithProgids"; ValueType: string; ValueName: "EdsDcfStudio.dcf"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\EdsDcfStudio\Capabilities\FileAssociations"; ValueType: string; ValueName: ".dcf"; ValueData: "EdsDcfStudio.dcf"

Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.xdd"; ValueType: string; ValueData: "XML device description (XDD)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.xdd\DefaultIcon"; ValueType: string; ValueData: "{app}\EdsDcfStudio.exe,0"
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.xdd\shell\open\command"; ValueType: string; ValueData: """{app}\EdsDcfStudio.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.xdd\OpenWithProgids"; ValueType: string; ValueName: "EdsDcfStudio.xdd"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\EdsDcfStudio\Capabilities\FileAssociations"; ValueType: string; ValueName: ".xdd"; ValueData: "EdsDcfStudio.xdd"

Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.xdc"; ValueType: string; ValueData: "XML device configuration (XDC)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.xdc\DefaultIcon"; ValueType: string; ValueData: "{app}\EdsDcfStudio.exe,0"
Root: HKA; Subkey: "Software\Classes\EdsDcfStudio.xdc\shell\open\command"; ValueType: string; ValueData: """{app}\EdsDcfStudio.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.xdc\OpenWithProgids"; ValueType: string; ValueName: "EdsDcfStudio.xdc"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\EdsDcfStudio\Capabilities\FileAssociations"; ValueType: string; ValueName: ".xdc"; ValueData: "EdsDcfStudio.xdc"

[Run]
Filename: "{app}\EdsDcfStudio.exe"; Description: "{cm:LaunchProgram,EdsDcf Studio}"; Flags: nowait postinstall skipifsilent

[Code]
// A running application, or a virus scanner just after it ended, keeps the executable open.
function IsApplicationInUse: Boolean;
var
  Path: String;
  Stream: TFileStream;
begin
  Path := ExpandConstant('{app}\EdsDcfStudio.exe');
  Result := False;
  if FileExists(Path) then
    try
      Stream := TFileStream.Create(Path, fmOpenReadWrite or fmShareExclusive);
      Stream.Free;
    except
      Result := True;
    end;
end;

// Inno Setup closes the application for an update, but not for an uninstallation: the executable would
// stay behind without a word.
function InitializeUninstall: Boolean;
var
  Attempt: Integer;
begin
  Result := True;
  while Result and IsApplicationInUse do begin
    for Attempt := 1 to 20 do
      if IsApplicationInUse then Sleep(500);
    if IsApplicationInUse then
      Result := not UninstallSilent and
        (MsgBox(FmtMessage(SetupMessage(msgUninstallAppRunningError), ['EdsDcf Studio']), mbError, MB_OKCANCEL) = IDOK);
  end;
end;
