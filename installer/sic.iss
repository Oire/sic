; SIC! InnoSetup Installer Script
; Copyright © 2026 Oire Software.

#define MyAppName "SIC!"
#define MyAppPublisher "Oire Software"
#define MyAppCompany "Oire"
#define MyAppFolderName "Sic"
#define MyAppURL "https://sic.oire.dev"
#define MyAppSupportURL "https://github.com/Oire/sic/issues"
#define MyAppExeName "sic.exe"
#define MyAppDescription "Simple Image Converter"

; Source paths (relative to installer script location)
#define SourcePath "..\src\Sic\bin\x64\Release\win-x64\publish"

; Get version from the compiled executable
#define MyAppVersion GetVersionNumbersString(SourcePath + "\" + MyAppExeName)

[Setup]
; Application information
AppId={{B2702091-8CAD-441A-9D7C-5E8EFFDAB4A5}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppSupportURL}
AppUpdatesURL={#MyAppURL}
AppCopyright=Copyright © 2026 {#MyAppPublisher}.

; Installation directory
DefaultDirName={autopf}\{#MyAppCompany}\{#MyAppName}
DefaultGroupName={#MyAppCompany}\{#MyAppName}
AllowNoIcons=yes

; Output configuration
OutputDir=Output
OutputBaseFilename=sic-v{#MyAppVersion}-setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

; Code signing: Build-Installer.ps1 passes /DSign and the "azure" sign tool command when signing.json exists
#ifdef Sign
SignTool=azure
SignedUninstaller=yes
#endif

; Uninstall configuration
UninstallDisplayName={#MyAppName} {#MyAppVersion}

; System requirements
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; License file
LicenseFile=..\LICENSE

; Icons
SetupIconFile=..\src\Sic\sic.ico
UninstallDisplayIcon={app}\{#MyAppExeName}

; Privileges
PrivilegesRequired=admin
DisableProgramGroupPage=yes
DisableReadyPage=yes

; Language options
ShowLanguageDialog=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl,Languages\Custom.en.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl,Languages\Custom.fr.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl,Languages\Custom.de.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl,Languages\Custom.uk.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl,Languages\Custom.ru.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl,Languages\Custom.es.isl"
Name: "he"; MessagesFile: "compiler:Languages\Hebrew.isl,Languages\Custom.he.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

; Sic.exe carries ImageMagick's library, the manual and the translations, and would load an older
; ImageMagick left beside it.
[InstallDelete]
Type: files; Name: "{app}\Magick.Native-Q16-x64.dll"
Type: filesandordirs; Name: "{app}\help"
Type: filesandordirs; Name: "{app}\locale"

[Files]
Source: "{#SourcePath}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

; Icons
Source: "..\src\Sic\sic.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\sic.ico"; Comment: "{cm:AppDescription}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\sic.ico"; Comment: "{cm:AppDescription}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
// Remove user data on uninstall (optional)
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataPath: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    UserDataPath := ExpandConstant('{userappdata}\{#MyAppCompany}\{#MyAppFolderName}');
    if DirExists(UserDataPath) then
    begin
      if MsgBox(CustomMessage('RemoveUserData'),
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(UserDataPath, True, True, True);
        RemoveDir(ExpandConstant('{userappdata}\{#MyAppCompany}'));
      end;
    end;
  end;
end;

// With the Ready to Install and Select Start Menu Folder pages off, Select Additional Tasks
// (always shown: the desktop icon task is there) is the last page before installing, so its
// button says Install. Inno Setup sets every other page's caption itself before calling this.
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;
