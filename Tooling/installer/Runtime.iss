{ Included in [Code]. The published apphosts target win-x64, including on Arm64. }
var
  RuntimePage: TInputOptionWizardPage;
  RuntimeRequested: String;
  SharedAvailable: Boolean;

function AppHostRoot: String;
begin
  { .NET 7+ resolves frameworks within one root. Never combine installations or
    run a dotnet.exe selected by PATH. The x64 host uses the 32-bit registry view. }
  Result := GetEnv('DOTNET_ROOT_X64');
  if not DirExists(Result) then
    Result := GetEnv('DOTNET_ROOT');
  if not DirExists(Result) then
  begin
    if not RegQueryStringValue(HKLM32, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64',
      'InstallLocation', Result) then
    begin
      Result := ExpandConstant('{pf64}\dotnet');
      if ProcessorArchitecture = paArm64 then
        Result := Result + '\x64';
    end;
  end;
  Result := AddBackslash(Result);
end;

{ Read one little-endian DWORD without converting binary data to text. }
function ReadHeaderField(Handle: THandle; var Value: Cardinal; Count: Cardinal;
  var BytesRead: Cardinal; Overlapped: Cardinal): Integer;
  external 'ReadFile@kernel32.dll stdcall';

function ReadDWordAt(Stream: TFileStream; Offset: Integer): Cardinal;
var
  BytesRead, Value: Cardinal;
begin
  Stream.Position := Offset;
  Result := 0;
  if (ReadHeaderField(Stream.Handle, Value, 4, BytesRead, 0) <> 0) and (BytesRead = 4) then
    Result := Value;
end;

function IsX64Host(const FileName: String): Boolean;
var
  Stream: TFileStream;
  Offset: Cardinal;
begin
  Result := False;
  if not FileExists(FileName) then
    Exit;
  try
    Stream := TFileStream.Create(FileName, fmOpenRead or fmShareDenyNone);
    try
      { Inspect MS-DOS signature, PE offset, signature and IMAGE_FILE_MACHINE_AMD64.
        Do not execute a host selected through an environment variable. }
      if (ReadDWordAt(Stream, 0) and $FFFF) <> $5A4D then
        Exit;
      Offset := ReadDWordAt(Stream, $3C);
      if (Offset < 64) or (Offset > 65536) then
        Exit;
      Result := (ReadDWordAt(Stream, Offset) = $4550) and
        ((ReadDWordAt(Stream, Offset + 4) and $FFFF) = $8664);
    finally
      Stream.Free;
    end;
  except
    Log('Could not inspect ' + FileName);
  end;
end;

function FrameworkPatch(const Root, Framework, RequiredFile: String): Integer;
var
  Entry: TFindRec;
  Base, Folder: String;
  Patch: Integer;
begin
  Result := -1;
  Base := Root + 'shared\' + Framework + '\';
  if FindFirst(Base + '10.0.*', Entry) then
  try
    repeat
      Patch := StrToIntDef(Copy(Entry.Name, 6, Length(Entry.Name)), -1);
      Folder := Base + Entry.Name + '\';
      if (Patch > Result) and (Entry.Name = '10.0.' + IntToStr(Patch)) and
         FileExists(Folder + RequiredFile) and FileExists(Folder + Framework + '.deps.json') then
        Result := Patch;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

function HasDesktopRuntime: Boolean;
var
  Root: String;
  Desktop, Core: Integer;
begin
  Root := AppHostRoot;
  Result := False;
  if not IsX64Host(Root + 'dotnet.exe') then
  begin
    Log('No x64 dotnet.exe at ' + Root);
    Exit;
  end;
  Desktop := FrameworkPatch(Root, 'Microsoft.WindowsDesktop.App', 'System.Windows.Forms.dll');
  Core := FrameworkPatch(Root, 'Microsoft.NETCore.App', 'coreclr.dll');
  Result := (Desktop >= 0) and (Core >= Desktop) and
    FileExists(Root + 'host\fxr\10.0.' + IntToStr(Core) + '\hostfxr.dll');
  if not Result then
    Log('Missing .NET 10 desktop runtime or host files in ' + Root);
end;

function InitializeSetup: Boolean;
var
  Problem: String;
