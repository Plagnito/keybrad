# PlagniDeck

[Français](README.fr.md)

**Turn a second, ordinary USB keyboard into an action pad on Windows.** Each key can send a shortcut, type text, send an image, play a sound, open an app, control your music, or run several of these in a row. The keyboard you type on does not change.

![PlagniDeck open on the F5 key, which plays a sound, then sends a shortcut](docs/images/touche-en.webp)

[Download for Windows](https://plagnito.com/en/plagnideck) · [Help](https://docu.plagnito.com/plagnideck-en) · No account, no telemetry

PlagniDeck was called **KeyBrad** up to version 0.35. It is the same app: your settings are kept, and the program file keeps its old name.

> **You need two keyboards.** Always keep one for typing, including your password on the Windows sign-in screen.

## What it does

- **Shortcuts, text, sounds, apps and websites**, one action per key, or several chained.
- **Images and GIFs** sent with one key into the open conversation, in Discord or elsewhere. Whatever you had copied is put back afterwards.
- **Extra keys for games**: the second keyboard can send keys your main one does not have, F13 to F24 and more.
- **Profiles**, which can follow the game or the program in front.
- **Presets**: ready-made profiles for Discord, VLC, Euro Truck Simulator 2 and others.
- **OBS Studio and Sillon**, controlled directly, even from behind a full-screen game.
- **Three presses per key**: tap, long and double, each with its own actions.
- **A cheat sheet**: one key shows the keyboard and its actions over your game, without taking the mouse or keyboard from it.
- **A soundboard**: one key, one sound, that your friends hear with your voice in Discord or in a game. You can import your Voicemod sounds. You give a sound to a key of a profile, from the soundboard or from the key, and it plays whether the soundboard is on screen or not. Favorites, categories and search keep them tidy.
- **Any keyboard shape**: press its keys one by one and PlagniDeck draws it.

## What it changes on your computer

A program that reads a keyboard should tell you exactly what it does.

- When you reserve a keyboard, PlagniDeck gives its main keys to **WinUSB**, a Microsoft driver already in Windows. It installs no driver of its own and adds no certificate.
- Administrator rights are requested only for that step, by a small separate program: [`src/KeyBrad.Pilote`](src/KeyBrad.Pilote).
- It keeps no history of your keystrokes and sends none. It contacts only `plagnito.com`, for updates and for the preset catalogue when you open it.
- The **Soundboard** extension, off by default, listens to your microphone while it is enabled and sends your voice and the sounds into **VB-CABLE**, a free virtual audio cable by VB-Audio. PlagniDeck does not include it: on request, it downloads it from vb-audio.com and runs its installer only if VB-Audio signed it.
- You can undo everything: in the app, from the Start menu, by uninstalling, or [by hand](RETOUR-EN-ARRIERE.md#give-the-keyboard-back-to-windows).

The installer has no paid certificate, so Windows shows "Unknown publisher". Updates carry their own signature, which PlagniDeck checks before opening them.

## Limits

- Keyboards that share a wireless receiver with a mouse, and Corsair keyboards, are refused.
- Six keys at a time, besides Shift, Ctrl, Alt and Windows.
- Anti-cheat systems may ignore simulated keys, or forbid them. Check the rules of your game.
- The soundboard needs PlagniDeck to stay open: when it closes, others no longer hear your voice through "CABLE Output". Sounds that Voicemod protects cannot be imported, and imported ones lose their names.
- Letters are drawn as US or British QWERTY, German QWERTZ or French AZERTY; other languages can rename each key by hand.

## Building it

You need Windows and the .NET 10 SDK. There are no other dependencies, apart from the test tools.

```powershell
dotnet test
dotnet run --project src/KeyBrad.App
```

The tests change nothing on your computer. The code and its comments are in French; the interface is in French and English. [`docs/TECHNIQUE.md`](docs/TECHNIQUE.md) explains how it all works, in French. To contribute, see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

Copyright (C) 2026 Plagnito.

PlagniDeck is free software, under the [GNU General Public License, version 3](LICENSE) or any later version. You can use, study, change and share it. If you distribute a modified version, share its source code under the same license. It comes with no warranty.

Please give modified versions another name, so that nobody mistakes them for this one.

The files in [`presets`](presets) are under [CC0](presets/LICENSE): reuse them however you like.

PlagniDeck is not affiliated with Microsoft, Elgato, Discord, OBS Studio, VideoLAN or SCS Software.
