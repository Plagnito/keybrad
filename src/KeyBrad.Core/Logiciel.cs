using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace KeyBrad.Core;

/// <summary>Une commande d'un logiciel, sous un nom clair.</summary>
public sealed class CommandeLogiciel
{
    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    /// <summary>Touche envoyée. Aucune (0) : elle est lue dans les réglages du jeu.</summary>
    public Modificateurs Mods { get; set; }
    public ushort Vk { get; set; }
    /// <summary>Rester enfoncée tant que la vraie touche l'est : klaxon, micro.</summary>
    public bool Tenir { get; set; }
    [JsonIgnore] public string Groupe { get; internal set; } = "";
    [JsonIgnore] public string Icone { get; internal set; } = "";
    [JsonIgnore] public ToucheJeu? Touche => Vk == 0 ? null : new(Mods, Vk);
}

public sealed class GroupeLogiciel
{
    public string Nom { get; set; } = "";
    public string Icone { get; set; } = "";
    public List<CommandeLogiciel> Commandes { get; set; } = [];
}

public sealed class SourceTouches
{
    /// <summary>« scs » : le seul format de réglages que KeyBrad sache lire.</summary>
    public string Type { get; set; } = "";
    /// <summary>Nom d'un dossier de Documents, jamais un chemin.</summary>
    public string Dossier { get; set; } = "";
}

/// <summary>
/// Commandes nommées d'un logiciel ou d'un jeu, apportées par un preset. C'est une LISTE, pas un programme : elle nomme des
/// touches à envoyer. Rien de ce qu'elle contient n'est exécuté, et elle ne peut lire qu'un fichier de réglages de jeu connu.
/// </summary>
public sealed class Logiciel
{
    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Programmes qui doivent être devant pour que les commandes partent. Vide : n'importe lequel.</summary>
    public List<string> Programmes { get; set; } = [];
    public SourceTouches? Lecteur { get; set; }
    /// <summary>Commande proposée d'abord quand on ajoute une action.</summary>
    public string Defaut { get; set; } = "";
    public List<GroupeLogiciel> Groupes { get; set; } = [];

    [JsonIgnore] public IReadOnlyList<CommandeLogiciel> Commandes { get; internal set; } = [];
    private Dictionary<string, CommandeLogiciel> _parId = [];
    public CommandeLogiciel? Trouver(string commande) => _parId.GetValueOrDefault(commande);
    internal void Indexer()
    {
        foreach (var g in Groupes) foreach (var c in g.Commandes) (c.Groupe, c.Icone) = (g.Nom, g.Icone);
        Commandes = [.. Groupes.SelectMany(g => g.Commandes)];
        _parId = Commandes.ToDictionary(c => c.Id);
    }

    /// <summary>Vrai si chaque commande d'ici existe là-bas, avec le même nom et la même touche, et si les deux visent le même logiciel.</summary>
    internal bool ContenuDans(Logiciel autre) =>
        Programmes.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(autre.Programmes) && Lecteur?.Dossier == autre.Lecteur?.Dossier
        && Commandes.All(c => autre.Trouver(c.Id) is { } d && (c.Nom, c.Mods, c.Vk, c.Tenir) == (d.Nom, d.Mods, d.Vk, d.Tenir));

    // ---------- À l'appui ----------

    /// <summary>Réglages du jeu, si KeyBrad sait les lire.</summary>
    public FichierJeu? Reglages(bool tout_de_suite = false) => Lecteur is { } l ? LecteurScs.Pour(l.Dossier).Actuel(tout_de_suite) : null;

    /// <summary>Touche connue pour cette commande : celle du jeu d'abord, sinon celle d'origine.</summary>
    public ToucheJeu? ToucheDe(string commande) => Reglages()?.Touches.GetValueOrDefault(commande) ?? Trouver(commande)?.Touche;

    /// <summary>Touche à envoyer. Sans touche dans le jeu, celle que le jeu doit apprendre.</summary>
    public ToucheJeu Resoudre(EtapeJeu e) => ToucheDe(e.Commande) ?? new ToucheJeu(e.ApprendreMods, e.ApprendreVk);

