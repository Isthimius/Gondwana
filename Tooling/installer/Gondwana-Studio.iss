; Build-WindowsInstaller.ps1 supplies ToolingRoot, AppVersion, FileVersion and OutputDir.
; The validated Tooling directory is shared with the portable release.
#define Studio "Gondwana.Tooling.Studio.WinForms"
#define Viewer "Gondwana.Tooling.Studio.SceneViewer.WinForms"
#define Assets "Gondwana.Tooling.Studio.Assets.WinForms"
#define Animations "Gondwana.Tooling.Studio.Animations.WinForms"
#define Audio "Gondwana.Tooling.Studio.Audio.WinForms"
#define Scenes "Gondwana.Tooling.Studio.Scenes.WinForms"
#define Sprites "Gondwana.Tooling.Studio.Sprites.WinForms"
#define Tilesheets "Gondwana.Tooling.Studio.Tilesheets.WinForms"
#define Video "Gondwana.Tooling.Studio.Plugin.Video"

[Setup]
; Keep this identity and install mode stable across all releases.
AppId=Gondwana.Studio.Win64
AppName=Gondwana Studio
AppVersion={#AppVersion}
AppPublisher=Hidden Worlds Games
AppPublisherURL=https://isthimius.github.io/Gondwana/
AppSupportURL=https://github.com/Isthimius/Gondwana/issues
AppUpdatesURL=https://github.com/Isthimius/Gondwana/releases
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoTextVersion={#AppVersion}
VersionInfoProductTextVersion={#AppVersion}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
; Plugin Manager needs a writable area beside the Studio executable.
DefaultDirName={localappdata}\Programs\Gondwana
DefaultGroupName=Gondwana
UsePreviousAppDir=yes
UsePreviousSetupType=yes
UsePreviousTasks=yes
UninstallDisplayIcon={app}\{#Studio}\{#Studio}.exe
ChangesAssociations=yes
SetupIconFile=..\..\assets\gondwana-logo.ico
WizardStyle=modern
Compression=lzma2/normal
LZMANumBlockThreads=2
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=Gondwana-Studio-Setup

[Types]
Name: "standard"; Description: "Standard (Studio and Scene Viewer)"
Name: "full"; Description: "Full (Studio, Scene Viewer and all standalone editors)"
Name: "custom"; Description: "Custom installation"; Flags: iscustom

[Components]
Name: "studio"; Description: "Gondwana Studio, bundled CLI and official plugins"; Types: standard full custom; Flags: fixed
Name: "viewer"; Description: "Scene Viewer (for View Scene in Studio and the Scenes editor)"; Types: standard full
Name: "editors"; Description: "Standalone editors, including Video"; Types: full

[Tasks]
Name: "associations"; Description: "Add Open with Gondwana Studio for GAF, GTS, GANI, GSND, GSCN and GSPR files"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut for Gondwana Studio"; Flags: unchecked

[Files]
; Keep each self-contained host intact, including notices, native libraries and CLI.
; Update private runtime files together. Never clear the user's plugins or workspace.
Source: "{#ToolingRoot}\{#Studio}\*"; DestDir: "{app}\{#Studio}"; Components: studio; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Viewer}\*"; DestDir: "{app}\{#Viewer}"; Components: viewer; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Assets}\*"; DestDir: "{app}\{#Assets}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Animations}\*"; DestDir: "{app}\{#Animations}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Audio}\*"; DestDir: "{app}\{#Audio}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Scenes}\*"; DestDir: "{app}\{#Scenes}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Sprites}\*"; DestDir: "{app}\{#Sprites}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Tilesheets}\*"; DestDir: "{app}\{#Tilesheets}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ToolingRoot}\{#Video}\*"; DestDir: "{app}\{#Video}"; Components: editors; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Gondwana Studio"; Filename: "{app}\{#Studio}\{#Studio}.exe"
Name: "{userdesktop}\Gondwana Studio"; Filename: "{app}\{#Studio}\{#Studio}.exe"; Tasks: desktopicon
Name: "{group}\Gondwana Scene Viewer"; Filename: "{app}\{#Viewer}\{#Viewer}.exe"; Components: viewer
Name: "{group}\Gondwana Assets"; Filename: "{app}\{#Assets}\{#Assets}.exe"; Components: editors
Name: "{group}\Gondwana Animations"; Filename: "{app}\{#Animations}\{#Animations}.exe"; Components: editors
Name: "{group}\Gondwana Audio"; Filename: "{app}\{#Audio}\{#Audio}.exe"; Components: editors
Name: "{group}\Gondwana Scenes"; Filename: "{app}\{#Scenes}\{#Scenes}.exe"; Components: editors
Name: "{group}\Gondwana Sprites"; Filename: "{app}\{#Sprites}\{#Sprites}.exe"; Components: editors
Name: "{group}\Gondwana Tilesheets"; Filename: "{app}\{#Tilesheets}\{#Tilesheets}.exe"; Components: editors
Name: "{group}\Gondwana Video"; Filename: "{app}\{#Video}\{#Video}.exe"; Components: editors

[Registry]
; Mirror StudioEditorRegistry's built-ins. StudioSourceLauncher requires a typed
; source, even for an archive. Leave .zip, optional formats and user defaults alone.
#dim Extensions[6] {"gaf", "gts", "gani", "gsnd", "gscn", "gspr"}
#dim SourceTypes[6] {"Misc", "TilesheetDefinition", "AnimationDefinition", "AudioDefinition", "SceneDefinition", "SpriteDefinition"}
#define I
#sub RegisterFormat
Root: HKCU; Subkey: "Software\Classes\.{#Extensions[I]}\OpenWithProgids"; ValueType: string; ValueName: "Gondwana.Studio.{#Extensions[I]}"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associations
Root: HKCU; Subkey: "Software\Classes\Gondwana.Studio.{#Extensions[I]}"; ValueType: string; ValueData: "Gondwana Studio .{#Extensions[I]} file"; Flags: uninsdeletekey; Tasks: associations
Root: HKCU; Subkey: "Software\Classes\Gondwana.Studio.{#Extensions[I]}\DefaultIcon"; ValueType: string; ValueData: """{app}\{#Studio}\{#Studio}.exe"",0"; Tasks: associations
Root: HKCU; Subkey: "Software\Classes\Gondwana.Studio.{#Extensions[I]}\shell\open\command"; ValueType: string; ValueData: """{app}\{#Studio}\{#Studio}.exe"" --source ""%1"" --source-type {#SourceTypes[I]}"; Tasks: associations
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.{#Extensions[I]}\shell\Gondwana.Studio"; ValueType: string; ValueData: "Open with Gondwana Studio"; Flags: uninsdeletekey; Tasks: associations
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.{#Extensions[I]}\shell\Gondwana.Studio\command"; ValueType: string; ValueData: """{app}\{#Studio}\{#Studio}.exe"" --source ""%1"" --source-type {#SourceTypes[I]}"; Tasks: associations
#endsub
#for {I = 0; I < DimOf(Extensions); I++} RegisterFormat

[Run]
Filename: "{app}\{#Studio}\{#Studio}.exe"; Description: "Launch Gondwana Studio"; Flags: postinstall nowait skipifsilent
