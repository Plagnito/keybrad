using System.Runtime.InteropServices;

namespace KeyBrad.Core;

public sealed record ToucheNommee(ushort Vk, string Nom, string Groupe);

/// <summary>Les touches qu'un raccourci peut envoyer, avec leur nom.</summary>
public static partial class TouchesWindows
{
    public static IReadOnlyList<ToucheNommee> Toutes { get; } = Construire();
    private static readonly Dictionary<ushort, string> Noms = Toutes.ToDictionary(t => t.Vk, t => t.Nom);

    /// <summary>Touches dont le signe change d'un clavier à l'autre ; certaines n'en ont pas ici.</summary>
    private static ushort[] Signes => [0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xC0, 0xDB, 0xDC, 0xDD, 0xDE, 0xDF, 0xE2];
    public static bool EstSigne(ushort vk) => Signes.Contains(vk);

    private static List<ToucheNommee> Construire()
    {
        var l = new List<ToucheNommee>();
        for (var i = 13; i <= 24; i++) l.Add(new((ushort)(0x6F + i), "F" + i, "Libres (absentes des claviers)"));
        for (var i = 1; i <= 12; i++) l.Add(new((ushort)(0x6F + i), "F" + i, "Fonctions"));
        for (var c = 'A'; c <= 'Z'; c++) l.Add(new(c, c.ToString(), "Lettres"));
        for (var c = '0'; c <= '9'; c++) l.Add(new(c, c.ToString(), "Chiffres"));
        (ushort, string)[] divers = [(0x20, "Espace"), (0x0D, "Entrée"), (0x09, "Tab"), (0x1B, "Échap"), (0x08, "Retour"), (0x2E, "Suppr"),
            (0x2D, "Inser"), (0x24, "Début"), (0x23, "Fin"), (0x21, "Page préc."), (0x22, "Page suiv."),
            (0x25, "Flèche gauche"), (0x27, "Flèche droite"), (0x26, "Flèche haut"), (0x28, "Flèche bas"),
            (0x2C, "Impr. écran"), (0x13, "Pause"), (0x91, "Arrêt défil."), (0x14, "Verr. maj")];
        foreach (var (v, n) in divers) l.Add(new(v, n, "Navigation et édition"));
        for (var i = 0; i <= 9; i++) l.Add(new((ushort)(0x60 + i), Tr("Pavé ") + i, "Pavé numérique"));
        (ushort, string)[] pave = [(0x6A, "Pavé *"), (0x6B, "Pavé +"), (0x6D, "Pavé -"), (0x6E, "Pavé ."), (0x6F, "Pavé /")];
        foreach (var (v, n) in pave) l.Add(new(v, n, "Pavé numérique"));
        (ushort, string)[] modifs = [(0xA2, "Ctrl gauche"), (0xA3, "Ctrl droit"), (0xA0, "Maj gauche"), (0xA1, "Maj droite"), (0xA4, "Alt gauche")];
        foreach (var (v, n) in modifs) l.Add(new(v, n, "Modificateurs seuls"));
        for (var i = 0; i < TouchesEnPlus.Rares.Count; i++) l.Add(new(TouchesEnPlus.Rares[i].Vk, $"Rare {i + 1}", "Rares (inconnues de certains jeux)"));
        var vus = new HashSet<string>();
        foreach (var v in Signes)
        {
            // Le signe dépend de la disposition Windows : on demande à Windows plutôt que de l'écrire en dur.
            var c = (char)(MapVirtualKey(v, 2) & 0x7FFF);
            if (c > ' ' && !char.IsControl(c) && vus.Add(c.ToString())) l.Add(new(v, c.ToString(), "Signes"));
        }
        return [.. l.Select(t => t with { Nom = Tr(t.Nom), Groupe = Tr(t.Groupe) })];
    }

    public static bool EstNommee(ushort vk) => Noms.ContainsKey(vk);
    public static string Nom(ushort vk) => vk == 0 ? "" : Noms.GetValueOrDefault(vk) ?? TrF($"Touche {vk:X2}");

    public static string Decrire(Modificateurs m, ushort vk, ushort[]? suite = null)
    {
        var s = new List<string>();
        if (m.HasFlag(Modificateurs.Ctrl)) s.Add("Ctrl");
        if (m.HasFlag(Modificateurs.Alt)) s.Add("Alt");
        if (m.HasFlag(Modificateurs.Maj)) s.Add(Tr("Maj"));
        if (m.HasFlag(Modificateurs.Win)) s.Add("Win");
        if (vk != 0) s.Add(Nom(vk));
        s.AddRange((suite ?? []).Select(Nom));
        return string.Join(" + ", s);
    }

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    internal static partial uint MapVirtualKey(uint code, uint type);
}

public static class Ouverture
{
    private static readonly string[] FinsDeFichier = ["exe", "bat", "cmd", "msc", "lnk", "cpl", "com", "url", "ps", "vbs"];

    public static string NomCourt(string cible)
    {
        var c = cible.Trim().Trim('"');
        if (Uri.TryCreate(c, UriKind.Absolute, out var u) && !u.IsFile) return u.Host.Length > 0 ? u.Host : c;
        return Path.GetFileNameWithoutExtension(c.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : c;
    }

    /// <summary>« plagnito.com » tapé sans https:// est un site, pas un fichier.</summary>
    public static string Normaliser(string cible)
    {
        var c = Environment.ExpandEnvironmentVariables(cible.Trim().Trim('"'));
        if (File.Exists(c) || Directory.Exists(c) || c.Contains('\\') || c.Contains(' ')) return c;
        if (Uri.TryCreate(c, UriKind.Absolute, out _)) return c;
        var hote = c.Split('/', '?')[0];
        var fin = hote.Contains('.') ? hote[(hote.LastIndexOf('.') + 1)..].ToLowerInvariant() : "";
        var estSite = fin.Length >= 2 && fin.All(char.IsLetter) && (fin == "com" || !FinsDeFichier.Contains(fin));
        return estSite ? "https://" + c : c;
    }
}
