#ifndef AppVersion
  #define AppVersion "1.1.0"
#endif
#ifndef PublishDir
  #error "Pass /DPublishDir=<self-contained publish directory>."
#endif
#ifndef BuildDir
  #error "Pass /DBuildDir=<output directory>."
#endif
[Setup]
AppId={{815E6901-0F2E-477D-8947-690AD98201E2}
AppName=Nano's Easy Updater for FS25 Servers
AppVersion={#AppVersion}
AppVerName=Nano's Easy Updater for FS25 Servers {#AppVersion}
AppPublisher=Seven Labs
DefaultDirName={localappdata}\Programs\Seven Labs\NanoFS25Updater
DefaultGroupName=Nano's FS25 Updater
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
DisableDirPage=no
DisableProgramGroupPage=yes
OutputDir={#BuildDir}
OutputBaseFilename=NanoFS25Updater-Setup-win-x64
VersionInfoVersion={#AppVersion}
VersionInfoCompany=Seven Labs
VersionInfoDescription=Nano's Easy Updater for FS25 Servers
UninstallDisplayIcon={app}\NanoFS25Updater.App.exe
SetupIconFile=..\assets\updater.ico
WizardStyle=modern
Compression=lzma2/normal
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
AppMutex=Local\SevenLabs.NanoFS25Updater

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked
Name: startup; Description: "Start Nano's FS25 Updater when I sign in to Windows"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; BeforeInstall: BackupPreviousFile

[Icons]
Name: "{group}\Nano's FS25 Updater"; Filename: "{app}\NanoFS25Updater.App.exe"
Name: "{userdesktop}\Nano's FS25 Updater"; Filename: "{app}\NanoFS25Updater.App.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "NanoFS25Updater"; ValueData: """{app}\NanoFS25Updater.App.exe"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\NanoFS25Updater.App.exe"; Description: "Open Nano's FS25 Updater"; Flags: nowait postinstall skipifsilent

[Code]
var
  PreviousFiles: TArrayOfString;
  InstallFinished: Boolean;

function AttributesOf(const Name: String): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function IsSafePath(Name: String): Boolean;
var
  Parent: String;
  Flags: Cardinal;
begin
  Result := False;
  while Name <> '' do begin
    Flags := AttributesOf(Name);
    if (Flags <> $FFFFFFFF) and ((Flags and $400) <> 0) then Exit;
    Parent := ExtractFileDir(Name);
    if Parent = Name then Break;
    Name := Parent;
  end;
  Result := True;
end;

function RollbackFile(Index: Integer): String;
begin
  Result := ExpandConstant('{tmp}\NanoPrevious-') + IntToStr(Index) + '.bak';
end;

procedure BackupPreviousFile;
var
  Destination, InstallRoot: String;
  Index: Integer;
begin
  Destination := CurrentFilename;
  if not FileExists(Destination) then Exit;
  InstallRoot := AddBackslash(ExpandConstant('{app}'));
  if (CompareText(Copy(Destination, 1, Length(InstallRoot)), InstallRoot) <> 0) or not IsSafePath(Destination) then begin
    RaiseException('The installer could not safely back up an existing application file.');
  end;
  Index := GetArrayLength(PreviousFiles);
  if not CopyFile(Destination, RollbackFile(Index), True) then begin
    RaiseException('The installer could not back up the previous application. Check permissions and free disk space.');
  end;
  SetArrayLength(PreviousFiles, Index + 1);
  PreviousFiles[Index] := Destination;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then InstallFinished := True;
end;

procedure DeinitializeSetup;
var
  Index: Integer;
  Failed: Boolean;
begin
  if InstallFinished then Exit;
  Failed := False;
  for Index := GetArrayLength(PreviousFiles) - 1 downto 0 do begin
    if not IsSafePath(PreviousFiles[Index]) or not CopyFile(RollbackFile(Index), PreviousFiles[Index], False) then begin
      Failed := True;
      Log('Failed to restore a previous application file.');
    end;
  end;
  if Failed then
    SuppressibleMsgBox('Setup could not restore every previous file. Run the last working installer to repair this installation.', mbError, MB_OK, IDOK);
end;

