# PlagniDeck, notes techniques

Un second clavier USB ordinaire devient un pavé d'actions, dans l'esprit d'un Stream Deck : chaque
touche peut envoyer un raccourci (F13 à F24 compris) ou le tenir enfoncé, écrire un texte ou n'importe quel caractère (grille de plusieurs milliers, avec recherche), commander un logiciel ou un jeu par le nom de ses commandes, jouer un son, ouvrir une application, un
fichier ou un site, exécuter une commande, piloter la musique, changer de profil, ou enchaîner plusieurs actions.

Application Windows, .NET 10, WPF, sans dépendance extérieure.

## Comment ça marche

| Dossier | Rôle |
|---|---|
| `src/KeyBrad.Core` | Réglages, moteur d'actions, sons (Media Foundation + waveOut), lecture du clavier, changement de pilote |
| `src/KeyBrad.App` | L'interface |
| `src/KeyBrad.Pilote` | Petit programme à part, seul à demander les droits administrateur : réserve ou rend le clavier |
| `src/KeyBrad.Extension` | Programme à part, sans accès aux claviers : parle à OBS et à Sillon |
| `tests/KeyBrad.Tests` | Essais automatiques |

Trois façons de recevoir une touche :

1. **À l'écran** : clic sur le clavier dessiné, bouton « Essayer ».
2. **Mode essai** (Raw Input) : le vrai clavier est reconnu, mais Windows reçoit aussi ses touches.
3. **Clavier réservé** (WinUSB) : Windows ne reçoit plus rien, PlagniDeck est seul à lire.

La réservation ne vise que les touches principales (`MI_00`) du clavier choisi. Elle refuse l'appareil entier,
ses autres interfaces, les concentrateurs, les souris, les claviers Corsair et celui gardé pour écrire. Elle utilise le pilote WinUSB déjà présent dans Windows : rien n'est téléchargé et
aucun certificat n'est ajouté. Une interface principale ne dit que six touches à la fois ; des claviers de jeu envoient les suivantes par
des claviers annexes de `MI_01`. La réservation leur donne le pilote neutre d'`input.inf`, sinon elles s'écriraient dans Windows. Retour en arrière : [RETOUR-EN-ARRIERE.md](../RETOUR-EN-ARRIERE.md).

Fermer la fenêtre ne ferme pas PlagniDeck : le moteur reste actif, avec une icône près de l'horloge
(clic droit pour changer de profil ou quitter).

Un processus « gardien » relâche les touches encore enfoncées si PlagniDeck est arrêté brutalement.

## Assistant de démarrage

Au premier lancement, `FenetreAssistant` mène du second clavier à une première touche qui répond : montrer les deux claviers en
appuyant dessus, choisir la forme (sauf si le clavier la dit), une action simple, une touche. Il se rouvre depuis le menu du clavier.
Sa logique est dans `Assistant.cs`, sans WPF ni matériel. Tout y reste en mémoire jusqu'à « Garder cette touche », où
`Atelier.Adopter` enregistre d'un coup : fermer avant ne laisse que `assistantVu`. Il met le clavier en mode essai et ne change aucun
pilote. Il ne remplace ni touche réglée, ni plan connu. La vérification reste due ; les touches enfoncées ici y sont déjà cochées.

`Assistant.DoitSOuvrir` : jamais vu, et rien de réglé (ni clavier, ni profil à soi, ni touche, ni extension, ni son). Des réglages
illisibles, repartis de zéro, ne comptent pas comme un premier lancement ; un preset ouvert depuis le site passe d'abord.

## Plusieurs claviers

Chacun garde son plan, ses lettres, son relevé, son mode essai et ses actions. Plusieurs peuvent être réservés. Un seul est en service
à la fois : appuyer sur une touche d'un autre le met en service aussitôt, et relâche ce que le premier tenait. Deux plans : 79 touches
(Raspberry Pi) et 105 touches ISO. Le plan est choisi par l'utilisateur, jamais déduit des numéros USB, que des
claviers différents partagent ; deux claviers de mêmes numéros et même nom partagent donc une fiche.

