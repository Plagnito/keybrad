using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace KeyBrad.Core;

/// <summary>Un profil mis dans un fichier, pour le garder ou le donner.</summary>
public sealed class Preset
{
    public const string Signature = "keybrad-preset";
    public const int VersionActuelle = 1;

    public string Format { get; set; } = "";
    public int Version { get; set; } = VersionActuelle;
    /// <summary>Application visée, pour un catalogue commun à plusieurs.</summary>
    public string Application { get; set; } = "keybrad";
    public string Nom { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Plan et lettres du clavier d'origine : une indication, les touches étant désignées par leur place.</summary>
    public string Plan { get; set; } = "";
    public string Lettres { get; set; } = "";
    /// <summary>Jeu pour lequel il est fait, s'il y en a un ; sert à le retrouver sur le site.</summary>
    public string Jeu { get; set; } = "";
    /// <summary>Programmes qui mettront le profil en service, si l'utilisateur l'accepte.</summary>
    public List<string> Programmes { get; set; } = [];
    /// <summary>Clavier dessiné par son propriétaire : place et taille de chaque touche, en largeurs de touche. Pour l'image du site.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, double[]>? Forme { get; set; }
    /// <summary>Commandes nommées des logiciels qu'emploient ses touches.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<Logiciel>? Logiciels { get; set; }
    public Dictionary<string, Affectation> Touches { get; set; } = [];
}

/// <summary>Le fichier ne peut pas être importé ; le message est écrit pour l'utilisateur.</summary>
public sealed class PresetInvalide(string message) : Exception(message);

/// <summary>Ce qu'une action peut faire à l'ordinateur de celui qui l'importe.</summary>
public enum Risque { Aucun, ARegarder, Execute }

public static partial class Presets
{
    public const string Extension = ".keybrad";
    public const long TailleMax = 1_000_000;
    private const int EtapesMax = 100, TouchesMax = 250, LogicielsMax = 5;

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex Teinte();
    [GeneratedRegex("^[A-Za-z0-9]{1,12}$")] private static partial Regex Identifiant();

    // ---------- Ce qui se partage ----------

