using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KeyBrad.Core;

/// <param name="Choix">Ce qu'il faut encore choisir (« Scène ») ; vide si la commande se suffit.</param>
public sealed record CommandeExtension(string Id, string Nom, int Picto, string Aide, string Choix = "")
{
    public string Icone => ((char)Picto).ToString();
    /// <summary>Le choix est un <see cref="KeyBrad.Core.Saut"/> : un sens et une durée libre, pas une liste.</summary>
    public bool Saute { get; init; }
}

/// <param name="Preparer">Ce qu'il faut régler une fois dans l'application.</param>
/// <param name="Port">Port habituel de l'application.</param>
/// <summary>
/// Du code qui relie KeyBrad à une application. Il tourne dans un processus à part, KeyBrad.Extension.exe, sans droits
/// d'administrateur. Il ne reçoit que la commande d'une touche réglée pour lui, jamais ce qui est tapé, et ne peut que
/// répondre : aucune demande ne remonte vers KeyBrad. Seules celles fournies avec KeyBrad existent.
/// Exception : une extension <see cref="Locale"/> tourne dans KeyBrad, car elle ne parle à aucune application.
/// </summary>
public sealed record Extension(string Id, string Nom, int Picto, string Description, string Preparer, int Port, IReadOnlyList<string> Acces, IReadOnlyList<string> Limites, IReadOnlyList<CommandeExtension> Commandes)
{
    public string Icone => ((char)Picto).ToString();
    /// <summary>L'application peut demander un mot de passe.</summary>
    public bool MotDePasse { get; init; }
    /// <summary>Elle vit dans KeyBrad même, sans autre programme ni connexion : la soundboard.</summary>
    public bool Locale { get; init; }
    public CommandeExtension? Trouver(string id) => Commandes.FirstOrDefault(c => c.Id == id);
}

