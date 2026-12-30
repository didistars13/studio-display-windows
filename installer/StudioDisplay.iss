; The installer: one file to run, no administrator needed. Built by the workflow in
; .github\workflows\build.yml with Inno Setup 6:   iscc /DVersion=1.0.0 installer\StudioDisplay.iss
; It expects the built app in ..\dist\app (source\build.ps1 -OutputDir dist\app).

#ifndef Version
  #define Version "0.0.0"
#endif

[Setup]
AppId={{6F0B8E52-5B0A-4C6E-9B9E-2C1E5D7A4A31}
AppName=Studio Display
AppVersion={#Version}
AppPublisher=Denys Krytskyi
AppPublisherURL=https://github.com/didistars13/studio-display-windows
AppSupportURL=https://github.com/didistars13/studio-display-windows/issues
DefaultDirName={localappdata}\Programs\StudioDisplay
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=StudioDisplaySetup
SetupIconFile=..\source\StudioDisplay.ico
UninstallDisplayIcon={app}\app\StudioDisplay.ico
UninstallDisplayName=Studio Display
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\LICENSE
CloseApplications=no

[Tasks]
Name: "camera"; Description: "Set up the camera that follows you and the background blur now (needs Python 3.10 to 3.13; fetches about 350 MB)"; Flags: unchecked
Name: "streamdeck"; Description: "Add the Studio Display actions to my Stream Deck (restarts the Stream Deck program)"; Flags: unchecked; Check: HasStreamDeck

[Files]
Source: "..\dist\app\*"; DestDir: "{app}\app"; Flags: ignoreversion recursesubdirs
Source: "..\camera\*.py"; DestDir: "{app}\camera"; Flags: ignoreversion
Source: "..\camera\*.onnx"; DestDir: "{app}\camera"; Flags: ignoreversion
Source: "..\camera\setup.ps1"; DestDir: "{app}\camera"; Flags: ignoreversion
Source: "..\camera\requirements.txt"; DestDir: "{app}\camera"; Flags: ignoreversion
Source: "..\streamdeck\*"; DestDir: "{app}\streamdeck"; Flags: ignoreversion recursesubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY.md"; DestDir: "{app}"; Flags: ignoreversion

[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy RemoteSigned -File ""{app}\camera\setup.ps1"""; StatusMsg: "Setting up the camera part (this fetches about 350 MB)..."; Tasks: camera; Flags: waituntilterminated
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy RemoteSigned -File ""{app}\streamdeck\install.ps1"""; StatusMsg: "Adding the actions to the Stream Deck..."; Tasks: streamdeck; Flags: runhidden waituntilterminated
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File ""{app}\app\StudioDisplay.ps1"""; Description: "Start Studio Display"; Flags: postinstall nowait runhidden

[UninstallRun]
; The app takes its own start-with-Windows task away, gives the lid back to Windows and ends.
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy RemoteSigned -File ""{app}\app\StudioDisplay.ps1"" autostart off"; Flags: runhidden waituntilterminated; RunOnceId: "autostart"
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy RemoteSigned -File ""{app}\app\StudioDisplay.ps1"" door off"; Flags: runhidden waituntilterminated; RunOnceId: "door"
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy RemoteSigned -File ""{app}\app\StudioDisplay.ps1"" quit"; Flags: runhidden waituntilterminated; RunOnceId: "quit"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\camera\venv"
Type: filesandordirs; Name: "{app}\camera\__pycache__"
Type: files; Name: "{app}\camera\*.onnx"
Type: files; Name: "{app}\camera\*.log"
Type: files; Name: "{app}\camera\*.json"
Type: files; Name: "{app}\app\*.log"
Type: files; Name: "{userprograms}\Studio Display.lnk"

[Code]
function HasStreamDeck: Boolean;
begin
  Result := DirExists(ExpandConstant('{userappdata}\Elgato\StreamDeck'));
end;

// Putting a new version over a running one: ask the running app to end first, and give it a moment.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\app\StudioDisplay.ps1')) then
  begin
    Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{app}\app\StudioDisplay.ps1') + '" quit',
      '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(2500);
  end;
end;
