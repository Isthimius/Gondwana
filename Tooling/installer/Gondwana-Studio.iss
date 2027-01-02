; Build-WindowsInstaller.ps1 supplies ToolingRoot, FrameworkRoot, AppVersion, FileVersion and OutputDir.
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
#ifdef GondwanaSign
; ISCC receives the command for this build only. Sign Setup and all its
; temporary copies and the uninstaller, leaving published binaries intact.
SignTool=GondwanaInstaller
SignedUninstaller=yes
#endif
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
; .NET 10 desktop baseline: Windows 10 version 1607 (build 14393).
MinVersion=10.0.14393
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
; Inno skips conditional files when calculating its component size labels.
; Runtime.iss reports the selected layout on the Ready page.
ShowComponentSizes=no
Compression=lzma2/ultra64
LZMAUseSeparateProcess=yes
SolidCompression=yes
MergeDuplicateFiles=yes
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

; Generated [Dirs] and [Files] keep every private destination while sharing
; the same Source for identical files, even across optional components.
#include AddBackslash(OutputDir) + "Gondwana-Studio.payload.iss"

[Files]
; Keep the previous inventory until component cleanup succeeds. The temporary
; copy is the fallback for the original 2.8.0 installer, which had no inventory.
; Only the names of the optional PDBs from release job 164139464127 are needed.
Source: "Gondwana-Studio-2.8.0.symbols"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "{#OutputDir}\Gondwana-Studio.private.files"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "{#OutputDir}\Gondwana-Studio.shared.files"; DestDir: "{tmp}"; Flags: deleteafterinstall; AfterInstall: RemoveDeselected
Source: "{#OutputDir}\Gondwana-Studio.private.files"; DestDir: "{app}"; DestName: "Gondwana-Studio.files"; Check: UsePrivateRuntime; Flags: ignoreversion
Source: "{#OutputDir}\Gondwana-Studio.shared.files"; DestDir: "{app}"; DestName: "Gondwana-Studio.files"; Check: UseSharedRuntime; Flags: ignoreversion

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

[InstallDelete]
; Component and task flags alone skip creation and leave previous shortcuts behind.
Type: files; Name: "{userdesktop}\Gondwana Studio.lnk"; Tasks: not desktopicon; Check: HadOption('Tasks', 'desktopicon')
Type: files; Name: "{group}\Gondwana Scene Viewer.lnk"; Components: not viewer; Check: HadOption('Components', 'viewer')
Type: files; Name: "{group}\Gondwana Assets.lnk"; Components: not editors; Check: HadOption('Components', 'editors')
Type: files; Name: "{group}\Gondwana Animations.lnk"; Components: not editors; Check: HadOption('Components', 'editors')
Type: files; Name: "{group}\Gondwana Audio.lnk"; Components: not editors; Check: HadOption('Components', 'editors')
Type: files; Name: "{group}\Gondwana Scenes.lnk"; Components: not editors; Check: HadOption('Components', 'editors')
Type: files; Name: "{group}\Gondwana Sprites.lnk"; Components: not editors; Check: HadOption('Components', 'editors')
Type: files; Name: "{group}\Gondwana Tilesheets.lnk"; Components: not editors; Check: HadOption('Components', 'editors')
Type: files; Name: "{group}\Gondwana Video.lnk"; Components: not editors; Check: HadOption('Components', 'editors')

