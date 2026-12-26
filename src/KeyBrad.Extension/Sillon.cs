using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KeyBrad.Relais;

/// <summary>
/// Sillon, par la télécommande qu'il offre déjà au téléphone. Toujours sur cet ordinateur : l'adresse n'est pas réglable.
/// Son serveur range la commande dans une file, et sa fenêtre l'exécute : sans fenêtre, rien ne jouerait.
/// </summary>
public sealed partial class Sillon : IApplication
{
    /// <summary>La télécommande de Sillon n'en prend pas davantage.</summary>
    internal const int TitresMax = 500;
    /// <summary>Une touche réglée dans une langue doit marcher dans l'autre.</summary>
    private static bool EstAimes(string? nom) => nom is "Titres likés" or "Liked tracks";
    private static bool EstTout(string? nom) => nom is "Toute la bibliothèque" or "The whole library";
    private static bool EstWindows(string? nom) => nom is "Sortie de Windows" or "Windows output";
    private static bool EstEteint(string? nom) => nom is "Égaliseur éteint" or "Equalizer off";
    private static bool EstFin(string? nom) => nom is "Fin du titre" or "End of track";
    /// <summary>Du silence au maximum, le curseur de Sillon couvre 40 dB.</summary>
    private const double Dynamique = 40, Cran = .1;
    /// <summary>Le temps que sa fenêtre obéisse et raconte ce qu'elle joue.</summary>
    internal static TimeSpan Effet { get; set; } = TimeSpan.FromSeconds(1.5);
    /// <summary>Le temps que sa fenêtre s'ouvre et lise la bibliothèque. Reste sous le délai que KeyBrad laisse à une extension.</summary>
    internal static TimeSpan Ouverture { get; set; } = TimeSpan.FromSeconds(13);

    // Ni relais, ni redirection : une réponse ne peut pas nous envoyer ailleurs.
    private readonly HttpClient _web = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { MaxResponseContentBufferSize = 64 << 20 };
    private Dictionary<string, string> _titres = [];
    private string _adresse = "";

    public Sillon() => Regler(8765, "");
    public void Regler(int port, string secret) => _adresse = $"http://127.0.0.1:{(port is > 0 and < 65536 ? port : 8765)}";

    /// <param name="Nom">« Titre, Artiste » ; vide si ce Sillon ne le dit pas.</param>
    /// <param name="Radio">La radio en cours : elle joue à part, <paramref name="Titre"/> est alors le dernier titre d'avant.</param>
    /// <param name="Curseur">Volume en %, plus de 100 quand l'amplification est permise.</param>
    /// <param name="Ordres">Ce que comprend la fenêtre ouverte. Un Sillon d'avant la 1.68 n'en dit rien et ignorerait l'ordre en silence.</param>
    private sealed record Lecteur(bool Ouvert, string Titre, bool Joue, double? Volume, string Nom, string? Radio, string Morceau, int? Curseur, int Maximum,
        bool? Muet, bool? Limiteur, bool? Aleatoire, string? Repetition, bool Veille, bool? Pret, bool? Ecarte,
        (string Cle, string Nom)[] Sorties, string Sortie, (string Cle, string Nom)[] Egaliseurs, string Egaliseur, HashSet<string> Ordres)
    {
        public bool Comprend(string ordre) => Ordres.Contains(ordre);
    }

    public async Task<string> Etat(CancellationToken arret)
    {
        var p = await Demander("/api/ping", null, arret);
        if ((string?)p["name"] is not ("Sillon" or "Echo Music")) throw new Echec(Tr("un autre programme que Sillon répond sur ce port"));
        return TrF($"Connecté à Sillon {(string?)p["version"]}") + ((await Lire(arret)).Ouvert ? "" : Tr(", mais sa fenêtre est fermée : ouvrez-la pour écouter"));
    }

