#ifndef AppVersion
    #error AppVersion is required
#endif
#ifndef PublishDir
    #error PublishDir is required
#endif
#ifndef OutputDir
    #error OutputDir is required
#endif

[Setup]
AppId={{D85BD5F8-431D-4C96-80AF-9BD05E87A6D9}
AppName=Cluster JAM
AppVersion={#AppVersion}
AppPublisher=Cluster JAM
VersionInfoVersion={#FileVersion}
DefaultDirName={localappdata}\Programs\ClusterJAM
DefaultGroupName=Cluster JAM
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
OutputDir={#OutputDir}
OutputBaseFilename=ClusterJAM-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\ClusterJAM.Desktop.App.exe
CloseApplications=yes
RestartApplications=no
SetupMutex=ClusterJAMDesktopSetup

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear acceso directo en el escritorio"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Cluster JAM"; Filename: "{app}\ClusterJAM.Desktop.App.exe"
Name: "{autodesktop}\Cluster JAM"; Filename: "{app}\ClusterJAM.Desktop.App.exe"; Tasks: desktopicon

; No automatic launch or removal of user settings/logs. Runtime is private to this app.
