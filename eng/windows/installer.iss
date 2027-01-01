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
; Not with the Restart Manager: closing the application with it stopped the whole machine on GitHub's Windows
; agents (ADR 0066). PrepareToInstall below asks the application to close instead.
CloseApplications=no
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

function EnumWindows(Callback: Longword; Parameter: Longint): BOOL;
  external 'EnumWindows@user32.dll stdcall setuponly';
function IsWindowVisible(Window: HWND): BOOL;
  external 'IsWindowVisible@user32.dll stdcall setuponly';
function IsWindowEnabled(Window: HWND): BOOL;
  external 'IsWindowEnabled@user32.dll stdcall setuponly';
function GetWindow(Window: HWND; Command: DWORD): HWND;
  external 'GetWindow@user32.dll stdcall setuponly';
function SetForegroundWindow(Window: HWND): BOOL;
  external 'SetForegroundWindow@user32.dll stdcall setuponly';
function GetWindowThreadProcessId(Window: HWND; var ProcessId: DWORD): DWORD;
  external 'GetWindowThreadProcessId@user32.dll stdcall setuponly';
function OpenProcess(Access: DWORD; Inherit: BOOL; ProcessId: DWORD): THandle;
  external 'OpenProcess@kernel32.dll stdcall setuponly';
function QueryFullProcessImageName(Process: THandle; Flags: DWORD; Name: String; var Size: DWORD): BOOL;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall setuponly';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall setuponly';

var
  AskedToClose, InFront: Boolean;

function PathOfProcess(ProcessId: DWORD): String;
var
  Process: THandle;
  Size: DWORD;
begin
  Result := '';
  // PROCESS_QUERY_LIMITED_INFORMATION
  Process := OpenProcess($1000, False, ProcessId);
  if Process <> 0 then begin
    Size := 1024;
    SetLength(Result, Size);
    if QueryFullProcessImageName(Process, 0, Result, Size) then
      SetLength(Result, Size)
    else
      Result := '';
    CloseHandle(Process);
  end;
end;

// Only the application that is being updated: the Store version or an unpacked archive may run beside it.
function CloseWindowOfApplication(Window: HWND; Parameter: Longint): BOOL;
var
  ProcessId: DWORD;
begin
  Result := True;
  if IsWindowVisible(Window) then begin
    GetWindowThreadProcessId(Window, ProcessId);
    if CompareText(PathOfProcess(ProcessId), ExpandConstant('{app}\EdsDcfStudio.exe')) = 0 then begin
      // A dialog has an owner (GW_OWNER) and disables it. Closing it would answer it with "Cancel", so it is
      // left to the user, and the main window is asked once it is gone.
      if IsWindowEnabled(Window) then begin
        if GetWindow(Window, 4) = 0 then begin
          Log('Asking the running application to close.');
          // WM_CLOSE, as the window's own button: the application still asks about unsaved changes.
          PostMessage(Window, $0010, 0, 0);
          AskedToClose := True;
        end;
        // A question of the application must not stay hidden behind the installer.
        if not WizardSilent and not InFront then begin
          SetForegroundWindow(Window);
          InFront := True;
        end;
      end;
    end;
  end;
end;

// Before an update the running application is asked to close. When it stays open, nothing is installed.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Message: String;
  Callback: Longword;
  Attempt: Integer;
begin
  Result := '';
  if not IsApplicationInUse then Exit;
  Message := FmtMessage(SetupMessage(msgSetupAppRunningError), ['EdsDcf Studio']);
  Callback := CreateCallback(@CloseWindowOfApplication);
  while IsApplicationInUse and (WizardSilent or (MsgBox(Message, mbError, MB_OKCANCEL) = IDOK)) do begin
    AskedToClose := False;
    InFront := False;
    for Attempt := 1 to 60 do
      if IsApplicationInUse then begin
        // An application that is just starting has no window yet. Once asked, it is left to the user's answer.
        if not AskedToClose then EnumWindows(Callback, 0);
        Sleep(500);
      end;
    if WizardSilent then Break;
  end;
  if IsApplicationInUse then Result := Message;
end;

// An uninstallation does not close the application: the executable would stay behind without a word.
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