    public static bool EstSite(EtapeOuvrir o) =>
        Uri.TryCreate(Ouverture.Normaliser(o.Cible), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.Host != "";

    /// <summary>Dépend de cet ordinateur (fichiers, programmes) ou y exécute quelque chose.</summary>
    private static bool Local(Etape e) => e is EtapeSon or EtapeImage or EtapeCommande or EtapeExtension || e is EtapeOuvrir o && !EstSite(o);

    /// <param name="trouver">Où chercher les commandes d'un logiciel : celles d'un preset pas encore accepté ne sont pas connues.</param>
    public static Risque Evaluer(Etape e, Func<string, Logiciel?>? trouver = null) => e switch
    {
        // Passer en direct ou rouvrir un micro ne s'accepte pas sans le lire.
        // Une image enverrait un fichier de cet ordinateur à d'autres.
        EtapeCommande or EtapeSon or EtapeImage or EtapeExtension => Risque.Execute,
        EtapeOuvrir o => EstSite(o) ? Risque.ARegarder : Risque.Execute,
        // Win + R, un texte, Entrée : des touches suffisent à lancer un programme.
        EtapeRaccourci r when r.Win || r.Suite.Prepend(r.Vk).Any(v => v is 0x0D or 0x5B or 0x5C) => Risque.ARegarder,
        EtapeJeu j when (trouver ?? Logiciels.Trouver)(j.Jeu)?.Trouver(j.Commande) is { } c && (c.Mods.HasFlag(Modificateurs.Win) || c.Vk == 0x0D) => Risque.ARegarder,
        EtapeTexte t when t.Valider || t.Texte.Contains('\n') || t.Texte.Contains('\r') => Risque.ARegarder,
        _ => Risque.Aucun,
    };

    /// <summary>
    /// Une commande tapée au clavier : une fenêtre de Windows s'ouvre (Win + R, menu Démarrer), quelque chose y est écrit,
    /// puis Entrée. Chaque action prise seule n'est qu'à regarder ; ensemble, elles lancent ce qu'elles veulent.
    /// Rend chaque suite entière, de l'ouverture à la dernière Entrée.
    /// </summary>
    public static IEnumerable<IReadOnlyList<Etape>> Tapees(IEnumerable<Etape> etapes, Func<string, Logiciel?>? trouver = null)
    {
        var suite = new List<Etape>();
        var (ecrit, fin) = (false, 0);
        foreach (var e in etapes)
        {
            var (mods, touches) = e switch
            {
                EtapeRaccourci r => (r.Mods, r.Suite.Prepend(r.Vk).ToArray()),
                EtapeJeu j when (trouver ?? Logiciels.Trouver)(j.Jeu) is { } l && l.Resoudre(j) is { } t => (t.Mods, [t.Vk]), // la touche apprise compte aussi
                _ => (Modificateurs.Aucun, Array.Empty<ushort>()),
            };
            // Ctrl + Échap ouvre aussi le menu Démarrer.
            if (suite.Count == 0 && !(mods.HasFlag(Modificateurs.Win) || touches.Any(v => v is 0x5B or 0x5C) || mods.HasFlag(Modificateurs.Ctrl) && touches.Contains((ushort)0x1B))) continue;
            if (e is not (EtapeRaccourci or EtapeJeu or EtapeTexte or EtapePause)) continue;
            suite.Add(e);
            if (suite.Count == 1) continue;
            // Lettres et chiffres, pavé et ponctuation ; Ctrl + V colle ce qu'une action d'avant a pu copier.
            ecrit |= e is EtapeTexte { Texte: not "" } || (mods & ~Modificateurs.Maj) == 0 && touches.Any(v => v is >= 0x30 and <= 0x5A or >= 0x60 and <= 0x6F or >= 0xBA and <= 0xE2)
                || mods == Modificateurs.Ctrl && touches.Contains((ushort)0x56);
            if (ecrit && (touches.Contains((ushort)0x0D) || e is EtapeTexte x && (x.Valider || x.Texte.Contains('\n') || x.Texte.Contains('\r')))) fin = suite.Count;
        }
        if (fin > 0) yield return suite[..fin];
    }

    /// <summary>Le risque de chaque action d'une touche, en tenant compte de celles qui l'entourent.</summary>
    public static Func<Etape, Risque> Peser(Affectation a, Func<string, Logiciel?>? trouver = null)
    {
        var tapees = a.Listes.SelectMany(l => Tapees(l, trouver)).SelectMany(s => s).ToHashSet<Etape>(ReferenceEqualityComparer.Instance);
        return e => tapees.Contains(e) ? Risque.Execute : Evaluer(e, trouver);
    }

    /// <summary>Les commandes d'un preset pas encore accepté se lisent en lui.</summary>
    private static Func<string, Logiciel?> Dans(Preset p) => id => p.Logiciels?.Find(l => l.Id == id) ?? Logiciels.Trouver(id);

    /// <summary>Le contenu entier, sans abréger : c'est ce que l'on accepte.</summary>
    public static string Detailler(Etape e, Func<string, Logiciel?>? trouver = null) => e switch
    {
        EtapeTexte t => TrF($"Écrire « {t.Texte} »") + (t.Valider ? Tr(", puis Entrée") : ""),
        EtapeCommande c => Tr("Exécuter : ") + c.Ligne,
        EtapeOuvrir o => Tr("Ouvrir : ") + (EstSite(o) ? Ouverture.Normaliser(o.Cible) : (o.Cible + " " + o.Arguments).Trim()),
        EtapeSon s => Tr("Jouer : ") + s.Fichier,
        EtapeImage i => Tr("Envoyer le fichier : ") + i.Fichier + (i.Valider ? Tr(", puis Entrée") : ""),
        EtapeExtension x => $"{x.Resume} ({Extensions.Trouver(x.Extension)?.Nom})",
        EtapeJeu j when (trouver ?? Logiciels.Trouver)(j.Jeu) is { } x && x.Trouver(j.Commande) is { } c => x.ToucheDe(j.Commande) is not { } t ? $"{c.Nom} ({x.Nom})" : $"{c.Nom} ({TouchesWindows.Decrire(t.Mods, t.Vk)}, {x.Nom})",
        EtapeRaccourci { Maintenir: true } r => r.Resume + Tr(", tenu"),
        _ => e.Resume,
    };

    /// <summary>Ce qui lancerait une commande ou un programme, ou ouvrirait un fichier. Un site n'en fait pas partie.</summary>
    public static IEnumerable<(string Touche, Geste Geste, string Ligne)> Lancements(IReadOnlyDictionary<string, Affectation> touches, Func<string, Logiciel?>? trouver = null) =>
        from t in touches
        from g in Enum.GetValues<Geste>()
        from ligne in t.Value.Pour(g).Where(e => e is EtapeCommande || e is EtapeOuvrir o && !EstSite(o)).Select(e => Detailler(e, trouver))
            .Concat(Tapees(t.Value.Pour(g), trouver).Select(s => string.Join(" → ", s.Where(e => e is not EtapePause).Select(e => Detailler(e, trouver)))))
        select (t.Key, g, Lisible(ligne));

    /// <summary>Montre ce qui peut cacher une fin de commande : longues suites d'espaces, retours à la ligne, caractères invisibles ou qui inversent le sens de lecture.</summary>
    public static string Lisible(string s)
    {
        var r = new System.Text.StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var n = 0;
            while (i + n < s.Length && char.IsWhiteSpace(s[i + n]) && !char.IsControl(s[i + n])) n++;
            if (n > 2) { r.Append(TrF($" [{n} espaces] ")); i += n - 1; continue; }
            var genre = char.GetUnicodeCategory(s[i]);
            if (genre is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator) r.Append($"[U+{(int)s[i]:X4}]");
            else r.Append(s[i]);
        }
        return r.ToString();
    }