Supprimer un clavier oublie sa fiche et ses profils. Refusé tant qu'il est branché et réservé : il resterait muet.

## Presets

Un profil s'exporte dans un fichier `.keybrad` (JSON, voir `Preset.cs`) et s'importe en un nouveau profil. Un preset à partager ne
contient ni son, ni programme, ni commande ; une case les garde pour sa propre sauvegarde. À l'import, tout est montré en entier ; ce qui
ouvre ou exécute un fichier est en rouge et laissé de côté sauf accord, ce qui peut y mener (touche Windows, Entrée, site) est en orange.

### En ligne

Catalogue commun avec Sillon : `plagnito.com/marketplace?app=keybrad`, et `FenetreCatalogue` dans le programme. Côté site, `keybrad-contenu.js`
réécrit chaque preset champ par champ et refuse commande, programme et son ; `Presets.AnalyserEnLigne` les retire de nouveau à la réception.
La liste entière est demandée à l'ouverture de la fenêtre, puis cherchée et triée ici : rien de ce qui est tapé ne part. Publier passe
par le navigateur et le compte Atlas ; PlagniDeck n'a ni compte ni jeton. Essai sur un autre serveur : `--marche http://localhost:…`.

### Depuis le site

L'installeur déclare le protocole `keybrad://` (`Lien.cs`) : `preset/<id>` et `claviers`, rien d'autre. N'importe quelle
page web peut envoyer un tel lien : il ne désigne qu'une fiche du catalogue, et la fenêtre habituelle montre tout avant d'ajouter. Le
second lancement dépose la demande dans `lien.txt`, que le PlagniDeck ouvert prend une fois. `claviers` rouvre la page du site avec la
liste des touches de chaque clavier après `#` (`FormesClaviers`) : cette partie de l'adresse n'est jamais envoyée au serveur.
Un clavier dessiné part avec le preset (`forme`), pour son image sur le site.

## Envoyer une image

`EtapeImage` : le fichier est copié comme par l'Explorateur (`CF_HDROP`), puis Ctrl + V, une seconde d'attente (`Moteur.CollageMs`) et Entrée. Un GIF reste donc
animé. `PressePapiers.cs` garde le contenu précédent en mémoire, dans tous ses formats, et le remet, sauf si autre chose a été copié entre-temps. Rien ne va
dans l'historique de Windows. Un preset partagé ne contient pas ces actions, et un fichier importé les montre en rouge : elles enverraient un fichier de l'ordinateur.

## Profil selon le jeu

Un profil peut nommer des programmes (`Profil.Programmes`). Toutes les 400 ms, et seulement si un profil en nomme, `Atelier.SuivreProgramme`
regarde le programme de devant ; vu deux fois, il met son profil en service (`ProfilAuto.Choisir`) sur tous les claviers connus.
`FicheClavier.ProfilAvant` garde celui à reprendre, même après un redémarrage. Un choix à la main pendant le jeu l'efface ; une touche
« changer de profil » non. PlagniDeck devant ne compte pas comme un départ.

## Commandes d'un logiciel

Un preset emporte les commandes nommées des logiciels que ses touches emploient (`Preset.Logiciels`, `Logiciel.cs`) : un nom et une
touche à envoyer pour chacune. C'est une liste, jamais du code. Elle peut exiger qu'un programme soit devant, et nommer un dossier de
Documents où `LecteurScs` lit, sans écrire, les touches réglées dans un jeu de SCS Software. Rien d'autre n'est lisible.
Elles ne sont connues qu'une fois le preset accepté, et vivent alors dans `logiciels/` du dossier des réglages ; celles qu'aucun profil
n'emploie sont oubliées au démarrage. Un preset ne change jamais les commandes d'un autre : `Logiciels.Accorder` partage les listes
identiques, complète, ou renomme (`ets2-2`). Dans l'aperçu, la touche envoyée est toujours écrite à côté du nom, qui peut mentir.
Jusqu'à la 0.20, ces listes s'appelaient des extensions et s'installaient à part : `Logiciels.Reprendre` convertit l'ancien dossier, et
le site les sert encore à ces versions. `presets/` garde les presets officiels de VLC, Discord et Euro Truck tels que le site les
donne ; les tests s'en servent. Qui avait Euro Truck avant la 0.19 reçoit ses commandes seul (`Atelier.ReprendreEuroTruck`).

