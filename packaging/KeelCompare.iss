#ifndef ReleaseVersion
  #error Supply ReleaseVersion using Build-Release.ps1.
#endif
#ifndef PublishDir
  #error Supply PublishDir pointing to a self-contained win-x64 publish.
#endif

[Setup]
AppId={{354D399E-0B44-46A3-90B4-B90C05A25F3F}
AppName=KeelCompare
AppVersion={#ReleaseVersion}
AppPublisher=KeelMatrix
DefaultDirName={localappdata}\Programs\KeelMatrix\KeelCompare
DefaultGroupName=KeelCompare
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\assets\branding\keelcompare.ico
UninstallDisplayIcon={app}\KeelCompare.exe
OutputBaseFilename=KeelCompare-{#ReleaseVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\KeelCompare"; Filename: "{app}\KeelCompare.exe"; WorkingDir: "{app}"
