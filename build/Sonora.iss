#define AppVersion "1.4.0"
#define Repo "https://github.com/renatsopos-ui/Sonora"
#define PluginDir "com.renatsopos.sonora.sdPlugin"

[Setup]
AppId={{E07D056F-D913-4F22-9877-0C4F22C6F43D}
AppName=Sonora
AppVersion={#AppVersion}
AppPublisher=Sonora contributors
AppPublisherURL={#Repo}
AppSupportURL={#Repo}/issues
AppUpdatesURL={#Repo}/releases
VersionInfoVersion={#AppVersion}.0
DefaultDirName={localappdata}\Programs\Sonora
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0
DisableProgramGroupPage=yes
WizardStyle=modern
OutputDir=..\artifacts
OutputBaseFilename=Sonora-Setup-{#AppVersion}-x64
SetupIconFile=..\Assets\Sonora.ico
UninstallDisplayIcon={app}\Sonora.exe
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupMutex=Local\Sonora.LiveDSP.Setup.27F2C018
Uninstallable=not IsPortableUpdate
CreateUninstallRegKey=not IsPortableUpdate

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.StartInTray=Start Sonora in the system tray at Windows sign-in (microphone off)
russian.StartInTray=Запускать Sonora в трее при входе в Windows (микрофон выключен)
english.Deck=Install the Sonora live toggle for FIFINE Control Deck (restart Control Deck afterwards)
russian.Deck=Установить кнопку «Эфир» для FIFINE Control Deck (затем перезапустите Control Deck)

[Tasks]
Name: "startup"; Description: "{cm:StartInTray}"; Check: CanSetStartup
Name: "deck"; Description: "{cm:Deck}"; Check: HasDeck
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\artifacts\Sonora-{#AppVersion}-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\StreamDock\{#PluginDir}\*"; DestDir: "{userappdata}\HotSpot\StreamDock\plugins\{#PluginDir}"; Flags: ignoreversion recursesubdirs createallsubdirs; Tasks: deck; Check: not IsAppUpdate

[Icons]
Name: "{userprograms}\Sonora"; Filename: "{app}\Sonora.exe"; WorkingDir: "{app}"; Check: not IsAppUpdate
Name: "{userdesktop}\Sonora"; Filename: "{app}\Sonora.exe"; WorkingDir: "{app}"; Tasks: desktopicon; Check: not IsAppUpdate
Name: "{userstartup}\Sonora"; Filename: "{app}\Sonora.exe"; WorkingDir: "{app}"; Parameters: "--tray"; Tasks: startup; Check: not IsAppUpdate and CanSetStartup

[Run]
Filename: "{app}\Sonora.exe"; Description: "{cm:LaunchProgram,Sonora}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Sonora.exe"; WorkingDir: "{app}"; Parameters: "{code:RestartArgs}"; Flags: nowait runasoriginaluser; Check: IsAppUpdate

[Code]
function IsAppUpdate: Boolean;
begin
  Result := WizardSilent and ((ExpandConstant('{param:SONORAUPDATE|}') = 'tray') or
    (ExpandConstant('{param:SONORAUPDATE|}') = 'window'));
end;

function IsPortableUpdate: Boolean;
begin
  Result := IsAppUpdate and (ExpandConstant('{param:SONORAPORTABLE|}') = '1');
end;

function RestartArgs(Param: String): String;
begin
  Result := '';
  if ExpandConstant('{param:SONORAUPDATE|}') = 'tray' then
    Result := '--tray';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Attempts: Integer;
begin
  Result := '';
  if not IsAppUpdate then exit;
  if not FileExists(ExpandConstant('{app}\Sonora.exe')) or
     not FileExists(ExpandConstant('{app}\Core.Audio.dll')) then
  begin
    Result := 'Sonora install folder missing';
    exit;
  end;
  for Attempts := 1 to 300 do
  begin
    if not CheckForMutexes('Local\Sonora.LiveDSP.Running.27F2C018') then exit;
    Sleep(100);
  end;
  Result := 'Sonora is still running';
end;

function HasDeck: Boolean;
begin
  Result := DirExists(ExpandConstant('{userappdata}\HotSpot\StreamDock\plugins'));
end;

function CanSetStartup: Boolean;
var
  Path: String;
  Shell, Link: Variant;
begin
  Path := ExpandConstant('{userstartup}\Sonora.lnk');
  Result := not FileExists(Path);
  if not Result then
  begin
    try
      Shell := CreateOleObject('WScript.Shell');
      Link := Shell.CreateShortcut(Path);
      Result := (CompareText(Link.TargetPath, ExpandConstant('{app}\Sonora.exe')) = 0)
          and (Link.Arguments = '--tray');
    except
      Log('Could not inspect the existing shortcut. Keeping it unchanged.');
    end;
  end;
end;

procedure RemoveStartup;
var
  Path: String;
begin
  Path := ExpandConstant('{userstartup}\Sonora.lnk');
  if FileExists(Path) and CanSetStartup then
    DeleteFile(Path);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and not IsAppUpdate and not WizardIsTaskSelected('startup') then
    RemoveStartup;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RemoveStartup;
end;
