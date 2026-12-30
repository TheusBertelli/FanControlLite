#define Version "1.0.0"
[Setup]
AppId={{09A07DFB-5167-4DAA-960C-B1123919A2C2}
AppName=Fan Control Lite
AppVersion={#Version}
VersionInfoVersion={#Version}.0
DefaultDirName={autopf}\FanControlLite
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\out
OutputBaseFilename=FanControlLite-Setup-win-x64
SetupIconFile=..\assets\FanControlLite.ico
UninstallDisplayIcon={app}\FanControlLite.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Files]
Source: "..\out\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Fan Control Lite"; Filename: "{app}\FanControlLite.exe"

[Run]
Filename: "{app}\FanControlLite.exe"; Parameters: "--show"; Description: "Abrir Fan Control Lite"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
Filename: "{app}\FanControlLite.exe"; Parameters: "--remove-startup"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveLogon"