    /// <summary>Toutes les actions d'une touche, avec l'appui qui les lance.</summary>
    public static IEnumerable<(Geste Geste, Etape Etape)> ParAppui(Affectation a) => Enum.GetValues<Geste>().SelectMany(g => a.Pour(g).Select(e => (g, e)));

    /// <summary>Devant une action : « Appui long : ». Rien pour l'appui court.</summary>
    public static string Prefixe(Geste g) => g switch { Geste.Long => Tr("Appui long : "), Geste.Double => Tr("Double appui : "), _ => "" };

    // ---------- Vers un fichier ----------

    /// <param name="complet">Garder sons, programmes et commandes : pour soi, car leurs chemins disent des choses de l'ordinateur.</param>
    /// <param name="ecartees">Actions laissées de côté.</param>
    public static Preset Creer(Profil p, FicheClavier fiche, string lettres, string nom, string description, bool complet, out int ecartees)
    {
        var r = new Preset { Format = Preset.Signature, Nom = nom, Description = description, Plan = fiche.Plan, Lettres = lettres, Jeu = p.Jeu, Programmes = ProfilAuto.Nettoyer(p.Programmes) };
        static double Mesure(double v) => Math.Round(v / PlanClavier.U, 3);
        if (fiche.Plan == PlanClavier.IdPersonnel && fiche.PlanNomme(fiche.Plan) is { } dessin)
            r.Forme = dessin.Touches.ToDictionary(t => t.Id, t => (double[])[Mesure(t.X), Mesure(t.Y), Mesure(t.L + PlanClavier.Jeu), Mesure(t.H + PlanClavier.Jeu)]);
        ecartees = 0;
        foreach (var (id, a) in p.Touches)
        {
            var copie = Stockage.Copier(a);
            // Un autre profil est désigné par un numéro propre à cet ordinateur.
            ecartees += copie.Retirer(e => e is EtapeProfil || !complet && Local(e));
            if (copie.Toutes.Any() || !a.Toutes.Any()) r.Touches[id] = copie;
        }
        var siens = Employes(r.Touches).Select(Logiciels.Trouver).OfType<Logiciel>().ToList();
        if (siens.Count > 0) r.Logiciels = siens;
        return r;
    }