## Extensions

Une extension est du code qui relie PlagniDeck à une application. Elle vit dans `KeyBrad.Extension.exe`, un programme à part qui ne dépend
pas de `KeyBrad.Core` : rien dedans ne lit un clavier ni n'appuie sur une touche. Il est toujours lancé avec les droits ordinaires, par le Bureau
de Windows si PlagniDeck est administrateur. `PontExtensions` (`Extension.cs`) lui parle par un tube nommé, réservé à ce compte, après avoir
vérifié que c'est bien ce programme qui s'est connecté. Une ligne JSON par demande (`regler`, `etat`, `executer`, `choix`), une réponse ; l'extension ne demande
jamais rien, et s'arrête quand le tube se ferme.

`Extensions.Toutes` décrit chacune : ses commandes, ce qu'elle fera et ne fera pas, montré avant l'activation. Elles sont fournies avec PlagniDeck, éteintes ;
aucune n'est téléchargée. Les mots de passe sont chiffrés par Windows (`Secrets.cs`). Un preset partagé ne contient pas leurs actions,
un preset du catalogue les perd, un fichier importé les montre en rouge.

OBS (`Obs.cs`) : serveur WebSocket fourni avec OBS depuis la 28, protocole 5, 127.0.0.1 seulement. Une commande n'est jamais renvoyée :
les bascules s'annuleraient.

Sillon (`Sillon.cs`) : la télécommande HTTP qu'il offre déjà au téléphone (`/api/remote/…`), 127.0.0.1:8765. Son serveur range
la commande, sa fenêtre l'exécute : fenêtre fermée, rien n'est envoyé, pour qu'un appui ne parte pas une minute plus tard. Le résultat annoncé
est relu dans l'état que la fenêtre publie. Depuis la 1.68, cet état dit aussi quels ordres la fenêtre comprend (`ordres`) : un Sillon plus ancien
les ignorerait en silence, on demande donc de le mettre à jour. Le volume passe alors par son curseur, qui dépasse 100 % si on l'y a autorisé.
Une radio joue à part de la file : `trackId` reste celui du titre d'avant, ne pas s'y fier quand `radio` est rempli.

En ajouter une autre : une classe `IApplication`, une ligne dans `Program.Creer`, une fiche dans `Extensions.Toutes`.

## Touches en plus

`TouchesEnPlus` donne à chaque touche une touche tenue que le clavier habituel n'a pas. Au-delà de F13 à F24, quatorze touches d'anciens claviers
professionnels (« Rare 1 » à « Rare 14 ») : Windows leur garde un code de clavier et un code virtuel, dans toutes les langues, et elles arrivent
bien par Raw Input et `GetAsyncKeyState` (mesuré). Plus le pavé numérique, à la demande : 41 en tout. Jamais de combinaison : Ctrl ou Maj tenus agiraient dans
le jeu. Ce que les moteurs en font : GLFW et SDL connaissent F13 à F24 et une partie des rares, le nouveau système d'entrées d'Unity F13 à F24 depuis peu ; beaucoup
de jeux s'arrêtent à F12, d'où « En prendre une autre », qui change de sorte.

## Saisie d'un raccourci

