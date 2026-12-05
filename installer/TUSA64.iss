; Inno Setup 6 script for TUSA64.
; Build first:  dotnet publish src/Tusa64.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
; Then:         iscc installer\TUSA64.iss            (optionally /DAppVersion=0.1.0)

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#define AppName "TUSA64"
#define AppFullName "TUSA64 - The Ultimate Speedrunning Application 64"
#define PublishDir "..\publish"

[Setup]
AppId={{6E7B0C52-3D7A-4F4B-9B0E-54A5A6C64A64}
AppName={#AppFullName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Per-user install: no administrator rights needed, nothing written outside the user profile.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=TUSA64-Setup-{#AppVersion}
SetupIconFile=..\src\Tusa64.App\Assets\tusa64.ico
UninstallDisplayIcon={app}\TUSA64.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\TUSA64.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\Data\*"; DestDir: "{app}\Data"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\*.md"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "..\docs\examples\*"; DestDir: "{app}\docs\examples"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\TUSA64.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\TUSA64.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\TUSA64.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; In-app updates run this setup with /SILENT /RELAUNCH: start TUSA64 again when done.
Filename: "{app}\TUSA64.exe"; Flags: nowait; Check: RelaunchAfterUpdate

; User data (%AppData%\TUSA64: profiles, backups, logs) is intentionally NOT removed on uninstall.

[Code]
function RelaunchAfterUpdate: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/RELAUNCH') = 0 then
      Result := True;
end;
