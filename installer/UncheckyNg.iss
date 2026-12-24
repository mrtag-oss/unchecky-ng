; UncheckyNg — Inno Setup 6 Installer Script
; Native Win32 installer with automatic Microsoft .NET 10 Desktop Runtime (x64)
; detection & official download, full RU/EN localization, and clean uninstall.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#define MyAppName "UncheckyNg"
#define MyAppPublisher "UncheckyNg"
#define MyAppURL "https://github.com/mrtag-oss/unchecky-ng"
#define MyAppExeName "UncheckyNg.exe"
#define DotNet10Url "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
AppId={{8E9B7D4C-4B3A-4C91-9A77-2B6E4F1D8C10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=..\release
OutputBaseFilename=UncheckyNg_Setup
SetupIconFile=..\src\UncheckyNg.App\Assets\uncheckyng.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2
SolidCompression=no
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.TaskDesktop=Create a desktop shortcut
russian.TaskDesktop=Создать ярлык на рабочем столе
english.TaskAutostart=Start with Windows (elevated logon task, no UAC prompt)
russian.TaskAutostart=Запускать вместе с Windows (с правами администратора, без UAC)
english.TaskHosts=Apply adware CDN block in hosts file (37 domains)
russian.TaskHosts=Применить блок рекламных CDN в файле hosts (37 доменов)
english.TaskCleanSysBlocks=Remove legacy Windows Yandex / MAX system blocks
russian.TaskCleanSysBlocks=Убрать старые системные блокировки Windows (Yandex / MAX)
english.LaunchApp=Launch UncheckyNg
russian.LaunchApp=Запустить UncheckyNg
english.DotNetDownloadTitle=Installing .NET 10 Desktop Runtime
russian.DotNetDownloadTitle=Установка .NET 10 Desktop Runtime
english.DotNetDownloadDesc=UncheckyNg requires Microsoft .NET 10 Desktop Runtime (x64). Downloading official installer from Microsoft...
russian.DotNetDownloadDesc=Для работы UncheckyNg требуется Microsoft .NET 10 Desktop Runtime (x64). Загрузка официального установщика с сервера Microsoft...
english.DotNetInstalling=Installing Microsoft .NET 10 Desktop Runtime (x64)... Please wait.
russian.DotNetInstalling=Установка Microsoft .NET 10 Desktop Runtime (x64)... Пожалуйста, подождите.
english.DotNetDownloadFailed=Failed to download Microsoft .NET 10 Desktop Runtime (x64). Please check your internet connection or install it manually from https://dotnet.microsoft.com/download/dotnet/10.0
russian.DotNetDownloadFailed=Не удалось загрузить Microsoft .NET 10 Desktop Runtime (x64). Проверьте подключение к Интернету или установите его вручную с https://dotnet.microsoft.com/download/dotnet/10.0
english.DotNetInstallFailed=Microsoft .NET 10 Desktop Runtime (x64) installation failed (exit code %1). Please install it manually from https://dotnet.microsoft.com/download/dotnet/10.0
russian.DotNetInstallFailed=Не удалось установить Microsoft .NET 10 Desktop Runtime (x64) (код %1). Установите его вручную с https://dotnet.microsoft.com/download/dotnet/10.0
english.RemoveUserDataPrompt=Also remove saved UncheckyNg settings, rules.json, and activity log (%LocalAppData%\UncheckyNg)?
russian.RemoveUserDataPrompt=Также удалить сохранённые настройки UncheckyNg, rules.json и журнал событий (%LocalAppData%\UncheckyNg)?

[Tasks]
Name: "desktopicon"; Description: "{cm:TaskDesktop}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:TaskAutostart}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "hostsblock"; Description: "{cm:TaskHosts}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "cleansysblocks"; Description: "{cm:TaskCleanSysBlocks}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\obj\installer-payload\UncheckyNg.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\obj\installer-payload\rules.default.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\obj\installer-payload\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\obj\installer-payload\README.ru.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--init-language={code:GetAppLang} --quiet"; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--autostart-enable --quiet"; Tasks: autostart; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--hosts-apply --quiet"; Tasks: hostsblock; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--remove-system-blocks --quiet"; Tasks: cleansysblocks; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#MyAppExeName}"; Flags: runhidden waituntilterminated; RunOnceId: "StopUncheckyNg"
Filename: "{app}\{#MyAppExeName}"; Parameters: "--autostart-disable --quiet"; Flags: runhidden waituntilterminated; RunOnceId: "DisableAutostart"
Filename: "{app}\{#MyAppExeName}"; Parameters: "--hosts-remove --quiet"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveHostsBlock"

[Code]
const
  DotNetDownloadUrl = '{#DotNet10Url}';
  DotNetInstallerFileName = 'windowsdesktop-runtime-10-win-x64.exe';
  DotNetRegSubKey = 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';

var
  DownloadPage: TDownloadWizardPage;
  DotNetInstalledDuringSetup: Boolean;

function GetAppLang(Param: String): String;
begin
  if ActiveLanguage = 'russian' then
    Result := 'ru'
  else
    Result := 'en';
end;

function HasDotNet10InDir(const RootDir: String): Boolean;
var
  DesktopDir, CoreDir, SubDir: String;
  FindRec: TFindRec;
  HasDesktop, HasCore: Boolean;
begin
  Result := False;
  if RootDir = '' then
    Exit;

  DesktopDir := AddBackslash(RootDir) + 'shared\Microsoft.WindowsDesktop.App';
  CoreDir := AddBackslash(RootDir) + 'shared\Microsoft.NETCore.App';
  if (not DirExists(DesktopDir)) or (not DirExists(CoreDir)) then
    Exit;

  HasDesktop := False;
  if FindFirst(DesktopDir + '\10.*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          SubDir := DesktopDir + '\' + FindRec.Name;
          if FileExists(SubDir + '\Microsoft.WindowsDesktop.App.deps.json') or
             FileExists(SubDir + '\WindowsBase.dll') or
             FileExists(SubDir + '\System.Windows.Forms.dll') then
          begin
            HasDesktop := True;
            Break;
          end;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;

  if not HasDesktop then
    Exit;

  HasCore := False;
  if FindFirst(CoreDir + '\10.*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          HasCore := True;
          Break;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;

  Result := HasDesktop and HasCore;
end;

function HasDotNet10InRegistry(RootKey: Integer): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(RootKey, DotNetRegSubKey, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('10.', Names[I]) = 1 then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function IsDotNet10DesktopRuntimeInstalled(): Boolean;
begin
  Result :=
    HasDotNet10InDir(GetEnv('DOTNET_ROOT')) or
    HasDotNet10InDir(ExpandConstant('{commonpf64}\dotnet')) or
    HasDotNet10InRegistry(HKLM32) or
    HasDotNet10InRegistry(HKLM64);
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard();
begin
  DotNetInstalledDuringSetup := False;
  DownloadPage := CreateDownloadPage(
    CustomMessage('DotNetDownloadTitle'),
    CustomMessage('DotNetDownloadDesc'),
    @OnDownloadProgress);
end;

function InstallDownloadedDotNet(const InstallerPath: String; var ExitCode: Integer): Boolean;
begin
  Result := False;
  ExitCode := -1;
  if not FileExists(InstallerPath) then
    Exit;

  if Exec(InstallerPath, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
  begin
    // 0 = success, 3010 = reboot required, 1638 = newer version already installed
    if (ExitCode = 0) or (ExitCode = 3010) or (ExitCode = 1638) then
    begin
      Result := True;
      DotNetInstalledDuringSetup := True;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  Result := True;
  if (CurPageID = wpReady) and (not IsDotNet10DesktopRuntimeInstalled()) then
  begin
    DownloadPage.Clear;
    DownloadPage.Add(DotNetDownloadUrl, DotNetInstallerFileName, '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
      except
        if DownloadPage.AbortedByUser then
        begin
          Result := False;
          Exit;
        end;
        SuppressibleMsgBox(
          CustomMessage('DotNetDownloadFailed') + #13#10#13#10 + GetExceptionMessage,
          mbCriticalError, MB_OK, IDOK);
        Result := False;
        Exit;
      end;

      DownloadPage.SetText(CustomMessage('DotNetInstalling'), '');
      DownloadPage.SetProgress(100, 100);
      InstallerPath := ExpandConstant('{tmp}\' + DotNetInstallerFileName);
      if not InstallDownloadedDotNet(InstallerPath, ResultCode) then
      begin
        SuppressibleMsgBox(
          FmtMessage(CustomMessage('DotNetInstallFailed'), [IntToStr(ResultCode)]),
          mbCriticalError, MB_OK, IDOK);
        Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  Result := '';

  // Stop any running UncheckyNg instance cleanly before upgrading files.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(350);

  // Clean up legacy custom installer uninstall entry/binary if upgrading from pre-Inno version.
  RegDeleteKeyIncludingSubkeys(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\UncheckyNg');
  if FileExists(ExpandConstant('{app}\Uninstall.exe')) then
    DeleteFile(ExpandConstant('{app}\Uninstall.exe'));

  // Also handle silent (/SILENT /VERYSILENT) installs where NextButtonClick is skipped.
  if (not DotNetInstalledDuringSetup) and (not IsDotNet10DesktopRuntimeInstalled()) then
  begin
    try
      DownloadTemporaryFile(DotNetDownloadUrl, DotNetInstallerFileName, '', @OnDownloadProgress);
    except
      Result := CustomMessage('DotNetDownloadFailed') + ' (' + GetExceptionMessage + ')';
      Exit;
    end;

    InstallerPath := ExpandConstant('{tmp}\' + DotNetInstallerFileName);
    if not InstallDownloadedDotNet(InstallerPath, ResultCode) then
    begin
      Result := FmtMessage(CustomMessage('DotNetInstallFailed'), [IntToStr(ResultCode)]);
      Exit;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
  begin
    AppDataDir := ExpandConstant('{localappdata}\UncheckyNg');
    if DirExists(AppDataDir) then
    begin
      if MsgBox(CustomMessage('RemoveUserDataPrompt'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(AppDataDir, True, True, True);
    end;
  end;
end;
