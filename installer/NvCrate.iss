#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#ifndef MyNumericVersion
  #define MyNumericVersion "1.0.0"
#endif

#ifndef MyArch
  #define MyArch "win-x64"
#endif

#ifndef MySourceDir
  #define MySourceDir "..\publish\win-x64"
#endif

#ifndef MyOutputDir
  #define MyOutputDir "..\release-artifacts"
#endif

#ifndef MyOutputBaseFilename
  #define MyOutputBaseFilename "NvCrate-1.0.0-win-x64-setup"
#endif

[Setup]
AppId={{C4E91A62-7B38-4F1D-A52C-9E6D3B84F107}
AppName=NvCrate
AppVersion={#MyAppVersion}
AppVerName=NvCrate {#MyAppVersion}
AppPublisher=Syxhen
AppPublisherURL=https://github.com/Syxhen/NvCrate
AppSupportURL=https://github.com/Syxhen/NvCrate/issues
AppUpdatesURL=https://github.com/Syxhen/NvCrate/releases
VersionInfoVersion={#MyNumericVersion}.0
DefaultDirName={autopf}\NvCrate
DefaultGroupName=NvCrate
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
MinVersion=10.0.19041
#if MyArch == "win-arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
LicenseFile=..\LICENSE
SetupIconFile=..\src\NvCrate.App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\NvCrate.exe
UninstallDisplayName=NvCrate
OutputDir={#MyOutputDir}
OutputBaseFilename={#MyOutputBaseFilename}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#MySourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\NvCrate"; Filename: "{app}\NvCrate.exe"
Name: "{autodesktop}\NvCrate"; Filename: "{app}\NvCrate.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\NvCrate.exe"; Description: "{cm:LaunchProgram,NvCrate}"; Flags: nowait postinstall skipifsilent