Le raccourci se fait sur le clavier habituel. Le temps de la saisie, PlagniDeck capte le clavier : Alt + F4 ou Win + E s'enregistrent
sans agir. Plusieurs touches ordinaires sont
acceptées, ensemble ou l'une après l'autre. La capture cesse une seconde après la dernière touche relâchée, au clic, si la fenêtre perd la main, ou après 15 secondes. Windows garde
pour lui Ctrl + Alt + Suppr et Win + L.

## Touches imprévues et étiquettes

Pour toute autre forme (demi-clavier, touches de macro, Entrée droite…), « Dessiner mon clavier » : on appuie sur les
touches de gauche à droite, rangée par rangée, puis on retouche à la souris : taille (en tirant les bords), vides et ordre. Ces appuis valent
vérification. Une touche que PlagniDeck ne reçoit pas (Fn, multimédia) se dessine « sans code », sans action possible.
Les touches courantes gardent leur nom d'un plan à l'autre : actions et presets suivent.

Une touche qui envoie un code inconnu du plan est ajoutée au dessin. L'utilisateur écrit ce qu'elle porte, ou dit que
c'est une touche déjà dessinée qui s'annonce autrement. L'étiquette de toute touche se change dans sa bulle.

## Vérification des touches

Obligatoire une fois par modèle de clavier, avant que ses touches agissent ; refaisable à volonté. Une
touche absente ou cassée se passe. En mode essai, les touches qui agiraient dans Windows (logo, Impr,
verrous) sont mises de côté et demandées une fois le clavier réservé.

## Maintien

Une touche « tenue » reste enfoncée tant que la vraie l'est. Elle est lâchée dans tous les autres cas :
changement de profil, clavier débranché (mode essai compris) ou rendu à Windows, session verrouillée,
mise en veille, arrêt de PlagniDeck, même brutal (gardien).

## Euro Truck Simulator 2

Une action désigne la commande par son rôle (« Phares ») ; la touche est lue au moment de l'appui dans
`Documents\Euro Truck Simulator 2\steam_profiles\<id>\controls.sii` (ou `profiles`), profil modifié en
dernier. Ce fichier n'est jamais modifié, et il est relu dès qu'il change. Rien n'est envoyé si le jeu
n'est pas au premier plan. Une commande sans touche envoie F13 à F24, à faire apprendre au jeu dans ses options ; il faut pour cela que
le clavier soit réservé, car en mode essai le jeu reçoit aussi la vraie touche.

Le jeu nomme les touches par position, avec les noms d'un clavier américain : `keyboard.m` est la touche à
droite du N, donc la virgule en AZERTY. C'est déduit de l'ordre des noms dans le programme du jeu.

## Démarrage avec Windows

Bascule dans les réglages, désactivée au départ : une valeur `PlagniDeck` dans
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, avec `--demarrage` (icône seule, dernier profil). L'état
affiché est relu dans Windows ; s'il y est coupé, PlagniDeck le dit et ne le force pas. Si le programme a été
déplacé, le chemin se corrige au lancement suivant. Un clavier branché plus tard est repris tout seul.

Avec l'option administrateur, ce démarrage reste sans droits et sans demande : les obtenir passe par un clic
droit sur l'icône. Une tâche planifiée l'éviterait, mais n'est pas faite.

## Droits administrateur

Option désactivée par défaut, utile pour les jeux lancés en administrateur. Ce que PlagniDeck ouvre ou
exécute passe alors par le Bureau de Windows et garde des droits ordinaires ; si c'est impossible,
rien n'est lancé.

## Ajouter une famille d'actions

Une classe `Etape` et son type JSON dans `Modele.cs`, son exécution dans `Moteur.cs`, son éditeur dans
`MainWindow.xaml`, une ligne dans `Famille.Toutes` (`Dessin.cs`). Si des profils s'importent un jour :
montrer les commandes qu'ils contiennent et demander l'accord avant de les activer.

## Commandes

