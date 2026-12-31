# Rendre le clavier à Windows

*English version [below](#give-the-keyboard-back-to-windows).*

Quand un clavier est « réservé », il n'écrit plus nulle part : seul PlagniDeck le lit. Trois façons de
revenir au clavier normal, de la plus simple à la plus manuelle.

## 1. Depuis PlagniDeck

Bouton de l'état du clavier (en haut à droite) → **Rendre le clavier à Windows…** → accepter la
demande de Windows.

## 2. Sans ouvrir PlagniDeck

Double-cliquer sur **Rendre le clavier a Windows.cmd**, dans le dossier de PlagniDeck, puis accepter la
demande de Windows.

## 3. À la main, sans aucun fichier de PlagniDeck

1. Clic droit sur le bouton Démarrer → **Gestionnaire de périphériques**.
2. Ouvrir **Périphériques de bus USB** (« Universal Serial Bus devices »).
3. Clic droit sur **Périphérique WinUsb** → **Propriétés** → onglet **Détails** → propriété
   **ID compatibles**. Continuer seulement si l'on lit `USB\Class_03&SubClass_01&Prot_01` : c'est un
   clavier. Un téléphone ou un autre appareil peut aussi s'appeler WinUsb : ne pas y toucher.
4. Clic droit sur ce même périphérique → **Désinstaller l'appareil**.
5. Menu **Action** → **Rechercher les modifications sur le matériel**, ou débrancher et rebrancher
   le clavier.

Windows remet alors son propre pilote de clavier.

Sur un clavier de jeu, PlagniDeck a pu couper aussi ses claviers annexes, qui servent à tenir plus de six
touches à la fois. Sans eux, il écrit déjà normalement. Pour les remettre : menu **Affichage** →
**Périphériques par connexion**, ouvrir ce clavier, puis désinstaller de la même façon ses **Périphériques
conformes aux Périphériques d'interface utilisateur (HID)** dont les **ID compatibles** contiennent
`HID_DEVICE_SYSTEM_KEYBOARD`, et refaire l'étape 5.

## Ce qui est changé, exactement

- Une seule interface USB : les touches principales (`MI_00`) du clavier choisi. PlagniDeck refuse de réserver
  ses autres interfaces, l'appareil entier, les concentrateurs, les souris, les claviers Corsair et celui gardé pour écrire.
- Son pilote passe de `HidUsb` à `WinUSB`, tous deux fournis par Microsoft avec Windows.
- Une valeur `DeviceInterfaceGUIDs` est ajoutée à la fiche de cette interface dans le registre, pour
  que PlagniDeck la retrouve. Elle est effacée au retour en arrière.

- Si le clavier a des claviers annexes dans une autre partie (`MI_01`…), leur pilote passe de `kbdhid` au pilote
  neutre `HID_DEVICE` d'`input.inf`, fourni par Windows, et une valeur `KeyBradAnnexe` les marque. Les touches
  multimédia et une éventuelle souris de cette partie ne changent pas.

La réservation vaut pour la prise USB où le clavier est branché. Sur une autre prise, Windows le
traite comme un clavier neuf, donc normal.

# Give the keyboard back to Windows

When a keyboard is "reserved", it no longer types anywhere: only PlagniDeck reads it. There are three ways to go
back to a normal keyboard, from the simplest to the most manual.

## 1. From PlagniDeck

Keyboard and settings button (the gear, at the top right) → **Give the keyboard back to Windows…** → accept the
Windows request.

## 2. Without opening PlagniDeck

Double-click **Rendre le clavier a Windows.cmd**, in the PlagniDeck folder, then accept the Windows request.

## 3. By hand, without any PlagniDeck file

1. Right-click the Start button → **Device Manager**.
2. Open **Universal Serial Bus devices**.
3. Right-click **WinUsb Device** → **Properties** → **Details** tab → **Compatible Ids** property. Carry on only
   if it says `USB\Class_03&SubClass_01&Prot_01`: that is a keyboard. A phone or another device can also be called
   WinUsb: leave it alone.
4. Right-click that same device → **Uninstall device**.
5. **Action** menu → **Scan for hardware changes**, or unplug the keyboard and plug it back in.

Windows then puts its own keyboard driver back.

On a gaming keyboard, PlagniDeck may also have turned off its additional keyboards, used to hold more than six keys
at once. Without them, it already types normally. To put them back: **View** menu → **Devices by connection**, open
this keyboard, then uninstall in the same way its **HID-compliant devices** whose **Compatible Ids** contain
`HID_DEVICE_SYSTEM_KEYBOARD`, and repeat step 5.

## What exactly is changed

- A single USB interface: the main keys (`MI_00`) of the chosen keyboard. PlagniDeck refuses to reserve its other
  interfaces, the whole device, hubs, mice, Corsair keyboards and the keyboard kept for typing.
- Its driver goes from `HidUsb` to `WinUSB`, both supplied by Microsoft with Windows.
- A `DeviceInterfaceGUIDs` value is added to this interface in the registry, so that PlagniDeck can find it. It is
  erased when you go back.
- If the keyboard has additional keyboards in another part (`MI_01`…), their driver goes from `kbdhid` to the neutral
  `HID_DEVICE` driver of `input.inf`, supplied by Windows, and a `KeyBradAnnexe` value marks them. Media keys and any
  mouse in that part do not change.

The reservation applies to the USB port the keyboard is plugged into. On another port, Windows treats it as a new
keyboard, so a normal one.