begin
  RuntimeRequested := Lowercase(ExpandConstant('{param:RUNTIME|}'));
  SharedAvailable := HasDesktopRuntime;
  Problem := '';
  if (RuntimeRequested = 'shared') and not SharedAvailable then
    Problem := 'Gondwana requires the x64 .NET 10 Desktop Runtime for shared mode.'
  else if (RuntimeRequested <> '') and (RuntimeRequested <> 'auto') and
          (RuntimeRequested <> 'shared') and (RuntimeRequested <> 'private') then
    Problem := 'Choose /RUNTIME=auto, /RUNTIME=shared or /RUNTIME=private.';
  Result := Problem = '';
  if not Result then
  begin
    Log(Problem);
    if not WizardSilent then
      MsgBox(Problem, mbError, MB_OK);
  end;
end;

procedure InitializeWizard;
var
  Details, Choice: String;
begin
  if SharedAvailable then
    Details := 'Using the installed runtime saves disk space. Keep it installed to run Studio and the selected tools.'
  else
    Details := 'Setup could not find a compatible x64 .NET 10 Desktop Runtime. A private copy lets Studio and the selected tools run offline.';
  RuntimePage := CreateInputOptionPage(wpSelectDir, '.NET runtime',
    'How should Gondwana run on this PC?', Details, True, False);
  RuntimePage.Add('Use the installed .NET 10 Desktop Runtime (x64)');
  RuntimePage.Add('Include a private .NET runtime (self-contained)');
  Choice := RuntimeRequested;
  if Choice = '' then
    Choice := GetPreviousData('GondwanaRuntime', 'auto');
  if SharedAvailable and (Choice <> 'private') then
    RuntimePage.SelectedValueIndex := 0
  else
    RuntimePage.SelectedValueIndex := 1;
  RuntimePage.CheckListBox.ItemEnabled[0] := SharedAvailable;
end;

function UseSharedRuntime: Boolean;
begin
  Result := (RuntimePage <> nil) and (RuntimePage.SelectedValueIndex = 0);
end;

function UsePrivateRuntime: Boolean;
begin
  Result := not UseSharedRuntime;
end;

function RuntimeMode: String;
begin
  if UseSharedRuntime then
    Result := 'shared'
  else
    Result := 'private';
end;

function SelectedBytes: Int64;
begin
  { Assume copies in case the target volume cannot create hard links. }
  if UseSharedRuntime then
  begin
    Result := {#shared_studio_bytes};
    if WizardIsComponentSelected('viewer') then
      Result := Result + {#shared_viewer_bytes};
    if WizardIsComponentSelected('editors') then
      Result := Result + {#shared_editors_bytes};
  end
  else
  begin
    Result := {#private_studio_bytes};
    if WizardIsComponentSelected('viewer') then
      Result := Result + {#private_viewer_bytes};
    if WizardIsComponentSelected('editors') then
      Result := Result + {#private_editors_bytes};
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectDir then
    WizardForm.DiskSpaceLabel.Caption := 'Review your selections and disk space before installing.'
  else if CurPageID = wpSelectComponents then
    WizardForm.ComponentsDiskSpaceLabel.Visible := False
  else if CurPageID = wpReady then
  begin
    WizardForm.ReadyMemo.Lines.Add('');
    if UseSharedRuntime then
      WizardForm.ReadyMemo.Lines.Add('Use the installed x64 .NET 10 Desktop Runtime')
    else
      WizardForm.ReadyMemo.Lines.Add('Include the private .NET runtime');
    WizardForm.ReadyMemo.Lines.Add('Up to ' + IntToStr((SelectedBytes + 999999) div 1000000) +
      ' MB for selected files. Hard links can reduce disk usage.');
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  FreeBytes, TotalBytes: Int64;
begin
  Result := True;
  if (CurPageID = wpReady) and not WizardSilent and
     GetSpaceOnDisk64(AddBackslash(ExtractFileDrive(WizardDirValue)), FreeBytes, TotalBytes) and
     (FreeBytes < SelectedBytes) then
    Result := MsgBox('Space may be insufficient if Setup needs to copy each library. Continue?',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if UseSharedRuntime and not HasDesktopRuntime then
    Result := 'The x64 .NET 10 Desktop Runtime is no longer available. Choose the private runtime or install the Desktop Runtime.';
  Log('Gondwana runtime: ' + RuntimeMode);
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(PreviousDataKey, 'GondwanaRuntime', RuntimeMode);
end;