```powershell
dotnet test                                   # essais sans effet sur l'ordinateur
$env:KEYBRAD_REEL=1; dotnet test              # en plus : vraie touche F24 simulée, sortie audio ouverte
dotnet publish src/KeyBrad.App -c Release -o dist/KeyBrad
.\installeur\construire.ps1                    # installeur avec .NET dedans, dans dist\installeur ; -Essai : sans droits ni claviers
KeyBrad.exe --quitter                         # ferme PlagniDeck proprement, et attend
KeyBrad.exe --donnees <dossier>               # réglages jetables
KeyBrad.exe --donnees <dossier> --captures <dossier>   # images de l'interface, sans fenêtre visible
$env:KEYBRAD_PHOTOS="soundboard"                      # seulement la soundboard : quelques secondes, et clics.txt
$env:KEYBRAD_PHOTOS="assistant"                       # l'assistant de démarrage, claviers inventés, et assistant.txt
$env:KEYBRAD_PHOTOS="saut"                            # la durée du saut dans un titre, écrite dans le vrai champ, et saut.txt
KeyBrad.Pilote.exe etat                       # état du clavier, en lecture seule
KeyBrad.Pilote.exe simuler <interface> <clavier pour écrire>   # vérifie tout sans rien modifier
```

Réglages : `%APPDATA%\KeyBrad\reglages.json`, avec la version précédente en `.bak`. L'application s'appelait
Pupitre : au premier lancement, les réglages de `%APPDATA%\Pupitre` sont copiés, l'ancien dossier reste intact.

## Installeur

`installeur/construire.ps1` (Inno Setup 6) fabrique `dist/installeur/PlagniDeck-Setup-<version>.exe`, avec .NET dedans, dans
Program Files. Une mise à jour ferme PlagniDeck proprement. La désinstallation rend d'abord les claviers à Windows ; si un seul ne
peut pas l'être, elle s'arrête sans rien effacer. Les réglages sont gardés, sauf demande contraire. Il n'est pas signé.

## Mises à jour

La copie posée par l'installeur demande `https://plagnito.com/downloads/keybrad/installer.json` (version, taille, SHA-256) une
minute après son lancement, puis toutes les six heures, et télécharge `installer` à côté. Une copie lancée d'un autre dossier ne se met pas à
jour. Le fichier n'est ouvert que s'il porte la signature ECDSA de PlagniDeck, collée à sa fin par `construire.ps1`, et si la version
lue dedans est bien plus récente. Sans droits administrateur, Windows demande l'accord ; avec, l'installation se fait seule après
dix minutes sans appui, fenêtre fermée. La clé secrète est dans `~/.keybrad/signature.pem`, hors du dépôt : **en garder une copie**.

## Limites connues

- Extensions : l'état (en direct, micro coupé, lecture) ne s'affiche pas sur la touche.
- Euro Truck Simulator 2 accepte F13 à F24 (essayé en jeu). Les touches « Rare » n'ont été confirmées dans aucun jeu.
- Les touches simulées peuvent être ignorées, ou mal vues, par les jeux à protection anti-triche.
- Elles n'atteignent pas une application lancée en administrateur si PlagniDeck ne l'est pas.
- Les sons sortent sur une sortie audio, pas dans le micro : pour la vocale, passer par Voicemod.
- Les lettres sont lues sur le clavier (version française, allemande ou britannique) ; la version US, à 78 touches, n'est pas dessinée.
- La touche Fn ne peut pas recevoir d'action ; avec ou sans Fn, une touche compte comme la même.
- Clavier réservé pour une prise USB donnée.

## Langues

Français et anglais, choisis dans « Clavier et réglages » ou d'après Windows. Le texte français du code est la clé : `Tr("…")`, `TrF($"… {x}")`
pour un texte à trous, `{l:T '…'}` dans une fenêtre, et l'anglais dans `src/KeyBrad.Core/en.json`. `TestsLangue` rougit si un texte n'a pas
sa traduction ou n'est pas passé par là. Contrôler aussi les écrans : `--captures <dossier> --langue en`, avec un dossier `--donnees` jetable.
Les noms et commandes d'un preset restent dans la langue de son auteur.

