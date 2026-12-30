#ifndef AppVersion
  #error AppVersion must be provided by the installer build workflow.
#endif

[Setup]
AppId={{B0C7B3C6-D924-4E60-9F67-F78D20C58CF0}
AppName=MorWalPiz VideoImporter
AppVersion={#AppVersion}
AppVerName=MorWalPiz VideoImporter {#AppVersion}
AppPublisher=MorWalPiz
DefaultDirName={localappdata}\Programs\MorWalPiz.VideoImporter
DefaultGroupName=MorWalPiz VideoImporter
UninstallDisplayName=MorWalPiz VideoImporter
UninstallDisplayIcon={app}\MorWalPiz.VideoImporter.exe
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
CloseApplications=yes
RestartApplications=no
OutputBaseFilename=VideoImporter-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
VersionInfoVersion={#AppVersion}.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Code]
function NextVersionPart(var Version: String): Integer;
var
  SeparatorPosition: Integer;
begin
  SeparatorPosition := Pos('.', Version);
  if SeparatorPosition = 0 then
  begin
    Result := StrToIntDef(Version, 0);
    Version := '';
  end
  else
  begin
    Result := StrToIntDef(Copy(Version, 1, SeparatorPosition - 1), 0);
    Delete(Version, 1, SeparatorPosition);
  end;
end;

function CompareVersions(Version1, Version2: String): Integer;
var
  Index: Integer;
  Part1, Part2: Integer;
begin
  for Index := 1 to 4 do
  begin
    Part1 := NextVersionPart(Version1);
    Part2 := NextVersionPart(Version2);
    if Part1 < Part2 then
    begin
      Result := -1;
      Exit;
    end;
    if Part1 > Part2 then
    begin
      Result := 1;
      Exit;
    end;
  end;
  Result := 0;
end;

function InitializeSetup(): Boolean;
var
  InstalledVersion: String;
begin
  Result := True;
  if RegQueryStringValue(
       HKEY_CURRENT_USER,
       'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B0C7B3C6-D924-4E60-9F67-F78D20C58CF0}_is1',
       'DisplayVersion',
       InstalledVersion) and
     (CompareVersions(InstalledVersion, '{#AppVersion}') > 0) then
  begin
    MsgBox(
      'A newer version is already installed. This installer cannot downgrade it.',
      mbError,
      MB_OK);
    Result := False;
  end;
end;

[Files]
Source: "..\..\artifacts\VideoImporter\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\MorWalPiz VideoImporter"; Filename: "{app}\MorWalPiz.VideoImporter.exe"

[Run]
Filename: "{app}\MorWalPiz.VideoImporter.exe"; Description: "Launch MorWalPiz VideoImporter"; Flags: postinstall nowait skipifsilent