[Registry]
; Mirror StudioEditorRegistry's built-ins. StudioSourceLauncher requires a typed
; source, even for an archive. Leave .zip, optional formats and user defaults alone.
#dim Extensions[6] {"gaf", "gts", "gani", "gsnd", "gscn", "gspr"}
#dim SourceTypes[6] {"Misc", "TilesheetDefinition", "AnimationDefinition", "AudioDefinition", "SceneDefinition", "SpriteDefinition"}
#define I
#sub RegisterFormat
Root: HKCU; Subkey: "Software\Classes\.{#Extensions[I]}\OpenWithProgids"; ValueName: "Gondwana.Studio.{#Extensions[I]}"; Flags: deletevalue; Tasks: not associations; Check: HadOption('Tasks', 'associations')
Root: HKCU; Subkey: "Software\Classes\Gondwana.Studio.{#Extensions[I]}"; Flags: deletekey; Tasks: not associations; Check: HadOption('Tasks', 'associations')
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.{#Extensions[I]}\shell\Gondwana.Studio"; Flags: deletekey; Tasks: not associations; Check: HadOption('Tasks', 'associations')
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

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Gondwana.Studio.Win64_is1';

#include "Runtime.iss"
#include "HardLinks.iss"

function HadOption(Kind, OptionName: String): Boolean;
var
  PreviousDir, Selected: String;
begin
  Result := RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: App Path', PreviousDir) and
    (CompareText(PreviousDir, ExpandConstant('{app}')) = 0) and
    RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: Selected ' + Kind, Selected) and
    (Pos(',' + OptionName + ',', ',' + Selected + ',') > 0);
end;

{ Only visit actual entries under a known host. Never use a path from a writable
  inventory as a delete target, follow a junction or recursively erase a folder. }
procedure RemoveHost(const RelativeDir: String; PreviousFiles, KeepFiles: TStringList);
var
  Dir, RelativeName: String;
  Entry: TFindRec;
begin
  Dir := ExpandConstant('{app}\') + RelativeDir;
  if not FindFirst(Dir, Entry) then
    Exit;
  try
    if (Entry.Attributes and FILE_ATTRIBUTE_REPARSE_POINT) <> 0 then
      Exit;
  finally
    FindClose(Entry);
  end;

  if FindFirst(Dir + '\*', Entry) then
  try
    repeat
      RelativeName := RelativeDir + '\' + Entry.Name;
      if (Entry.Name <> '.') and (Entry.Name <> '..') and
         ((Entry.Attributes and FILE_ATTRIBUTE_REPARSE_POINT) = 0) and
         (PreviousFiles.IndexOf(RelativeName) >= 0) then
      begin
        if (Entry.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
          RemoveHost(RelativeName, PreviousFiles, KeepFiles)
        else if ((KeepFiles = nil) or (KeepFiles.IndexOf(RelativeName) < 0)) and
                not DeleteFile(Dir + '\' + Entry.Name) then
          RaiseException('Unable to remove ' + RelativeName + '. Close the tools and run Setup again.');
      end;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
  if (KeepFiles = nil) or (KeepFiles.IndexOf(RelativeDir) < 0) then
    RemoveDir(Dir); { Only succeeds for empty directories. }
end;

procedure CleanHost(const Folder, Component: String; PreviousFiles, OldLayout, NewLayout: TStringList);
begin
  if not HadOption('Components', Component) then
    Exit;
  if not WizardIsComponentSelected(Component) then
    RemoveHost(Folder, PreviousFiles, nil)
  else if OldLayout <> nil then
    { Runtime changes only visit known published files. Never treat an
      arbitrary name in a writable inventory as an obsolete runtime file. }
    RemoveHost(Folder, OldLayout, NewLayout);
end;

procedure RemoveDeselected;
var
  PreviousFiles, LegacySymbols, OldLayout, NewLayout: TStringList;
  Inventory, PreviousVersion, OldMode, NewMode: String;
  I: Integer;
  LegacyStudio: Boolean;
begin
  { Releases before runtime selection always carried a private runtime. }
  OldMode := 'private';
  if GetPreviousData('GondwanaRuntime', '') = 'shared' then
    OldMode := 'shared';
  NewMode := RuntimeMode;

  PreviousFiles := TStringList.Create;
  OldLayout := nil;
  NewLayout := nil;
  try
    Inventory := ExpandConstant('{app}\Gondwana-Studio.files');
    if FileExists(Inventory) then
      PreviousFiles.LoadFromFile(Inventory)
    else
    begin
      PreviousFiles.LoadFromFile(ExpandConstant('{tmp}\Gondwana-Studio.') + OldMode + '.files');
      { New installs never own symbols, even if a user adds one with a legacy name. }
      if RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', PreviousVersion) and
         (PreviousVersion = '2.8.0') then
      begin
        LegacySymbols := TStringList.Create;
        try
          LegacySymbols.LoadFromFile(ExpandConstant('{tmp}\Gondwana-Studio-2.8.0.symbols'));
          PreviousFiles.AddStrings(LegacySymbols);
        finally
          LegacySymbols.Free;
        end;
      end;
    end;
    PreviousFiles.Sorted := True;
    if (OldMode <> NewMode) and HadOption('Components', 'studio') then
    begin
      OldLayout := TStringList.Create;
      NewLayout := TStringList.Create;
      OldLayout.LoadFromFile(ExpandConstant('{tmp}\Gondwana-Studio.') + OldMode + '.files');
      NewLayout.LoadFromFile(ExpandConstant('{tmp}\Gondwana-Studio.') + NewMode + '.files');
      { A later release can introduce a new private file whose name already
        exists as user data. Require prior ownership as well as a known path.
        Older inventories only recorded optional applications. }
      LegacyStudio := GetPreviousData('GondwanaRuntime', '') = '';
      for I := OldLayout.Count - 1 downto 0 do
        if not (LegacyStudio and (Pos('{#Studio}\', OldLayout[I]) = 1)) and
           (PreviousFiles.IndexOf(OldLayout[I]) < 0) then
          OldLayout.Delete(I);
      OldLayout.Sorted := True;
      NewLayout.Sorted := True;
    end;
    CleanHost('{#Studio}', 'studio', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Viewer}', 'viewer', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Assets}', 'editors', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Animations}', 'editors', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Audio}', 'editors', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Scenes}', 'editors', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Sprites}', 'editors', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Tilesheets}', 'editors', PreviousFiles, OldLayout, NewLayout);
    CleanHost('{#Video}', 'editors', PreviousFiles, OldLayout, NewLayout);
  finally
    if NewLayout <> nil then
      NewLayout.Free;
    if OldLayout <> nil then
      OldLayout.Free;
    PreviousFiles.Free;
  end;
end;