    public static IEnumerable<string> Employes(Dictionary<string, Affectation> touches) =>
        touches.Values.SelectMany(a => a.Toutes).OfType<EtapeJeu>().Select(e => e.Jeu).Distinct();

    // ---------- Depuis un fichier ----------

    public static Preset Lire(string chemin)
    {
        if (new FileInfo(chemin).Length > TailleMax) throw new PresetInvalide(Tr("Ce fichier est bien trop gros pour être un preset PlagniDeck."));
        return Analyser(File.ReadAllText(chemin));
    }

    /// <summary>Ne croit rien de ce que dit le fichier : il peut venir de n'importe qui.</summary>
    public static Preset Analyser(string json)
    {
        Preset? p;
        try { p = Stockage.DeserialiserPreset(json); }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            throw new PresetInvalide(json.Contains(Preset.Signature) ? Tr("Ce preset est abîmé, ou fait avec une version plus récente de PlagniDeck.")
                : Tr("Ce fichier n'est pas un preset PlagniDeck."));
        }
        if (p is null || p.Format != Preset.Signature) throw new PresetInvalide(Tr("Ce fichier n'est pas un preset PlagniDeck."));
        if (p.Version > Preset.VersionActuelle) throw new PresetInvalide(Tr("Ce preset demande une version plus récente de PlagniDeck."));
        p.Nom = Couper(p.Nom, 40) is { Length: > 0 } n ? n : Tr("Preset importé");
        p.Description = Couper(p.Description, 400);
        p.Jeu = Couper(p.Jeu, 60);
        p.Programmes = ProfilAuto.Nettoyer(p.Programmes);
        p.Forme = null; // l'image du site seulement
        p.Touches = Nettoyer(p.Touches);
        if (p.Touches.Count == 0) throw new PresetInvalide(Tr("Ce preset ne contient aucune touche réglée."));
        if (p.Logiciels?.Count > LogicielsMax) throw new PresetInvalide(Tr("Ce preset contient les commandes de trop de logiciels."));
        p.Logiciels = [.. (p.Logiciels ?? []).Select(Logiciels.Verifier).DistinctBy(l => l.Id).Where(l => Employes(p.Touches).Contains(l.Id))];
        return p;
    }

    internal static Dictionary<string, Affectation> Nettoyer(Dictionary<string, Affectation>? recues)
    {
        var touches = new Dictionary<string, Affectation>();
        foreach (var (id, a) in recues ?? [])
        {
            if (a is null || !Identifiant().IsMatch(id) || touches.Count >= TouchesMax) continue;
            a.Nom = Couper(a.Nom, 40);
            if (!Teinte().IsMatch(a.Couleur)) a.Couleur = "";
            if (a.Icone.Length != 1) a.Icone = "";
            a.Etapes = [.. (a.Etapes ?? []).Where(Valable).Take(EtapesMax)];
            a.LonguesEcrites = [.. a.Longues.Where(Valable).Take(EtapesMax)];
            a.DoublesEcrites = [.. a.Doubles.Where(Valable).Take(EtapesMax)];
            if (!a.EstVide) touches[id] = a;
        }
        return touches;
    }

    /// <summary>Logiciels dont ce preset emploie des commandes sans les contenir, et que l'on n'a pas.</summary>
    public static IReadOnlyList<string> Manquantes(Preset p) =>
        [.. Employes(p.Touches).Where(id => Logiciels.Trouver(id) is null && p.Logiciels?.Any(l => l.Id == id) != true)];

