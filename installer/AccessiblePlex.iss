#define MyAppName "Accessible Plex"
#define MyAppVersion "1.0.5"
#define MyAppPublisher "Accessible Plex"
#define MyAppExeName "AccessiblePlex.exe"

[Setup]
AppId={{8F64D4A2-7B19-4C88-9D24-4A1E2B3C4D5E}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=output
OutputBaseFilename=AccessiblePlex-Setup-{#MyAppVersion}
SetupIconFile=..\src\AccessiblePlex\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/fast
SolidCompression=no
WizardStyle=modern
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Self-contained Accessible Plex (.NET 8 + WPF)
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Bundled mpv 0.42.0 (gpu-next + libplacebo + WASAPI Exclusive Atmos passthrough)
Source: "..\tools\mpv\*"; DestDir: "{app}\tools\mpv"; Flags: ignoreversion recursesubdirs createallsubdirs
; Bundled Piper offline neural TTS + en_US-lessac-medium voice
Source: "..\tools\piper\*"; DestDir: "{app}\tools\piper"; Flags: ignoreversion recursesubdirs createallsubdirs
; Bundled llama.cpp Vulkan/CPU server + SmolVLM2-500M-Video-Instruct vision AI model
Source: "..\tools\ai\*"; DestDir: "{app}\tools\ai"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
