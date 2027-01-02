; Installeur de PlagniDeck, ex-KeyBrad : programme, dossier des réglages et AppId gardent l'ancien nom, pour les copies déjà installées.
; Se construit avec installeur\construire.ps1, qui donne Version, Source et Sortie.
; Avec /DEssai : même parcours dans un dossier jetable, sans droits administrateur et sans toucher aux claviers.

#ifndef Version
  #error Version manquante : passer par construire.ps1
#endif

#ifdef Essai
  #define Nom "PlagniDeck (essai)"
  #define Ancien "KeyBrad (essai)"
  #define Id "{{6B2F0C1E-7C55-4B0E-9B57-0E5A1C0FE55A}"
#else
  #define Nom "PlagniDeck"
  #define Ancien "KeyBrad"
  #define Id "{{3D5A6E0B-2E0F-4C43-8E2B-6A1F7B90C4D2}"
#endif

[Setup]
AppId={#Id}
AppName={#Nom}
AppVersion={#Version}
AppVerName={#Nom} {#Version}
AppPublisher=Plagnito
AppPublisherURL=https://plagnito.com
VersionInfoVersion={#Version}
; Dans Program Files : KeyBrad.Pilote.exe demande les droits administrateur, aucun autre programme ne doit pouvoir le remplacer.
#ifdef Essai
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Temp\KeyBrad essai
#else
PrivilegesRequired=admin
DefaultDirName={autopf}\PlagniDeck
#endif
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#Sortie}
#ifdef Essai
OutputBaseFilename=KeyBrad-essai
#else
OutputBaseFilename=PlagniDeck-Setup-{#Version}
#endif
SetupIconFile=..\src\KeyBrad.App\keybrad.ico
UninstallDisplayIcon={app}\KeyBrad.exe
UninstallDisplayName={#Nom}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; La langue de Windows ; anglais pour toutes celles que KeyBrad ne parle pas.
ShowLanguageDialog=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[CustomMessages]
fr.Bureau=Créer une icône sur le Bureau
en.Bureau=Create a desktop icon
fr.Rendre=Rendre le clavier à Windows (PlagniDeck)
en.Rendre=Give the keyboard back to Windows (PlagniDeck)
fr.Ouvrir=Ouvrir PlagniDeck
en.Ouvrir=Open PlagniDeck
fr.EncoreOuvert=PlagniDeck est encore ouvert. Quittez-le par un clic droit sur son icône, près de l'horloge, puis recommencez.
en.EncoreOuvert=PlagniDeck is still open. Quit it by right-clicking its icon, near the clock, then try again.
fr.RienSupprime=Rien n'a été supprimé.
en.RienSupprime=Nothing was removed.
fr.PasRendu=Un clavier n'a pas pu être rendu à Windows. PlagniDeck reste installé, pour que vous puissiez recommencer.%n%nBranchez ce clavier sur sa prise habituelle et relancez la désinstallation, ou suivez RETOUR-EN-ARRIERE.md dans %1.
en.PasRendu=A keyboard could not be given back to Windows. PlagniDeck stays installed, so that you can try again.%n%nPlug this keyboard into its usual port and start uninstalling again, or follow RETOUR-EN-ARRIERE.md (English at the end) in %1.
fr.AussiReglages=Supprimer aussi vos profils et vos réglages ?%n%nGardez-les si vous comptez réinstaller PlagniDeck.
en.AussiReglages=Also delete your profiles and settings?%n%nKeep them if you plan to reinstall PlagniDeck.

[Tasks]
Name: "bureau"; Description: "{cm:Bureau}"; Flags: unchecked

[InstallDelete]
; Une bibliothèque disparue d'une version à l'autre ne doit pas rester.
Type: files; Name: "{app}\*.dll"
; Raccourcis au nom d'avant. Ceux épinglés visent le programme lui-même et restent bons.
Type: files; Name: "{autoprograms}\{#Ancien}.lnk"
Type: files; Name: "{autodesktop}\{#Ancien}.lnk"
#ifndef Essai
Type: files; Name: "{autoprograms}\Rendre le clavier à Windows (KeyBrad).lnk"
Type: files; Name: "{autoprograms}\Give the keyboard back to Windows (KeyBrad).lnk"
#endif

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#Nom}"; Filename: "{app}\KeyBrad.exe"
#ifndef Essai
Name: "{autoprograms}\{cm:Rendre}"; Filename: "{app}\Rendre le clavier a Windows.cmd"; IconFilename: "{app}\KeyBrad.exe"
#endif
Name: "{autodesktop}\{#Nom}"; Filename: "{app}\KeyBrad.exe"; Tasks: bureau

#ifndef Essai
[Registry]
; Bouton « Ajouter à KeyBrad » du site. KeyBrad n'accepte que l'identifiant d'un preset, et demande avant d'ajouter.
Root: HKLM; Subkey: "Software\Classes\keybrad"; ValueType: string; ValueData: "URL:PlagniDeck"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\keybrad"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKLM; Subkey: "Software\Classes\keybrad\DefaultIcon"; ValueType: string; ValueData: "{app}\KeyBrad.exe"
Root: HKLM; Subkey: "Software\Classes\keybrad\shell\open\command"; ValueType: string; ValueData: """{app}\KeyBrad.exe"" --lien ""%1"""
#endif

[Run]
; En utilisateur ordinaire : KeyBrad ne doit pas hériter des droits de l'installeur.
Filename: "{app}\KeyBrad.exe"; Description: "{cm:Ouvrir}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; Mise à jour lancée par KeyBrad, ou silencieuse (winget) alors qu'il tournait : on le rouvre, sans fenêtre.
Filename: "{app}\KeyBrad.exe"; Parameters: "--apres-maj{code:SuiteArguments}"; Flags: nowait runasoriginaluser; Check: ARouvrir

[Code]
const
  CleRun = 'Software\Microsoft\Windows\CurrentVersion\Run';

var
  Fini, Tournait: Boolean;
  Place: String;

function EstMaj: Boolean;
begin
  Result := ExpandConstant('{param:MAJ|0}') = '1';
end;

{ Une première installation silencieuse n'ouvre rien ; une installation ordinaire a sa case « Ouvrir ». }
function ARouvrir: Boolean;
begin
  Result := EstMaj or (WizardSilent and Tournait);
end;

{ Windows refuse d'ouvrir en écriture un programme qui tourne. Marche aussi pour les versions déjà installées, qui ne savent pas le dire. }
function EnCours(Fichier: String): Boolean;
begin
  Result := False;
  if not FileExists(Fichier) then Exit;
  try
    TFileStream.Create(Fichier, fmOpenReadWrite or fmShareDenyNone).Free;
  except
    Result := True;
  end;
end;

function DossierReglages: String;
begin
#ifdef Essai
  Result := ExpandConstant('{app}') + '-reglages';
#else
  Result := ExpandConstant('{userappdata}\KeyBrad');
#endif
end;

function SuiteArguments(Rien: String): String;
begin
  Result := '';
  { winget lancé en administrateur : pas d'utilisateur ordinaire à qui passer la main, KeyBrad s'en charge. }
  if not EstMaj then Result := ' --sans-droits';
#ifdef Essai
  Result := Result + ' --donnees "' + DossierReglages + '"';
#endif
end;

procedure CurStepChanged(Etape: TSetupStep);
begin
  if Etape = ssPostInstall then Fini := True;
end;

{ Mise à jour interrompue : KeyBrad a pu être fermé, et sans lui les claviers réservés ne servent à rien. }
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if (EstMaj or Tournait) and not Fini and (Place <> '') and FileExists(Place + '\KeyBrad.exe') then
    ExecAsOriginalUser(Place + '\KeyBrad.exe', '--demarrage' + SuiteArguments(''), '', SW_SHOWNORMAL, ewNoWait, Code);
end;

{ Demande à KeyBrad de se fermer et attend qu'il l'ait fait. Vrai s'il ne tourne plus. }
function FermerKeyBrad: Boolean;
var
  Code: Integer;
  Arguments: String;
begin
  Result := True;
  { Sans lui demander quand il ne tourne pas : abîmé par une installation interrompue, il ne répondrait pas et bloquerait la réparation. }
  if not EnCours(ExpandConstant('{app}\KeyBrad.exe')) then Exit;
  Arguments := '--quitter';
#ifdef Essai
  Arguments := Arguments + ' --donnees "' + DossierReglages + '"';
#endif
  Result := Exec(ExpandConstant('{app}\KeyBrad.exe'), Arguments, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  Place := ExpandConstant('{app}');
  Tournait := Tournait or EnCours(Place + '\KeyBrad.exe');
  if not FermerKeyBrad then
    Result := CustomMessage('EncoreOuvert');
end;

{ Un clavier réservé n'écrit plus nulle part sans KeyBrad : il est rendu AVANT que quoi que ce soit soit effacé. }
function RendreLesClaviers: Boolean;
var
  Code: Integer;
  Arguments: String;
begin
  Arguments := 'rendre';
#ifdef Essai
  { Lecture seule. Avec /ECHEC=oui, une commande inconnue : elle échoue sans rien faire. Jamais « rendre » ici. }
  if ExpandConstant('{param:ECHEC|non}') = 'non' then Arguments := 'etat' else Arguments := 'inconnu';
#endif
  Result := Exec(ExpandConstant('{app}\KeyBrad.Pilote.exe'), Arguments, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure RetirerDuDemarrage;
var
  Ligne: String;
begin
  if RegQueryStringValue(HKCU, CleRun, 'KeyBrad', Ligne) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Ligne)) > 0) then
    RegDeleteValue(HKCU, CleRun, 'KeyBrad');
end;

procedure CurUninstallStepChanged(Etape: TUninstallStep);
begin
  if Etape = usUninstall then
  begin
    if not FermerKeyBrad then
    begin
      SuppressibleMsgBox(CustomMessage('EncoreOuvert') + ' ' + CustomMessage('RienSupprime'), mbError, MB_OK, IDOK);
      Abort;
    end;
    if not RendreLesClaviers then
    begin
      SuppressibleMsgBox(FmtMessage(CustomMessage('PasRendu'), [ExpandConstant('{app}')]), mbError, MB_OK, IDOK);
      Abort;
    end;
    RetirerDuDemarrage;
  end;
  if (Etape = usPostUninstall) and DirExists(DossierReglages) then
    if SuppressibleMsgBox(CustomMessage('AussiReglages'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(DossierReglages, True, True, True);
end;