    public async Task<string> Executer(string commande, string valeur, CancellationToken arret)
    {
        if (commande == "overlay") return await Overlay(arret);
        var avant = await Lire(arret);
        if (commande == "ouvrir")
        {
            if (avant.Ouvert) return Tr("Sillon est déjà ouvert");
            await Ouvrir(arret);
            return Tr("Sillon est ouvert");
        }
        var fermee = !avant.Ouvert;
        // Ce qui lance de la musique ouvre Sillon au besoin ; le reste n'aurait aucun sens sans rien qui joue.
        if (fermee && commande is not ("lecture" or "playlist" or "melanger" or "radio")) throw new Echec(Fermee);
        if (fermee) avant = await Ouvrir(arret);
        // Ouverte à l'instant : sa bibliothèque se lit encore, elle ne trouverait aucun titre.
        else if (avant.Pret == false) avant = await Attendre(x => x.Pret == true, Ouverture, arret);
        var dit = await Agir(commande, valeur, avant, arret);
        if (!fermee || (await Attendre(x => x.Joue, TimeSpan.FromSeconds(3), arret)).Joue) return dit;
        return dit + Tr(". Sillon attend un clic dans sa fenêtre : le navigateur retient le son d'une page qui vient de s'ouvrir");
    }

    private static string Fermee => Tr("la fenêtre de Sillon est fermée, rien ne peut jouer. Ouvrez-la, puis réessayez");

    private async Task<Lecteur> Ouvrir(CancellationToken arret)
    {
        // Un Sillon d'avant la 1.68 ne sait pas rouvrir sa fenêtre.
        try { await Demander("/api/remote/ouvrir", [], arret); }
        catch (Echec) { throw new Echec(Fermee); }
        var l = await Attendre(x => x.Ouvert && x.Pret == true, Ouverture, arret);
        return l.Ouvert && l.Pret == true ? l : throw new Echec(Tr("Sillon s'ouvre encore. Réessayez dans un instant"));
    }

    private async Task<string> Overlay(CancellationToken arret)
    {
        var e = await Demander("/api/overlay", null, arret);
        if ((bool?)e["supporte"] != true) throw new Echec(Tr("le Music Overlay de Sillon n'existe que sous Windows"));
        e = await Demander("/api/overlay", new() { ["actif"] = (bool?)e["actif"] != true }, arret);
        return (bool?)e["actif"] == true ? Tr("Music Overlay affiché") : Tr("Music Overlay caché");
    }

