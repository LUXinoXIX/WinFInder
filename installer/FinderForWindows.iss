; Inštalátor Finder pre Windows (Inno Setup 6). Zostavenie: installer.cmd (alebo CI, workflow build → publish_exe).
; Inštaluje sa len pre aktuálneho používateľa (bez práv správcu), rovnako ako „Finder namiesto Prieskumníka" (HKCU).
; Vstup: priečinok s publikovaným FinderForWindows.exe a „Vrátiť Prieskumníka.cmd" (/DSourceDir=…), verzia (/DAppVersion=…).

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\app"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

#define AppName "Finder pre Windows"
#define AppExe "FinderForWindows.exe"
#define RestoreScript "Vrátiť Prieskumníka.cmd"

[Setup]
AppId={{7B6E2F4A-3C1D-4E8B-9A5F-1D2C3B4A5E6F}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=viaimagia.com
AppPublisherURL=https://viaimagia.com
DefaultDirName={autopf}\FinderForWindows
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir={#OutputDir}
OutputBaseFilename=FinderForWindows-Setup-{#AppVersion}
SetupIconFile=..\src\Finder.App.Wpf\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
UsePreviousTasks=yes

[Languages]
#if FileExists(AddBackslash(CompilerPath) + "Languages\Slovak.isl")
Name: "sk"; MessagesFile: "compiler:Languages\Slovak.isl"
#else
Name: "sk"; MessagesFile: "compiler:Languages\Czech.isl"
#endif

[CustomMessages]
sk.ReplaceExplorer=Otvárať priečinky vo Finderi namiesto Prieskumníka (dvojklik na ploche, Win+E)
sk.ReplaceExplorerGroup=Prieskumník:
sk.DesktopIcon=Ikona na pracovnej ploche
sk.ShortcutsGroup=Odkazy:
sk.RunApp=Spustiť {#AppName}

[Tasks]
Name: "replaceexplorer"; Description: "{cm:ReplaceExplorer}"; GroupDescription: "{cm:ReplaceExplorerGroup}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; GroupDescription: "{cm:ShortcutsGroup}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\{#RestoreScript}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\licenses\*.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
; Záchrana: funguje aj bez Findra (len príkazy reg pre HKCU).
Name: "{group}\Vrátiť Prieskumníka"; Filename: "{app}\{#RestoreScript}"; WorkingDir: "{app}"; IconFilename: "{win}\explorer.exe"
Name: "{group}\Finder namiesto Prieskumníka"; Filename: "{app}\{#AppExe}"; Parameters: "--explorer-on"
Name: "{group}\Odinštalovať {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Voľba v inštalátore je rozhodujúca: zaškrtnuté = Finder otvára priečinky, nezaškrtnuté = Prieskumník (vráti pôvodný stav).
; Pri automatickej aktualizácii (/UPDATE=1, Updater.cs) sa nemení – platí to, čo si používateľ nastavil v Nastaveniach.
Filename: "{app}\{#AppExe}"; Parameters: "--explorer-on"; Tasks: replaceexplorer; Check: not IsUpdate; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Parameters: "--explorer-off"; Tasks: not replaceexplorer; Check: not IsUpdate; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:RunApp}"; Flags: nowait postinstall skipifsilent
; Automatická aktualizácia beží ticho: Finder sa po nej spustí sám (obnoví okná a karty).
Filename: "{app}\{#AppExe}"; Check: IsUpdate; Flags: nowait runasoriginaluser

[UninstallRun]
; Pri odinštalovaní sa Prieskumník vráti vždy: inak by dvojklik na priečinok ukazoval na zmazaný program.
Filename: "{app}\{#AppExe}"; Parameters: "--explorer-off"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreExplorer"
Filename: "{sys}\reg.exe"; Parameters: "delete ""HKCU\Software\Classes\CLSID\{{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow"" /f"; Flags: runhidden; RunOnceId: "RestoreWinE"

[UninstallDelete]
Type: files; Name: "{localappdata}\FinderForWindows\Vrátiť Prieskumníka.cmd"

[Code]
var
  KeepData: Boolean;

{ Spustené z Findra ako automatická aktualizácia: FinderForWindows-Setup-….exe /SILENT … /UPDATE=1 }
function IsUpdate(): Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function InitializeUninstall(): Boolean;
begin
  Result := True;
  KeepData := SuppressibleMsgBox('Ponechať nastavenia, štítky a históriu (%LOCALAPPDATA%\FinderForWindows) pre prípad, že Finder nainštalujete znova?',
    mbConfirmation, MB_YESNO, IDYES) = IDYES;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not KeepData then
    DelTree(ExpandConstant('{localappdata}\FinderForWindows'), True, True, True);
end;
