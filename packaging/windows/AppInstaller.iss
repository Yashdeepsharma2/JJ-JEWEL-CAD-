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
#define ProductVersion "0.1.0"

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
VersionInfoVersion=0.1.0.0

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