    private async Task<string> Agir(string commande, string valeur, Lecteur avant, CancellationToken arret)
    {
        switch (commande)
        {
            case "lecture":
            {
                // Au repos, une vraie touche reprend la dernière écoute, comme le bouton de Sillon.
                var a = await Envoyer(new() { ["action"] = "toggle", ["humain"] = true }, x => x.Joue != avant.Joue, arret);
                // Rien n'a bougé, ou pas encore : on ne prétend pas savoir.
                return a.Joue == avant.Joue ? Tr("Lecture ou pause") : a.Joue ? Tr("Lecture") + await Nommer(a, arret) : "Pause";
            }
            case "suivant" or "precedent":
            {
                if (avant.Radio is not null) throw new Echec(Tr("une radio joue : elle n'a ni titre suivant, ni titre précédent"));
                var a = await Envoyer(new() { ["action"] = commande == "suivant" ? "next" : "prev" }, x => x.Titre != avant.Titre, arret);
                return (commande == "suivant" ? Tr("Titre suivant") : Tr("Titre précédent")) + (a.Titre == avant.Titre ? "" : await Nommer(a, arret));
            }
            case "deplacer":
            {
                if (Secondes(valeur) is not { } pas) throw new Echec(Tr("aucun déplacement choisi"));
                if (avant.Radio is not null) throw new Echec(Tr("une radio joue : on ne peut pas s'y déplacer"));
                if (avant.Titre == "") throw new Echec(Tr("Sillon ne joue aucun titre"));
                Exiger(avant, "avancer");
                var a = await Envoyer(new() { ["action"] = "avancer", ["pas"] = pas }, null, arret);
                return TrF($"Déplacement : {valeur}") + await Nommer(a, arret);
            }
            case "plus" or "moins":
            {
                if (avant.Comprend("volumepas"))
                {
                    var bout = commande == "plus" ? avant.Maximum : 0;
                    if (avant.Curseur == bout && avant.Muet != true) return TrF($"Volume de Sillon : {bout} %") + (bout == 100 ? Tr(", le maximum. Sillon peut aller plus haut si vous l'y autorisez dans ses paramètres") : "");
                    var a = await Envoyer(new() { ["action"] = "volumepas", ["pas"] = commande == "plus" ? 10 : -10 }, x => x.Curseur != avant.Curseur || x.Muet != avant.Muet, arret);
                    // L'amplification passe par un réglage de son que le flux d'une radio n'emprunte pas.
                    return TrF($"Volume de Sillon : {a.Curseur} %") + (a.Radio is not null && a.Curseur > 100 ? Tr(", mais une radio ne dépasse pas 100 %") : "");
                }
                if (avant.Volume is not { } v) throw new Echec(Tr("Sillon n'a pas dit son volume"));
                var (gain, pourcent) = Regler(v, commande == "plus" ? Cran : -Cran);
                // Au-delà du maximum (son amplifié dans Sillon), la télécommande le ramènerait en arrière.
                if (gain is { } g) await Envoyer(new() { ["action"] = "volume", ["volume"] = g }, null, arret);
                return TrF($"Volume de Sillon : {pourcent} %");
            }
            case "muet":
            {
                var a = await Basculer(avant, "muet", x => x.Muet, arret);
                return a.Muet == true ? Tr("Sillon est muet") : Tr("Sillon n'est plus muet");
            }
            case "limiteur":
            {
                var a = await Basculer(avant, "limiteur", x => x.Limiteur, arret);
                return a.Limiteur == true ? Tr("Limiteur de Sillon activé") : Tr("Limiteur de Sillon désactivé");
            }
            case "sortie":
            {
                if (valeur == "") throw new Echec(Tr("aucune sortie audio choisie"));
                Exiger(avant, "sortie");
                var cle = EstWindows(valeur) ? "" : Cle(avant.Sorties, valeur) ?? throw new Echec(TrF($"Sillon ne voit pas la sortie « {valeur} ». Est-elle branchée ?"));
                var a = await Envoyer(new() { ["action"] = "sortie", ["cle"] = cle }, x => x.Sortie != avant.Sortie, arret);
                return a.Sortie == "" ? Tr("Sillon joue sur la sortie de Windows") : TrF($"Sillon joue sur : {a.Sorties.FirstOrDefault(s => s.Cle == a.Sortie).Nom ?? valeur}");
            }
            case "egaliseur":
            {
                if (valeur == "") throw new Echec(Tr("aucun réglage d'égaliseur choisi"));
                Exiger(avant, "egaliseur");
                var cle = EstEteint(valeur) ? "" : Cle(avant.Egaliseurs, valeur) ?? throw new Echec(TrF($"Sillon n'a pas de réglage d'égaliseur « {valeur} »"));
                var a = await Envoyer(new() { ["action"] = "egaliseur", ["cle"] = cle }, x => x.Egaliseur != avant.Egaliseur, arret);
                return a.Egaliseur == "" ? Tr("Égaliseur de Sillon éteint") : TrF($"Égaliseur de Sillon : {a.Egaliseurs.FirstOrDefault(s => s.Cle == a.Egaliseur).Nom ?? valeur}");
            }
            case "ecarter":
            {
                if (avant.Radio is not null) throw new Echec(Tr("une radio joue : son morceau n'est pas dans votre bibliothèque"));
                if (avant.Titre == "") throw new Echec(Tr("Sillon ne joue aucun titre"));
                var a = await Basculer(avant, "ecarter", x => x.Ecarte, arret);
                return (a.Ecarte == true ? Tr("Ne sera plus proposé") : Tr("Pourra de nouveau être proposé")) + await Nommer(avant, arret);
            }
            case "aleatoire":
            {
                var a = await Basculer(avant, "aleatoire", x => x.Aleatoire, arret);
                return a.Aleatoire == true ? Tr("Lecture aléatoire activée") : Tr("Lecture aléatoire désactivée");
            }
            case "repeter":
            {
                var a = await Basculer(avant, "repeter", x => x.Repetition, arret);
                return a.Repetition switch { "all" => Tr("Répétition de la file"), "one" => Tr("Répétition du titre"), _ => Tr("Répétition désactivée") };
            }
            case "veille":
            {
                if (valeur == "") throw new Echec(Tr("aucune durée choisie"));
                Exiger(avant, "veille");
                if (avant.Veille)
                {
                    await Envoyer(new() { ["action"] = "veille", ["veille"] = 0 }, x => !x.Veille, arret);
                    return Tr("Minuterie de Sillon annulée");
                }
                if (EstFin(valeur))
                {
                    if (avant.Radio is not null) throw new Echec(Tr("une radio joue : elle n'a pas de fin, choisissez une durée"));
                    await Envoyer(new() { ["action"] = "veille", ["veille"] = "fin" }, x => x.Veille, arret);
                    return Tr("Sillon s'arrêtera à la fin du titre");
                }
                if (Secondes(valeur) is not { } s || s < 60) throw new Echec(Tr("aucune durée choisie"));
                await Envoyer(new() { ["action"] = "veille", ["veille"] = s / 60 }, x => x.Veille, arret);
                return TrF($"Sillon s'arrêtera dans {s / 60} min");
            }
            case "aimer":
            {
                if (avant.Radio is not null)
                {
                    // Le titre annoncé est celui d'avant la radio : c'est lui qu'on likait, sans le dire.
                    Exiger(avant, "aimer");
                    if (avant.Morceau == "") throw new Echec(Tr("cette radio n'a pas dit quel morceau passe"));
                    await Envoyer(new() { ["action"] = "aimer" }, null, arret);
                    return TrF($"Téléchargement demandé : {avant.Morceau}");
                }
                if (avant.Titre == "") throw new Echec(Tr("Sillon ne joue aucun titre"));
                var oui = (bool?)(await Demander("/api/likes/" + Uri.EscapeDataString(avant.Titre), [], arret))["liked"] == true;
                await Relire(avant, arret);
                return (oui ? Tr("Ajouté aux titres likés") : Tr("Retiré des titres likés")) + await Nommer(avant, arret);
            }
            case "ajouter":
            {
                if (valeur == "") throw new Echec(Tr("aucune playlist choisie"));
                if (avant.Radio is not null) throw new Echec(Tr("une radio joue : son morceau n'est pas dans votre bibliothèque"));
                if (avant.Titre == "") throw new Echec(Tr("Sillon ne joue aucun titre"));
                var p = await Playlist(valeur, arret);
                if (Ids(p["trackIds"]).Contains(avant.Titre)) return TrF($"Déjà dans « {valeur} »") + await Nommer(avant, arret);
                await Demander($"/api/playlists/{Uri.EscapeDataString((string?)p["id"] ?? "")}/tracks", new() { ["trackId"] = avant.Titre }, arret);
                await Relire(avant, arret);
                return TrF($"Ajouté à « {valeur} »") + await Nommer(avant, arret);
            }
            case "playlist" or "melanger":
            {
                if (valeur == "") throw new Echec(Tr("aucune playlist choisie"));
                var parListe = avant.Comprend("listeId");
                // La bibliothèque entière ne se télécharge que pour un Sillon qui ne saurait pas la retrouver seul.
                var (liste, ids) = parListe && EstTout(valeur) ? ("tout", []) : await Titres(valeur, arret);
                if (ids.Length == 0 && !(parListe && EstTout(valeur))) throw new Echec(EstTout(valeur) ? Tr("la bibliothèque de Sillon est vide") : TrF($"la playlist « {valeur} » est vide"));
                if (commande == "melanger") Random.Shared.Shuffle(ids);
                // Un Sillon récent prend la liste entière par son identifiant ; un ancien, ces titres-là.
                await Envoyer(new()
                {
                    ["action"] = "playlist", ["ids"] = new JsonArray([.. ids.Take(TitresMax).Select(i => (JsonNode)i)]), ["index"] = 0, ["source"] = valeur,
                    ["listeId"] = liste, ["hasard"] = commande == "melanger",
                }, null, arret);
                return (EstTout(valeur) ? Tr("Toute la bibliothèque") : TrF($"Playlist « {valeur} »")) + (commande == "melanger" ? Tr(" au hasard") : "");
            }
            case "radio":
            {
                if (valeur == "") throw new Echec(Tr("aucune radio choisie"));
                var id = (string?)(await Liste("/api/radios", "radios", arret)).FirstOrDefault(r => (string?)r["nom"] == valeur)?["id"] ?? throw new Echec(TrF($"Sillon n'a pas de radio « {valeur} »"));
                await Envoyer(new() { ["action"] = "radio", ["radioId"] = id }, null, arret);
                return avant.Radio == valeur ? TrF($"Radio « {valeur} » arrêtée") : TrF($"Radio « {valeur} »");
            }
            default: throw new Echec(Tr("commande inconnue de cette extension"));
        }
    }

