# Contributing

Issues and pull requests are welcome, in English or French.

- **Keyboard not working?** Say its brand and model, and what PlagniDeck displays. No serial numbers, please.
- **Before a large change**, open an issue first, so that we agree on the direction.
- **Run `dotnet test`** before sending a pull request. The tests change nothing on your computer.
- **Interface text** is written in French in the code, through `Tr("…")`, and translated in `src/KeyBrad.Core/en.json`. A test fails if a text has no translation.
- **Never test a driver change on your only keyboard.** Keep another one plugged in.

By contributing, you agree that your work is published under the license of this project: GPL-3.0 or later, and CC0 for presets.

---

# Contribuer

Les tickets et les pull requests sont les bienvenus, en français ou en anglais. Lancez `dotnet test` avant d'envoyer une modification, et ouvrez d'abord un ticket si elle est importante. N'essayez jamais un changement de pilote sur votre seul clavier. Votre contribution est publiée sous la licence du projet : GPL-3.0 ou ultérieure, et CC0 pour les presets.