    public bool Devant => Programmes.Count == 0 || Programmes.Contains(Logiciels.ProgrammeDevant() ?? "", StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Choisit une touche que ni le jeu ni une autre commande n'emploie : F13 à F24, absentes des
    /// claviers, ou Ctrl + Alt (+ Maj) + lettre quand elles sont prises ou que le jeu ne les accepte pas.
    /// </summary>
    public void ChoisirApprentissage(EtapeJeu e, IEnumerable<EtapeJeu> autres, bool avecLettre)
    {
        var pris = autres.Where(x => x != e && x.Jeu == Id && x.Commande != e.Commande).Select(x => new ToucheJeu(x.ApprendreMods, x.ApprendreVk)).ToHashSet();
        foreach (var t in Reglages()?.Touches.Values ?? []) if (t is { } v) pris.Add(v);
        IEnumerable<ToucheJeu> f = Enumerable.Range(0x7C, 12).Select(v => new ToucheJeu(0, (ushort)v));
        var ctrlAlt = Modificateurs.Ctrl | Modificateurs.Alt;
        IEnumerable<ToucheJeu> l = new[] { ctrlAlt, ctrlAlt | Modificateurs.Maj }.SelectMany(m => Enumerable.Range('A', 26).Select(v => new ToucheJeu(m, (ushort)v)));
        var libre = (avecLettre ? l : f.Concat(l)).FirstOrDefault(t => !pris.Contains(t), new(0, 0x87));
        (e.ApprendreMods, e.ApprendreVk) = (libre.Mods, libre.Vk);
    }
}

/// <summary>Logiciels dont KeyBrad a les commandes : un fichier chacun, dans le dossier des réglages.</summary>
public static partial class Logiciels
{
    private const string Suffixe = ".json";
    private const int CommandesMax = 400;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,30}$")] internal static partial Regex Identifiant();
    [GeneratedRegex("^[A-Za-z0-9_]{1,40}$")] internal static partial Regex IdCommande();
    // Ni barre ni point final : un nom de dossier, pas un chemin qui en sortirait.
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9 _-]{0,59}$")] private static partial Regex NomDeDossier();

    private static string _dossier = "";
    private static volatile Dictionary<string, Logiciel> _connus = [];
    public static IReadOnlyList<Logiciel> Connus => [.. _connus.Values.OrderBy(e => e.Nom, StringComparer.CurrentCulture)];
    public static Logiciel? Trouver(string id) => _connus.GetValueOrDefault(id);
    /// <summary>Un logiciel vient d'être ajouté, complété ou oublié.</summary>
    public static event Action? Change;

    /// <summary>Lit ceux du dossier. Un fichier abîmé est ignoré, et laissé en place.</summary>
    public static void Charger(string dossier)
    {
        _dossier = dossier;
        var d = new Dictionary<string, Logiciel>();
        if (Directory.Exists(dossier))
            foreach (var f in Directory.GetFiles(dossier, "*" + Suffixe))
                try
                {
                    if (new FileInfo(f).Length <= Presets.TailleMax && Verifier(Stockage.Deserialiser<Logiciel?>(File.ReadAllText(f))) is { } l && Path.GetFileNameWithoutExtension(f) == l.Id) d[l.Id] = l;
                }
                catch (Exception x) when (x is PresetInvalide or System.Text.Json.JsonException or IOException or UnauthorizedAccessException) { }
        _connus = d;
        Change?.Invoke();
    }

    /// <summary>Jusqu'à la 0.20, ces listes s'appelaient des extensions et s'installaient à part. Même contenu, autre dossier.</summary>
    public static void Reprendre(string ancien, string dossier)
    {
        if (!Directory.Exists(ancien)) return;
        try
        {
            Directory.CreateDirectory(dossier);
            foreach (var f in Directory.GetFiles(ancien, "*.keybradext"))
            {
                var vers = Path.Combine(dossier, Path.GetFileNameWithoutExtension(f) + Suffixe);
                if (!File.Exists(vers)) File.Move(f, vers);
            }
            if (!Directory.EnumerateFileSystemEntries(ancien).Any()) Directory.Delete(ancien);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { /* réessayé au prochain démarrage */ }
    }

    public static void Installer(Logiciel l)
    {
        Directory.CreateDirectory(_dossier);
        var f = Path.Combine(_dossier, l.Id + Suffixe);
        File.WriteAllText(f + ".tmp", Stockage.Serialiser(l));
        File.Move(f + ".tmp", f, true);
        _connus = new(_connus) { [l.Id] = l };
        Change?.Invoke();
    }

    /// <summary>Oublie ceux qu'aucune touche n'emploie plus. Au démarrage seulement : pendant un réglage, on peut en avoir encore besoin.</summary>
    public static void Garder(IReadOnlySet<string> employes)
    {
        foreach (var id in _connus.Keys.Where(id => !employes.Contains(id)).ToList())
            try
            {
                File.Delete(Path.Combine(_dossier, id + Suffixe));
                var d = new Dictionary<string, Logiciel>(_connus);
                d.Remove(id);
                _connus = d;
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Prépare ce preset pour cet ordinateur : ses commandes ne doivent jamais changer celles d'un preset déjà là. Identiques,
    /// elles sont partagées ; plus nombreuses, elles complètent ; différentes, elles prennent un autre identifiant.
    /// </summary>
    public static void Accorder(Preset p)
    {
        foreach (var l in p.Logiciels ?? [])
        {
            var (ancien, nom) = (l.Id, l.Nom);
            for (var i = 2; Trouver(l.Id) is { } la && !la.ContenuDans(l) && !l.ContenuDans(la); i++) (l.Id, l.Nom) = ($"{(ancien.Length > 27 ? ancien[..27] : ancien)}-{i}", $"{nom} ({i})");
            if (l.Id == ancien) continue;
            foreach (var e in p.Touches.Values.SelectMany(a => a.Etapes).OfType<EtapeJeu>().Where(e => e.Jeu == ancien)) e.Jeu = l.Id;
        }
    }

    /// <summary>Le preset est accepté : ses commandes deviennent connues.</summary>
    public static void Adopter(Preset p)
    {
        foreach (var l in p.Logiciels ?? []) if (Trouver(l.Id) is not { } la || !l.ContenuDans(la)) Installer(l);
    }

    /// <summary>Ne croit rien de ce que dit un preset : il peut venir de n'importe qui.</summary>
    internal static Logiciel Verifier(Logiciel? e)
    {
        static PresetInvalide Abime(string quoi) => new(TrF($"Les commandes contenues dans ce preset sont abîmées : {quoi}."));
        if (e is null || !Identifiant().IsMatch(e.Id ?? "")) throw Abime(Tr("l'identifiant d'un logiciel n'est pas valable"));
        e.Nom = Presets.Couper(e.Nom, 40) is { Length: > 0 } n ? n : e.Id!;
        e.Description = Presets.Couper(e.Description, 400);
        e.Programmes ??= [];
        if (e.Programmes.Count > ProfilAuto.ProgrammesMax || !e.Programmes.All(ProfilAuto.EstProgramme)) throw Abime(Tr("un nom de programme n'est pas valable"));
        if (e.Lecteur is { } l && (l.Type != "scs" || !NomDeDossier().IsMatch(l.Dossier ?? ""))) throw Abime(Tr("elles veulent lire autre chose que les réglages d'un jeu connu"));
        e.Groupes = [.. (e.Groupes ?? []).Where(g => g is not null)];
        foreach (var g in e.Groupes)
        {
            g.Nom = Presets.Couper(g.Nom, 40);
            if (g.Icone is not { Length: 1 }) g.Icone = "";
            g.Commandes = [.. (g.Commandes ?? []).Where(c => c is not null)];
            foreach (var c in g.Commandes)
            {
                if (!IdCommande().IsMatch(c.Id ?? "")) throw Abime(Tr("une commande n'est pas valable"));
                c.Nom = Presets.Couper(c.Nom, 60) is { Length: > 0 } x ? x : c.Id!;
                if (((int)c.Mods & ~15) != 0 || c.Vk != 0 && !TouchesWindows.EstNommee(c.Vk) && !TouchesWindows.EstSigne(c.Vk)) throw Abime(TrF($"« {c.Nom} » envoie une touche inconnue"));
                if (c.Vk == 0 && (e.Lecteur is null || c.Mods != 0)) throw Abime(TrF($"« {c.Nom} » n'envoie aucune touche"));
            }
        }
        e.Groupes.RemoveAll(g => g.Commandes.Count == 0);
        var toutes = e.Groupes.SelectMany(g => g.Commandes).ToList();
        if (toutes.Count is 0 or > CommandesMax) throw Abime(Tr("il n'y en a aucune, ou beaucoup trop"));
        if (toutes.DistinctBy(c => c.Id).Count() != toutes.Count) throw Abime(Tr("deux commandes portent le même identifiant"));
        e.Indexer();
        if (e.Defaut is null || e.Trouver(e.Defaut) is null) e.Defaut = toutes[0].Id;
        return e;
    }

    /// <summary>Programme dont la fenêtre est devant, sans « .exe ».</summary>
    public static string? ProgrammeDevant()
    {
        if (GetWindowThreadProcessId(GetForegroundWindow(), out var pid) == 0) return null;
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }

    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint h, out uint pid);
}
