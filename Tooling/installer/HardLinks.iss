{ Inno installs and tracks each path normally, including on repair. Replace a
  duplicate only after it has been installed, so a failed link leaves a real copy. }
var
  LibraryHash, LibraryPath: String;
  LinksInitialized, LinksDisabled: Boolean;
  LinkedBytes: Int64;

function CreateLibraryLink(NewName, ExistingName: String; SecurityAttributes: Cardinal): Integer;
  external 'CreateHardLinkW@kernel32.dll stdcall';
function ReplaceLibraryFile(FromName, ToName: String; Flags: Cardinal): Integer;
  external 'MoveFileExW@kernel32.dll stdcall';
function LinkPathAttributes(Name: String): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function IsLocalPayloadFile(Name: String): Boolean;
var
  Root: String;
  Attributes: Cardinal;
begin
  Result := False;
  Root := RemoveBackslashUnlessRoot(ExpandConstant('{app}'));
  while Name <> '' do
  begin
    Attributes := LinkPathAttributes(Name);
    { INVALID_FILE_ATTRIBUTES also has this bit set. }
    if (Attributes and FILE_ATTRIBUTE_REPARSE_POINT) <> 0 then
      Exit;
    if CompareText(Name, Root) = 0 then
    begin
      Result := True;
      Exit;
    end;
    if Length(Name) <= Length(Root) then
      Exit;
    Name := ExtractFileDir(Name);
  end;
end;

procedure LinkLibrary(ExpectedHash: String);
var
  Dest, TempLink: String;
  I: Integer;
  Size: Int64;
begin
  if not LinksInitialized then
  begin
    LinksInitialized := True;
    for I := 1 to ParamCount do
      if CompareText(ParamStr(I), '/NOLINKS') = 0 then
        LinksDisabled := True;
  end;
  if LinksDisabled then
    Exit;

  Dest := ExpandConstant(CurrentFilename);
  if not IsLocalPayloadFile(Dest) then
    Exit;
  { Entries for one digest are adjacent. The first one actually installed
    is the source, regardless of runtime choice or selected components. }
  if LibraryHash <> ExpectedHash then
  begin
    LibraryHash := ExpectedHash;
    LibraryPath := Dest;
    Exit;
  end;
  if not IsLocalPayloadFile(LibraryPath) then
    Exit;

  TempLink := Dest + '.gondwana-link-' + IntToStr(Random(1000000000));
  if CreateLibraryLink(TempLink, LibraryPath, 0) = 0 then
    Exit;
  try
    try
      { Verify the link target and the installed copy before replacing it.
        MOVEFILE_REPLACE_EXISTING commits the same-volume rename in one step. }
      if FileSize64(TempLink, Size) and
         (CompareText(GetSHA256OfFile(TempLink), ExpectedHash) = 0) and
         (CompareText(GetSHA256OfFile(Dest), ExpectedHash) = 0) and
         (ReplaceLibraryFile(TempLink, Dest, 1) <> 0) then
      begin
        TempLink := '';
        LinkedBytes := LinkedBytes + Size;
      end;
    except
      Log('Keeping independent copy of ' + Dest + ': ' + GetExceptionMessage);
    end;
  finally
    if TempLink <> '' then
      DeleteFile(TempLink);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  EstimateKB, SavedKB: Cardinal;
begin
  { Setup counted the logical size of every installed name. Adjust Installed
    Apps only for links that actually succeeded on this volume. }
  if (CurStep = ssPostInstall) and (LinkedBytes > 0) and
     RegQueryDWordValue(HKCU, UninstallKey, 'EstimatedSize', EstimateKB) then
  begin
    SavedKB := LinkedBytes div 1024;
    if EstimateKB > SavedKB then
      RegWriteDWordValue(HKCU, UninstallKey, 'EstimatedSize', EstimateKB - SavedKB);
  end;
end;