public static class Extensions
{
    public static IReadOnlyList<Extension> Toutes { get; } =
    [
        new("obs", "OBS Studio", 0xE714, Tr("Change de scène, coupe un micro, lance l'enregistrement ou le direct, même quand OBS n'est pas devant."),
            Tr("Dans OBS : menu « Outils », « Paramètres du serveur WebSocket », cochez « Activer le serveur WebSocket », puis cliquez sur « Afficher les informations de connexion » et recopiez le mot de passe ici. Il faut OBS 28 ou plus récent."), 4455,
            [Tr("Se connecter à OBS, sur cet ordinateur seulement."), Tr("Changer de scène, couper une source audio, démarrer et arrêter l'enregistrement, le direct et la caméra virtuelle."), Tr("Lire la liste de vos scènes et de vos sources audio, pour vous les proposer.")],
            [Tr("Voir ce que vous tapez : elle reçoit seulement la commande de la touche."), Tr("Aller sur Internet."), Tr("Utiliser les droits d'administrateur, même si PlagniDeck les a.")],
            [
                new("scene", Tr("Changer de scène"), 0xE8B9, Tr("Passe à cette scène."), Tr("Scène")),
                new("muet", Tr("Couper ou rouvrir un micro"), 0xE720, Tr("Coupe ou rouvre cette source audio dans OBS."), Tr("Source audio")),
                new("enregistrer", Tr("Démarrer ou arrêter l'enregistrement"), 0xE7C8, Tr("Chaque appui démarre ou arrête l'enregistrement.")),
                new("pause", Tr("Mettre l'enregistrement en pause"), 0xE769, Tr("Met en pause l'enregistrement en cours, ou le reprend.")),
                new("replay", Tr("Garder les derniers instants"), 0xE81C, Tr("Enregistre les dernières secondes. Le tampon de relecture doit être démarré dans OBS.")),
                new("camera", Tr("Démarrer ou arrêter la caméra virtuelle"), 0xE722, Tr("Montre votre scène comme une webcam dans les autres logiciels.")),
                new("direct", Tr("Démarrer ou arrêter le direct"), 0xEC05, Tr("Attention : un seul appui suffit pour passer en direct devant tout le monde, ou pour couper.")),
            ]) { MotDePasse = true },
        new("sillon", "Sillon", 0xE8D6, Tr("Lance une playlist ou une radio, change de titre, règle le volume ou like ce qui passe, même quand Sillon n'est pas devant."),
            Tr("Ouvrez Sillon sur cet ordinateur : il n'y a rien d'autre à régler."), 8765,
            [Tr("Se connecter à Sillon, sur cet ordinateur seulement."), Tr("Lancer et mettre en pause la musique, changer de titre, régler le volume et le son, ajouter ou retirer un like, ajouter un titre à une playlist, ne plus en proposer un."), Tr("Ouvrir la fenêtre de Sillon, afficher ou cacher son Music Overlay."), Tr("Lire la liste de vos playlists, de vos radios, de vos titres, de vos sorties audio et de vos réglages d'égaliseur, pour vous les proposer et dire ce qui joue.")],
            [Tr("Voir ce que vous tapez : elle reçoit seulement la commande de la touche."), Tr("Aller sur Internet."), Tr("Utiliser les droits d'administrateur, même si PlagniDeck les a.")],
            [
                new("lecture", Tr("Lecture / pause"), 0xE768, Tr("Agit sur Sillon, quel que soit l'autre lecteur ouvert.")),
                new("suivant", Tr("Titre suivant"), 0xE893, Tr("Passe au titre suivant de la file.")),
                new("precedent", Tr("Titre précédent"), 0xE892, Tr("Revient au titre d'avant, ou au début de celui-ci.")),
                new("deplacer", Tr("Avancer ou reculer dans le titre"), 0xE916, Tr("Saute ce temps dans le titre en cours. Deux touches peuvent avoir deux durées différentes."), Tr("Déplacement")) { Saute = true },
                new("playlist", Tr("Lancer une playlist"), 0xE8FD, Tr("Joue cette playlist depuis le début."), Tr("Playlist")),
                new("melanger", Tr("Lancer une playlist au hasard"), 0xE8B1, Tr("Joue cette playlist dans un ordre différent à chaque appui."), Tr("Playlist")),
                new("radio", Tr("Lancer une radio"), 0xEC05, Tr("Lance cette radio. Un second appui l'arrête."), Tr("Radio")),
                new("aimer", Tr("Liker ou ne plus liker ce titre"), 0xEB51, Tr("Ajoute le titre en cours à vos titres likés, ou l'en retire. Pendant une radio, télécharge le morceau qui passe.")),
                new("ecarter", Tr("Ne plus proposer ce titre"), 0xE8E0, Tr("Sillon ne le jouera plus de lui-même, sans le supprimer. Un second appui annule.")),
                new("ajouter", Tr("Ajouter ce titre à une playlist"), 0xE710, Tr("Range le titre en cours dans cette playlist, une seule fois même si vous appuyez encore."), Tr("Playlist")),
                new("aleatoire", Tr("Lecture aléatoire"), 0xE8B1, Tr("Active ou désactive la lecture aléatoire de Sillon.")),
                new("repeter", Tr("Répéter"), 0xE8EE, Tr("Passe de la répétition de la file à celle du titre, puis à aucune.")),
                new("plus", Tr("Monter le volume de Sillon"), 0xE995, Tr("Sillon seulement : le volume de Windows ne change pas. Dépasse 100 % si vous l'avez autorisé dans les paramètres de Sillon : attention à vos oreilles.")),
                new("moins", Tr("Baisser le volume de Sillon"), 0xE993, Tr("Sillon seulement : le volume de Windows ne change pas.")),
                new("sortie", Tr("Changer de sortie audio"), 0xE7F6, Tr("Envoie la musique de Sillon dans ce casque ou ces enceintes. Un second appui revient à la sortie d'avant."), Tr("Sortie audio")),
                new("muet", Tr("Couper ou rétablir le son de Sillon"), 0xE74F, Tr("La musique continue sans bruit. Le son des autres logiciels ne change pas.")),
                new("limiteur", Tr("Activer ou désactiver le limiteur de sortie"), 0xE9D9, Tr("Le limiteur de Sillon rattrape les crêtes. Sans lui, le son peut saturer, surtout au-delà de 100 %.")),
                new("egaliseur", Tr("Choisir un réglage d'égaliseur"), 0xE9E9, Tr("Applique ce réglage de l'égaliseur de Sillon, les vôtres compris. Un second appui éteint l'égaliseur."), Tr("Égaliseur")),
                new("veille", Tr("Arrêter la musique plus tard"), 0xE708, Tr("Lance la minuterie de veille de Sillon. Un second appui l'annule."), Tr("Durée")),
                new("ouvrir", Tr("Ouvrir Sillon"), 0xE8A7, Tr("Rouvre sa fenêtre si vous l'avez fermée. Lecture, playlists et radios l'ouvrent aussi d'elles-mêmes.")),
                new("overlay", Tr("Afficher ou cacher le Music Overlay"), 0xE7F4, Tr("Le petit écran de Sillon, posé par-dessus les jeux.")),
            ]),
        new("soundboard", "Soundboard", 0xE7F5, Tr("Change PlagniDeck en soundboard : une touche, un son, que vos amis entendent avec votre voix dans Discord ou en jeu."),
            Tr("Pour que les autres entendent les sons, il faut un câble audio virtuel : VB-CABLE, gratuit. La soundboard propose de le télécharger depuis son site officiel. Dans Discord ou dans votre jeu, choisissez ensuite le micro « CABLE Output »."), 0,
            [Tr("Écouter votre micro tant qu'elle est activée, pour mélanger votre voix aux sons : Windows le signale par son icône de micro."), Tr("Envoyer votre voix et les sons dans le câble audio virtuel, qui sert de micro aux autres."), Tr("Copier dans le dossier de PlagniDeck les sons que vous ajoutez, y compris ceux que vous importez de Voicemod.")],
            [Tr("Enregistrer votre voix, ou l'envoyer ailleurs que dans le câble."), Tr("Aller sur Internet, sauf pour télécharger VB-CABLE quand vous le demandez."), Tr("Ouvrir les sons que Voicemod protège.")],
            [
                new("jouer", Tr("Jouer un son"), 0xE767, Tr("Joue ce son de la soundboard, même quand elle est fermée : les autres l'entendent avec votre voix."), Tr("Son")),
                new("mode", Tr("Ouvrir ou fermer la soundboard"), 0xE7F5, Tr("Passe du clavier à la soundboard, ou l'inverse.")),
                new("silence", Tr("Arrêter les sons"), 0xE71A, Tr("Coupe tous les sons, dans votre casque et dans le micro.")),
                new("micro", Tr("Couper ou rouvrir ma voix"), 0xE720, Tr("Les autres n'entendent plus votre voix, mais toujours les sons.")),
            ]) { Locale = true },
    ];
    public static Extension? Trouver(string? id) => Toutes.FirstOrDefault(x => x.Id == id);
}