    public async Task<IReadOnlyList<string>> Choix(string commande, CancellationToken arret) => commande switch
    {
        "playlist" or "melanger" => [Tr("Titres likés"), Tr("Toute la bibliothèque"), .. await Playlists(arret)],
        "ajouter" => await Playlists(arret),
        "sortie" => (await Proposer("sortie", arret)).Sorties is { Length: > 0 } sorties ? [Tr("Sortie de Windows"), .. sorties.Select(s => s.Nom).Distinct()]
            // Le navigateur les cache tant qu'on ne les a pas permises une fois.
            : throw new Echec(Tr("Sillon ne voit pas vos sorties audio. Autorisez-les dans Sillon : options de lecture, « Sortie audio »")),
        "egaliseur" => [.. (await Proposer("egaliseur", arret)).Egaliseurs.Select(s => s.Nom).Distinct(), Tr("Égaliseur éteint")],
        // Le signe et l'unité restent dans la valeur : c'est ce qui s'écrit sur la touche.
        "deplacer" => ["+ 10 s", "- 10 s", "+ 30 s", "- 30 s", "+ 1 min", "- 1 min", "+ 5 min", "- 5 min"],
        "veille" => ["15 min", "30 min", "45 min", "60 min", "90 min", Tr("Fin du titre")],
        "radio" => [.. (await Liste("/api/radios", "radios", arret)).Select(r => (string?)r["nom"] ?? "").Where(n => n != "").Distinct()],
        _ => [],
    };

