# PlagniDeck

[English](README.md)

**Un second clavier USB ordinaire devient un pavé d'actions sous Windows.** Chaque touche peut envoyer un raccourci, écrire un texte, envoyer une image, jouer un son, ouvrir une application, piloter la musique, ou enchaîner plusieurs de ces actions. Le clavier qui sert à écrire ne change pas.

![PlagniDeck ouvert sur la touche F5, qui joue un son puis envoie un raccourci](docs/images/touche.webp)

[Télécharger pour Windows](https://plagnito.com/plagnideck) · [Aide](https://docu.plagnito.com/plagnideck) · Sans compte, sans télémétrie

PlagniDeck s'appelait **KeyBrad** jusqu'à la version 0.35. C'est la même application : vos réglages sont conservés, et le programme garde son ancien nom de fichier.

> **Il vous faut deux claviers.** Gardez-en toujours un pour écrire, y compris votre mot de passe à l'écran de connexion de Windows.

## Ce qu'il fait

- **Raccourcis, textes, sons, applications et sites**, une action par touche, ou plusieurs à la suite.
- **Des images et des GIF** envoyés d'une touche dans la conversation ouverte, sur Discord ou ailleurs. Ce que vous aviez copié est remis ensuite.
- **Des touches en plus pour les jeux** : le second clavier peut envoyer des touches que le premier n'a pas, F13 à F24 et d'autres.
- **Des profils**, qui peuvent suivre le jeu ou le logiciel au premier plan.
- **Des presets** : des profils tout faits pour Discord, VLC, Euro Truck Simulator 2 et d'autres.
- **OBS Studio et Sillon**, commandés directement, même derrière un jeu en plein écran.
- **Trois appuis par touche** : court, long et double, chacun avec ses actions.
- **Une antisèche** : une touche montre le clavier et ses actions par-dessus le jeu, sans lui prendre la souris ni le clavier.
- **Une soundboard** : une touche, un son, que vos amis entendent avec votre voix dans Discord ou en jeu. Vos sons de Voicemod s'importent. Un son se donne à une touche d'un profil, depuis la soundboard ou depuis la touche, et joue que la soundboard soit à l'écran ou non. Favoris, catégories et recherche pour s'y retrouver.
- **Toutes les formes de clavier** : appuyez sur ses touches une par une, et PlagniDeck le dessine.

## Ce qu'il change sur votre ordinateur

Un programme qui lit un clavier doit dire exactement ce qu'il fait.

- Quand vous réservez un clavier, PlagniDeck confie ses touches principales à **WinUSB**, un pilote de Microsoft déjà présent dans Windows. Il n'installe aucun pilote à lui et n'ajoute aucun certificat.
- Les droits administrateur ne sont demandés que pour cette étape, par un petit programme à part : [`src/KeyBrad.Pilote`](src/KeyBrad.Pilote).
- Il ne garde aucun historique de vos frappes et n'en envoie aucune. Il ne contacte que `plagnito.com`, pour les mises à jour, et pour le catalogue de presets quand vous l'ouvrez.
- L'extension **Soundboard**, coupée au départ, écoute votre micro tant qu'elle est activée et envoie votre voix et les sons dans **VB-CABLE**, un câble audio virtuel gratuit de VB-Audio. PlagniDeck ne le contient pas : à votre demande, il le télécharge sur vb-audio.com et ne lance son installation que si VB-Audio l'a signée.
- Tout se défait : dans l'application, depuis le menu Démarrer, en désinstallant, ou [à la main](RETOUR-EN-ARRIERE.md).

L'installeur n'a pas de certificat payant, donc Windows affiche « éditeur inconnu ». Les mises à jour portent leur propre signature, que PlagniDeck vérifie avant de les ouvrir.

## Les limites

- Les claviers qui partagent un récepteur sans fil avec une souris, et les Corsair, sont refusés.
- Six touches à la fois, en plus de Maj, Ctrl, Alt et Windows.
- Les protections anti-triche peuvent ignorer les touches simulées, ou les interdire. Lisez les règles de votre jeu.
- La soundboard demande que PlagniDeck reste ouvert : fermé, les autres n'entendent plus votre voix par « CABLE Output ». Les sons que Voicemod protège ne s'importent pas, et ceux qui s'importent perdent leur nom.
- Les lettres sont dessinées en AZERTY français, QWERTZ allemand, QWERTY britannique ou américain ; pour une autre langue, chaque touche se renomme à la main.

## Le compiler

Il faut Windows et le SDK .NET 10. Il n'y a pas d'autre dépendance, à part les outils d'essai.

```powershell
dotnet test
dotnet run --project src/KeyBrad.App
```

Les essais ne changent rien sur l'ordinateur. Le code et ses commentaires sont en français. [`docs/TECHNIQUE.md`](docs/TECHNIQUE.md) explique le fonctionnement. Pour contribuer, voir [CONTRIBUTING.md](CONTRIBUTING.md).

## Licence

Copyright (C) 2026 Plagnito.

PlagniDeck est un logiciel libre, sous [licence publique générale GNU, version 3](LICENSE) ou toute version ultérieure. Vous pouvez l'utiliser, l'étudier, le modifier et le partager. Si vous distribuez une version modifiée, partagez son code source sous la même licence. Il est fourni sans aucune garantie.

Donnez un autre nom aux versions modifiées, pour que personne ne les confonde avec celle-ci.

Les fichiers du dossier [`presets`](presets) sont sous [CC0](presets/LICENSE) : reprenez-les librement.

PlagniDeck n'est lié ni à Microsoft, ni à Elgato, Discord, OBS Studio, VideoLAN ou SCS Software.
