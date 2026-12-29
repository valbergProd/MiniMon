; MiniMon's installer, made with Inno Setup 6 (https://jrsoftware.org/isinfo.php): run tools\build-installer.ps1.
;
; It installs for the user who runs it, in %LOCALAPPDATA%\Programs\MiniMon, without administrator rights,
; so MiniMon can update itself there. What needs them asks on its own (a UAC prompt each):
; - the .NET Desktop Runtime, if this PC doesn't have the version below or a newer one: downloaded from Microsoft;
; - PawnIO, the driver for CPU and RAM temperatures, if chosen and not installed: downloaded from its
;   official release (https://pawnio.eu), and installed by its own setup;
; - running MiniMon as administrator without a UAC prompt, if chosen: tools\admin-shortcut.ps1.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Source
  #define Source "..\publish"
#endif
; The .NET it gets: the newest with long-term support. MiniMon.exe itself starts on older ones too (see MiniMon.csproj).
#define DotNet 10

[Setup]
AppId={{6E0C2C1B-5B7E-4D4B-9C3A-6C1D2F3A9B10}
AppName=MiniMon
AppVersion={#AppVersion}
AppVerName=MiniMon {#AppVersion}
AppPublisher=valbergProd
AppPublisherURL=https://github.com/valbergProd/MiniMon
AppSupportURL=https://github.com/valbergProd/MiniMon/issues
AppUpdatesURL=https://github.com/valbergProd/MiniMon/releases
VersionInfoVersion={#AppVersion}
VersionInfoProductName=MiniMon
DefaultDirName={autopf}\MiniMon
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
SetupIconFile=..\src\MiniMon\MiniMon.ico
UninstallDisplayIcon={app}\MiniMon.exe
UninstallDisplayName=MiniMon
WizardStyle=modern
OutputDir=..\installer-out
OutputBaseFilename=MiniMonSetup
Compression=lzma2/max
SolidCompression=yes
; MiniMon is closed by its own --exit (see PrepareToInstall), also when it runs as administrator.
CloseApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Start MiniMon when Windows starts"
Name: "pawnio"; Description: "Install PawnIO, the driver for CPU and RAM temperatures (downloaded from its official release)"; Check: PawnIoMissing
; Not checked from the start: MiniMon is in a folder its user can write to, so whatever takes MiniMon.exe's place
; there is started as administrator by that task, and nobody is asked. Who chose it before keeps it: Setup
; remembers the choices of the last time.
Name: "admin"; Description: "Run MiniMon as administrator without a UAC prompt, for CPU and RAM temperatures and FPS at every start. Less safe: any program you run could then get administrator rights through MiniMon, without Windows asking. Without this, choose ""Show the CPU temperature"" in MiniMon's menu, and Windows asks."; Flags: unchecked

[Files]
Source: "{#Source}\MiniMon.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\tools\admin-shortcut.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\MiniMon"; Filename: "{app}\MiniMon.exe"; Comment: "GPU, CPU and RAM at a glance"
Name: "{autodesktop}\MiniMon"; Filename: "{app}\MiniMon.exe"; Tasks: desktopicon

[Registry]
; Started as usual, MiniMon hands over to the administrator task by itself, if there is one.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MiniMon"; ValueData: """{app}\MiniMon.exe"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\MiniMon.exe"; Description: "Start MiniMon"; Flags: nowait postinstall skipifsilent

[UninstallRun]
#ifndef TEST
Filename: "{app}\MiniMon.exe"; Parameters: "--exit"; Flags: runhidden waituntilterminated; RunOnceId: "CloseMiniMon"
; The closed-off place Windows has for the program that opens pictures from the internet.
Filename: "{app}\MiniMon.exe"; Parameters: "--forget"; Flags: runhidden waituntilterminated; RunOnceId: "ForgetPictureHelper"
#endif
; The administrator task, only if it's this MiniMon's (a UAC prompt then).
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\admin-shortcut.ps1"" -Remove -OnlyThisExe -Exe ""{app}\MiniMon.exe"""; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAdminTask"

[UninstallDelete]
; Left by an update, if MiniMon couldn't remove them.
Type: files; Name: "{app}\MiniMon.exe.old"
Type: files; Name: "{app}\MiniMon.update.exe"
#ifndef TEST
; The pictures of the hardware it has found.
Type: filesandordirs; Name: "{localappdata}\MiniMon\Pictures"
Type: dirifempty; Name: "{localappdata}\MiniMon"
#endif

[Code]
const
  DotNetUrl = 'https://aka.ms/dotnet/{#DotNet}.0/windowsdesktop-runtime-win-x64.exe';
  DotNetFile = 'windowsdesktop-runtime-{#DotNet}-win-x64.exe';
  PawnIoUrl = 'https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe';
  PawnIoFile = 'PawnIO_setup.exe';

var
  Downloads: TDownloadWizardPage;

{ PawnIO, as LibreHardwareMonitor finds it: its uninstall entry, version 2 or later. }
function PawnIoMissing: Boolean;
var
  Version: String;
begin
  Result := True;
  if RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO', 'DisplayVersion', Version) then
    Result := StrToIntDef(Copy(Version, 1, Pos('.', Version + '.') - 1), 0) < 2;
end;

{ Whether a folder of .NET Desktop Runtimes has this version or a newer one. A preview doesn't count, and neither
  does a folder without its deps.json: .NET doesn't see that one either. }
function HasDotNet(const Folder: String; Oldest: Integer): Boolean;
var
  Found: TFindRec;
begin
  Result := False;
  if FindFirst(Folder + '\*', Found) then
  try
    repeat
      Result := (Found.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and (Pos('-', Found.Name) = 0) and
        (StrToIntDef(Copy(Found.Name, 1, Pos('.', Found.Name + '.') - 1), 0) >= Oldest) and
        FileExists(Folder + '\' + Found.Name + '\Microsoft.WindowsDesktop.App.deps.json');
    until Result or not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

{ The .NET Desktop Runtime, which MiniMon.exe runs on. }
function DotNetMissing: Boolean;
begin
  Result := not HasDotNet(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App'), {#DotNet});
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard;
begin
  Downloads := CreateDownloadPage('Downloading', 'What MiniMon needs is being downloaded.', @OnDownloadProgress);
end;

{ Before installing: the .NET runtime and PawnIO are downloaded, if they're needed. }
function NextButtonClick(CurPageID: Integer): Boolean;
var
  Needed: Boolean;
begin
  Result := True;
  if CurPageID <> wpReady then
    Exit;
  Downloads.Clear;
  Needed := False;
  if DotNetMissing then
  begin
    Downloads.Add(DotNetUrl, DotNetFile, '');
    Needed := True;
  end;
  if WizardIsTaskSelected('pawnio') then
  begin
    Downloads.Add(PawnIoUrl, PawnIoFile, '');
    Needed := True;
  end;
  if not Needed then
    Exit;
  Downloads.Show;
  try
    try
      Downloads.Download;
    except
      if not Downloads.AbortedByUser then
        Result := SuppressibleMsgBox('Not everything could be downloaded: ' + GetExceptionMessage + #13#10#13#10 +
          'Install MiniMon anyway?', mbConfirmation, MB_YESNO, IDYES) = IDYES
      else
        Result := False;
    end;
  finally
    Downloads.Hide;
  end;
end;

{ A MiniMon that runs is asked to close (one from 1.7 on does); its window is seen also when it runs as administrator. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code, I: Integer;
begin
  Result := '';
#ifndef TEST
  if FindWindowByWindowName('MiniMon') = 0 then
    Exit;
  ExtractTemporaryFile('MiniMon.exe');
  Exec(ExpandConstant('{tmp}\MiniMon.exe'), '--exit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 40 do
  begin
    if FindWindowByWindowName('MiniMon') = 0 then
      Exit;
    Sleep(250);
  end;
  Result := 'MiniMon is running. Close it (right-click it and choose Exit), then click Back and Next.';
#endif
end;

procedure Status(const Text: String);
begin
  WizardForm.StatusLabel.Caption := Text;
  WizardForm.Refresh;
end;

{ After the files: what was downloaded is installed (each asks for administrator rights), and the administrator task. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
  Downloaded: String;
begin
  if CurStep <> ssPostInstall then
    Exit;
  Downloaded := ExpandConstant('{tmp}\' + DotNetFile);
  if FileExists(Downloaded) then
  begin
    Status('Installing the .NET {#DotNet} Desktop Runtime...');
    if not ShellExec('', Downloaded, '/install /quiet /norestart', '', SW_SHOW, ewWaitUntilTerminated, Code) or
       ((Code <> 0) and (Code <> 3010) and (Code <> 1638)) then
      SuppressibleMsgBox('The .NET {#DotNet} Desktop Runtime wasn''t installed (' + IntToStr(Code) + '). ' +
        'MiniMon uses an older .NET if this PC has one. Otherwise Windows asks for .NET when MiniMon starts.', mbError, MB_OK, IDOK);
  end;
  Downloaded := ExpandConstant('{tmp}\' + PawnIoFile);
  if FileExists(Downloaded) then
  begin
    Status('Installing PawnIO...');
    if not ShellExec('', Downloaded, '-install', '', SW_SHOW, ewWaitUntilTerminated, Code) then
      SuppressibleMsgBox('PawnIO wasn''t installed: ' + SysErrorMessage(Code), mbError, MB_OK, IDOK);
  end;
  if WizardIsTaskSelected('admin') then
  begin
    Status('Letting MiniMon run as administrator...');
    Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\admin-shortcut.ps1') +
      '" -NoShortcut -Exe "' + ExpandConstant('{app}\MiniMon.exe') + '"', '', SW_HIDE, ewWaitUntilTerminated, Code);
    if Code <> 0 then
      SuppressibleMsgBox('MiniMon wasn''t set up to run as administrator. You can do it later: run ' +
        'admin-shortcut.ps1 in its folder.', mbError, MB_OK, IDOK);
  end;
end;