    /// <summary>Un cran de plus ou de moins sur le curseur, qui n'est pas le volume lui-même.</summary>
    internal static (double? Gain, int Pourcent) Regler(double gain, double cran)
    {
        if (gain >= 1 && cran > 0) return (null, 100);
        var place = gain >= 1 ? 1 : gain <= 0 ? 0 : Math.Max(0, 1 + 20 * Math.Log10(gain) / Dynamique);
        place = Math.Clamp(Math.Round((place + cran) * 20) / 20, 0, 1);
        return (place <= 0 ? 0 : Math.Pow(10, (place - 1) * Dynamique / 20), (int)Math.Round(place * 100));
    }

    /// <summary>« + 30 s », « - 1 min », « 45 min » : des secondes, avec leur signe.</summary>
    internal static int? Secondes(string valeur)
    {
        var m = Duree().Match(valeur);
        if (!m.Success || !int.TryParse(m.Groups[2].Value, out var n) || n == 0) return null;
        n *= m.Groups[3].Value.StartsWith('m') ? 60 : 1;
        return n > 43200 ? null : m.Groups[1].Value is "-" or "−" ? -n : n;
    }
    [GeneratedRegex(@"^\s*([+\-−]?)\s*(\d{1,5})\s*(s|min|mn)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Duree();

    private async Task<IReadOnlyList<string>> Playlists(CancellationToken arret) =>
        [.. (await Liste("/api/playlists", "playlists", arret)).Select(p => (string?)p["name"] ?? "").Where(n => n != "" && !EstAimes(n) && !EstTout(n)).Distinct()];

    private async Task<JsonObject> Playlist(string nom, CancellationToken arret) =>
        (await Liste("/api/playlists", "playlists", arret)).FirstOrDefault(p => (string?)p["name"] == nom) ?? throw new Echec(TrF($"Sillon n'a pas de playlist « {nom} »"));

    private static IEnumerable<string> Ids(JsonNode? liste) => (liste as JsonArray ?? []).Select(x => (string?)x).OfType<string>();

    /// <summary>Le nom que Sillon donne à la liste, et ses titres.</summary>
    private async Task<(string Liste, string[] Titres)> Titres(string playlist, CancellationToken arret)
    {
        if (EstAimes(playlist)) return ("likes", [.. Ids((await Demander("/api/likes", null, arret))["likes"])]);
        if (EstTout(playlist)) return ("tout", [.. (await Liste("/api/library", "tracks", arret)).Select(t => (string?)t["id"]).OfType<string>()]);
        var p = await Playlist(playlist, arret);
        return ((string?)p["id"] ?? "", [.. Ids(p["trackIds"])]);
    }

    /// <summary>Le nom affiché, ou la clé : une touche réglée quand Sillon était dans l'autre langue marche encore.</summary>
    private static string? Cle((string Cle, string Nom)[] choix, string valeur) => choix.FirstOrDefault(c => c.Nom == valeur || c.Cle == valeur).Cle;

    /// <summary>Ces listes-là, seule la fenêtre de Sillon les connaît.</summary>
    private async Task<Lecteur> Proposer(string ordre, CancellationToken arret)
    {
        var l = await Lire(arret);
        if (!l.Ouvert) throw new Echec(Tr("la fenêtre de Sillon est fermée. Ouvrez-la pour voir la liste"));
        Exiger(l, ordre);
        return l;
    }

    private static (string, string)[] Paires(JsonNode? liste) => [.. (liste as JsonArray ?? []).OfType<JsonObject>().Select(x => ((string?)x["cle"] ?? "", (string?)x["nom"] ?? "")).Where(x => x.Item2 != "")];

    private static void Exiger(Lecteur l, string ordre)
    {
        if (!l.Comprend(ordre)) throw new Echec(Tr("ce Sillon ne connaît pas cette demande. Mettez-le à jour"));
    }

    /// <summary>Envoie un ordre qui change un réglage, et attend que la fenêtre dise lequel.</summary>
    private async Task<Lecteur> Basculer<T>(Lecteur avant, string ordre, Func<Lecteur, T> lire, CancellationToken arret)
    {
        Exiger(avant, ordre);
        var a = await Envoyer(new() { ["action"] = ordre }, x => !Equals(lire(x), lire(avant)), arret);
        return Equals(lire(a), lire(avant)) ? throw new Echec(Tr("Sillon n'a pas réagi")) : a;
    }

    /// <summary>La fenêtre de Sillon garde ses likes et ses playlists en mémoire : sans cela, elle montrerait encore l'ancien cœur.</summary>
    private async Task Relire(Lecteur l, CancellationToken arret)
    {
        if (l.Comprend("relire")) await Demander("/api/remote/cmd", new() { ["action"] = "relire" }, arret);
    }

    /// <summary>« : Titre, Artiste », ou rien si Sillon ne sait pas : le nom n'est qu'un confort.</summary>
    private async Task<string> Nommer(Lecteur l, CancellationToken arret)
    {
        if (l.Radio is not null) return Tr(" : ") + l.Radio;
        if (l.Titre == "") return "";
        if (l.Nom != "") return Tr(" : ") + l.Nom;
        // Un Sillon d'avant la 1.68 : il faut chercher le nom dans toute sa bibliothèque.
        if (!_titres.ContainsKey(l.Titre))
            try { _titres = (await Liste("/api/library", "tracks", arret)).GroupBy(t => (string?)t["id"] ?? "").ToDictionary(g => g.Key, g => Nom(g.First(), "title", "artist")); }
            catch (Echec) { return ""; }
        return _titres.GetValueOrDefault(l.Titre) is { Length: > 0 } n ? Tr(" : ") + n : "";
    }

    private static string Nom(JsonObject? t, string titre, string artiste) => (string?)t?[titre] is { Length: > 0 } n ? n + ((string?)t[artiste] is { Length: > 0 } a ? ", " + a : "") : "";

    // ---------- La télécommande ----------

    private async Task<Lecteur> Lire(CancellationToken arret)
    {
        var r = await Demander("/api/remote/state", null, arret);
        var e = r["etat"] as JsonObject;
        var radio = e?["radio"] as JsonObject;
        return new((bool?)r["vivant"] == true && e is not null, (string?)e?["trackId"] ?? "", (bool?)(radio is null ? e?["playing"] : radio["joue"]) == true, (double?)e?["volume"],
            Nom(e, "titre", "artiste"), radio is null ? null : (string?)radio["nom"] ?? "", Nom(radio, "titre", "artiste"),
            (int?)(double?)e?["curseur"], (int?)(double?)e?["curseurMax"] ?? 100, (bool?)e?["muet"], (bool?)e?["limiteur"], (bool?)e?["aleatoire"], (string?)e?["repetition"],
            e?["veille"] is JsonObject, (bool?)e?["pret"], (bool?)e?["ecarte"], Paires(e?["sorties"]), (string?)e?["sortie"] ?? "", Paires(e?["egaliseurs"]), (string?)e?["egaliseur"] ?? "", [.. Ids(e?["ordres"])]);
    }

    /// <param name="visible">À quoi reconnaître que c'est fait ; null : ne pas attendre.</param>
    private async Task<Lecteur> Envoyer(JsonObject commande, Func<Lecteur, bool>? visible, CancellationToken arret)
    {
        await Demander("/api/remote/cmd", commande, arret);
        return visible is null ? await Lire(arret) : await Attendre(visible, Effet, arret);
    }

    private async Task<Lecteur> Attendre(Func<Lecteur, bool> visible, TimeSpan delai, CancellationToken arret)
    {
        var l = await Lire(arret);
        for (var fin = Environment.TickCount64 + (long)delai.TotalMilliseconds; !visible(l) && Environment.TickCount64 < fin; l = await Lire(arret)) await Task.Delay(60, arret);
        return l;
    }

    private async Task<IEnumerable<JsonObject>> Liste(string chemin, string champ, CancellationToken arret) =>
        ((await Demander(chemin, null, arret))[champ] as JsonArray ?? []).OfType<JsonObject>();

    private async Task<JsonObject> Demander(string chemin, JsonObject? corps, CancellationToken arret)
    {
        try
        {
            using var r = corps is null ? await _web.GetAsync(_adresse + chemin, arret)
                : await _web.PostAsync(_adresse + chemin, new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json"), arret);
            if (r.StatusCode == HttpStatusCode.NotFound) throw new Echec(Tr("ce Sillon ne connaît pas cette demande. Mettez-le à jour"));
            if (!r.IsSuccessStatusCode) throw new Echec(TrF($"Sillon a refusé (erreur {(int)r.StatusCode})"));
            return JsonNode.Parse(await r.Content.ReadAsStringAsync(arret)) as JsonObject ?? throw new Echec(Tr("un autre programme que Sillon répond sur ce port"));
        }
        catch (HttpRequestException) { throw new Echec(Tr("Sillon ne répond pas. Ouvrez-le, puis réessayez")); }
        catch (JsonException) { throw new Echec(Tr("un autre programme que Sillon répond sur ce port")); }
    }

    public ValueTask DisposeAsync() { _web.Dispose(); return ValueTask.CompletedTask; }
}