/// <summary>Ce que l'utilisateur a accepté pour une extension.</summary>
public sealed class ReglageExtension
{
    public bool Active { get; set; }
    public int Port { get; set; }
    /// <summary>Mot de passe de l'application, chiffré par Windows pour ce compte.</summary>
    public string Secret { get; set; } = "";
}

/// <summary>L'extension a répondu non, ou n'a pas répondu.</summary>
public sealed class ExtensionEnEchec(string raison) : Exception(raison);

public interface IPont
{
    Task<string> Executer(string extension, string commande, string valeur);
}

/// <summary>Parle aux extensions actives. Une demande à la fois par extension, dans l'ordre des appuis.</summary>
/// <param name="reglage">Port et mot de passe en clair d'une extension active ; null si elle ne l'est pas.</param>
/// <param name="lancer">Démarre le processus de l'extension, à qui l'on donne le nom du tube. Réglable pour les essais.</param>
/// <param name="estLaNotre">Vérifie que c'est bien notre programme qui s'est connecté au tube.</param>
public sealed partial class PontExtensions(Func<string, (int Port, string Secret)?> reglage, Action<string, string>? lancer = null, Func<int, bool>? estLaNotre = null) : IPont, IDisposable
{
    public static string Programme { get; } = Path.Combine(AppContext.BaseDirectory, "KeyBrad.Extension.exe");
    // Large : juste après une mise à jour, l'antivirus examine le programme avant de le laisser partir.
    private static readonly TimeSpan Demarrage = TimeSpan.FromSeconds(20), Reponse = TimeSpan.FromSeconds(20); // Sillon peut avoir sa fenêtre à ouvrir

    /// <summary>Le programme de l'extension n'était plus là : la demande n'est pas partie, on peut la refaire.</summary>
    private sealed class NonPartie(Exception cause) : IOException(cause.Message, cause);

    private sealed class Liaison(NamedPipeServerStream tube) : IDisposable
    {
        private readonly StreamReader _lit = new(tube, new UTF8Encoding(false), false, 4096, true);
        private int _n;

        public async Task<JsonObject> Demander(JsonObject d)
        {
            d["n"] = ++_n;
            using var arret = new CancellationTokenSource(Reponse);
            try { await tube.WriteAsync(Encoding.UTF8.GetBytes(d.ToJsonString() + "\n"), arret.Token); }
            catch (IOException e) { throw new NonPartie(e); }
            var r = JsonNode.Parse(await _lit.ReadLineAsync(arret.Token) ?? throw new IOException(Tr("tube fermé")))!.AsObject();
            if ((int?)r["n"] != _n) throw new IOException(Tr("réponse à une autre demande"));
            return (bool?)r["ok"] == true ? r : throw new ExtensionEnEchec(Presets.Couper((string?)r["dit"], 200) is { Length: > 0 } t ? t : Tr("elle a échoué sans dire pourquoi"));
        }

        // Le tube fermé, le programme de l'extension s'arrête seul.
        public void Dispose() => tube.Dispose();
    }

    private sealed class Poste { public readonly SemaphoreSlim Tour = new(1); public Liaison? Lien; }