    /// <summary>Un preset du catalogue n'a pas le droit d'exécuter ni d'ouvrir un fichier : le site le refuse, et KeyBrad le retire.</summary>
    public static Preset AnalyserEnLigne(string json)
    {
        var p = Analyser(json);
        foreach (var (id, a) in p.Touches.ToList()) if (a.Retirer(e => Evaluer(e) == Risque.Execute) > 0 && !a.Toutes.Any()) p.Touches.Remove(id);
        return p.Touches.Count > 0 ? p : throw new PresetInvalide(Tr("Ce preset ne contient aucune touche réglée."));
    }

    public static string Couper(string? s, int max)
    {
        var t = new string([.. (s ?? "").ReplaceLineEndings(" ").Where(c => !char.IsControl(c))]).Trim();
        return t.Length > max ? t[..max].TrimEnd() : t;
    }

    private static bool Valable(Etape? e)
    {
        static bool Connue(ushort vk) => vk == 0 || TouchesWindows.Toutes.Any(t => t.Vk == vk);
        return e switch
        {
            null or EtapeProfil => false,
            EtapeRaccourci r => ((int)r.Mods & ~15) == 0 && r.Suite.Length < Combinaison.Maximum && Connue(r.Vk) && r.Suite.All(v => v != 0 && Connue(v)),
            EtapeTexte t => t.Texte.Length <= 4000,
            // Ses commandes ne sont peut-être pas encore connues : seule la forme est vérifiée.
            EtapeJeu j => Logiciels.Identifiant().IsMatch(j.Jeu) && Logiciels.IdCommande().IsMatch(j.Commande) && ((int)j.ApprendreMods & ~15) == 0 && Connue(j.ApprendreVk),
            EtapeExtension x => Extensions.Trouver(x.Extension)?.Trouver(x.Commande) is { } c && x.Valeur == (c.Choix == "" ? "" : Couper(x.Valeur, 300)),
            EtapeMedia m => Enum.IsDefined(m.Commande),
            EtapeSon s => Enum.IsDefined(s.Mode),
            _ => true,
        };
    }

    /// <summary>Touches que l'on ne choisit pas à la place de l'utilisateur.</summary>
    private static readonly HashSet<string> Reservees = ["Echap", "MajG", "MajD", "CtrlG", "CtrlD", "AltG", "AltD", "Framboise", "LogoD", "Menu", "VerrMaj", "VerrNum"];

    public static bool EstReservee(string id) => Reservees.Contains(id);

    /// <summary>Prépare le profil pour ce clavier. Les touches qu'il n'a pas vont sur des touches libres, ou restent de côté.</summary>
    /// <param name="complet">Garder aussi ce qui exécute ou ouvre quelque chose sur l'ordinateur.</param>
    public static (Profil Profil, Dictionary<string, string> Deplacees, List<string> SansPlace) Adapter(Preset p, PlanClavier plan, bool complet, bool deplacer)
    {
        var r = new Profil { Nom = p.Nom, Jeu = p.Jeu };
        var deplacees = new Dictionary<string, string>();
        var sans = new List<string>();
        var orphelines = new List<(string, Affectation)>();
        foreach (var (id, a) in p.Touches)
        {
            var copie = Stockage.Copier(a);
            if (!complet) { var pese = Peser(copie, Dans(p)); if (copie.Retirer(e => pese(e) == Risque.Execute) > 0 && !copie.Toutes.Any()) continue; }
            if (plan.Touche(id) is { Muette: false }) r.Touches[id] = copie;
            else orphelines.Add((id, copie));
        }
        var libres = new Queue<string>(plan.Touches.Where(t => !t.Muette && !p.Touches.ContainsKey(t.Id) && !Reservees.Contains(t.Id)).Select(t => t.Id));
        foreach (var (id, a) in orphelines)
            if (deplacer && libres.TryDequeue(out var vers)) (r.Touches[vers], deplacees[id]) = (a, vers);
            else sans.Add(id);
        return (r, deplacees, sans);
    }
}
