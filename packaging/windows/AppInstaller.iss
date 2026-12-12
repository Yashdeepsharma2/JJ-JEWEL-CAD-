; Two independent per-user Windows x64 setup EXEs. No Rhino binaries or credentials.
#ifndef AppKey
  #error AppKey must be Customer or Owner
#endif
#ifndef PublishDir
  #error PublishDir must name a successful dotnet publish output
#endif
#if AppKey == "Customer"
  #define ProductName "JJ-JEWEL-CAD"
  #define ProductId "D916BE02-1350-4B50-A702-9B348777C292"
#elif AppKey == "Owner"
  #define ProductName "JJ-JEWEL-OWNER"
  #define ProductId "907823E9-BC81-43B7-B590-78A249BA5B2F"
#else
  #error Unsupported AppKey
#endif
#ifndef ProductVersion
  #error ProductVersion must be supplied by Build-Installers.ps1 from Directory.Build.props
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#ProductVersion}
AppVerName={#ProductName} {#ProductVersion} development
AppPublisher=JJ-JEWEL
DefaultDirName={localappdata}\Programs\{#ProductName}
DefaultGroupName={#ProductName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename={#ProductName}-Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#ProductName}.exe
UninstallDisplayName={#ProductName}
LicenseFile={#PublishDir}\LICENSE
CloseApplications=yes
RestartApplications=no
DisableProgramGroupPage=yes
SetupLogging=yes
SetupIconFile=icons\{#AppKey}.ico
VersionInfoVersion={#ProductVersion}.0

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "appsettings*.json,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
; Preserve user/deployment configuration during upgrades and uninstall. Never ship development settings.
Source: "{#PublishDir}\appsettings.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\{#ProductName}.exe"; WorkingDir: "{app}"
Name: "{group}\Uninstall {#ProductName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\{#ProductName}.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Code]
function NextVersionPart(var Value: String): Integer;
var
  Separator: Integer;
  Part: String;
begin
  Separator := Pos('.', Value);
  if Separator = 0 then begin
    Part := Value;
    Value := '';
  end else begin
    Part := Copy(Value, 1, Separator - 1);
    Delete(Value, 1, Separator);
  end;
  Result := StrToIntDef(Part, -1);
end;

function IsComparableVersion(Value: String): Boolean;
var
  Index, Digits, Dots: Integer;
begin
  Result := False;
  Digits := 0;
  Dots := 0;
  for Index := 1 to Length(Value) do begin
    if Value[Index] = '.' then begin
      if (Digits < 1) or (Digits > 4) then Exit;
      Dots := Dots + 1;
      Digits := 0;
    end else begin
      if (Value[Index] < '0') or (Value[Index] > '9') then Exit;
      Digits := Digits + 1;
    end;
  end;
  Result := (Dots = 2) and (Digits >= 1) and (Digits <= 4);
end;

function InitializeSetup(): Boolean;
var
  Installed, Incoming: String;
  OldPart, NewPart, Index: Integer;
begin
  Result := True;
  if not RegQueryStringValue(HKCU,
      'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#ProductId}_is1',
      'DisplayVersion', Installed) then Exit;
  Incoming := '{#ProductVersion}';
  if not IsComparableVersion(Installed) or not IsComparableVersion(Incoming) then
    Result := False;
  if Result then for Index := 1 to 3 do begin
    OldPart := NextVersionPart(Installed);
    NewPart := NextVersionPart(Incoming);
    if (OldPart < 0) or (NewPart < 0) then begin
      Result := False;
      Break;
    end;
    if NewPart > OldPart then Exit;
    if NewPart < OldPart then begin
      Result := False;
      Break;
    end;
  end;
  if not Result then
    SuppressibleMsgBox('An installed version is newer or cannot be safely compared. Downgrade is blocked. Back up your projects/settings and follow the documented rollback procedure; do not overwrite a newer installation.', mbError, MB_OK, IDOK);
end;