    private readonly Dictionary<string, Poste> _postes = Extensions.Toutes.ToDictionary(x => x.Id, _ => new Poste());
    private volatile bool _fini;

    public async Task<string> Executer(string extension, string commande, string valeur) =>
        Presets.Couper((string?)(await Demander(extension, () => new() { ["fait"] = "executer", ["commande"] = commande, ["valeur"] = valeur }))["dit"], 200);

    public async Task<string> Etat(string extension) => Presets.Couper((string?)(await Demander(extension, () => new() { ["fait"] = "etat" }))["dit"], 200);

    public async Task<IReadOnlyList<string>> Choix(string extension, string commande) =>
        [.. ((await Demander(extension, () => new() { ["fait"] = "choix", ["commande"] = commande }))["choix"] as JsonArray ?? [])
            .Select(x => x?.GetValueKind() == JsonValueKind.String ? (string?)x : null).OfType<string>().Where(x => x.Length is > 0 and <= 300).Take(500)];

    private async Task<JsonObject> Demander(string id, Func<JsonObject> demande)
    {
        if (!_postes.TryGetValue(id, out var p)) throw new ExtensionEnEchec(Tr("PlagniDeck n'a pas cette extension"));
        var nom = Extensions.Trouver(id)!.Nom;
        await p.Tour.WaitAsync();
        try
        {
            if (_fini) throw new ExtensionEnEchec(Tr("PlagniDeck se ferme"));
            if (reglage(id) is not { } r) throw new ExtensionEnEchec(TrF($"l'extension {nom} n'est pas activée. Bouton « + » des profils, puis « Extensions… »"));
            var neuf = p.Lien is null;
            try { return await (p.Lien ??= await Ouvrir(id, r)).Demander(demande()); }
            catch (NonPartie) when (!neuf)
            {
                // Le programme s'était arrêté entre deux appuis : on le relance une fois.
                Lacher(p);
                return await (p.Lien = await Ouvrir(id, r)).Demander(demande());
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            Lacher(p);
            throw new ExtensionEnEchec(TrF($"l'extension {nom} ne répond pas"));
        }
        finally { p.Tour.Release(); }
    }

    private async Task<Liaison> Ouvrir(string id, (int Port, string Secret) r)
    {
        var nom = "KeyBrad." + Guid.NewGuid().ToString("N");
        // Seul ce compte peut s'y connecter. Dit en toutes lettres : le tube d'un KeyBrad administrateur serait sinon fermé à l'extension, qui ne l'est pas.
        var droits = new PipeSecurity();
        droits.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        var tube = NamedPipeServerStreamAcl.Create(nom, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, droits);
        try
        {
            (lancer ?? Lancer)(id, nom);
            using var arret = new CancellationTokenSource(Demarrage);
            await tube.WaitForConnectionAsync(arret.Token);
            // Le mot de passe ne se donne qu'à notre programme.
            if (!GetNamedPipeClientProcessId(tube.SafePipeHandle, out var pid) || !(estLaNotre ?? EstLaNotre)(pid)) throw new IOException(Tr("un autre programme s'est connecté"));
            var l = new Liaison(tube);
            await l.Demander(new() { ["fait"] = "regler", ["port"] = r.Port, ["secret"] = r.Secret, ["langue"] = Langue.Code });
            return l;
        }
        catch { tube.Dispose(); throw; }
    }

    private static void Lancer(string id, string tube) => new LanceurWindows().Ouvrir(Programme, $"{id} {tube}");

    /// <summary>Le chemin vient du noyau : Process.MainModule lit la mémoire du programme, qui peut ne pas être prête s'il vient de démarrer.</summary>
    public static bool EstLaNotre(int pid)
    {
        using var p = OpenProcess(0x1000, false, pid);
        var chemin = new char[1024];
        var n = chemin.Length;
        return !p.IsInvalid && QueryFullProcessImageNameW(p, 0, chemin, ref n) && string.Equals(new string(chemin, 0, n), Programme, StringComparison.OrdinalIgnoreCase);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint acces, [MarshalAs(UnmanagedType.Bool)] bool heriter, int pid);
    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageNameW(SafeHandle processus, uint options, [Out] char[] chemin, ref int taille);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafeHandle tube, out int pid);

    private static void Lacher(Poste p) { p.Lien?.Dispose(); p.Lien = null; }

    /// <summary>Réglage changé ou extension coupée : son programme s'arrête, et repartira au besoin.</summary>
    public async Task Arreter(string id)
    {
        var p = _postes[id];
        await p.Tour.WaitAsync();
        try { Lacher(p); } finally { p.Tour.Release(); }
    }

    public void Dispose()
    {
        _fini = true;
        foreach (var p in _postes.Values) Lacher(p);
    }
}
