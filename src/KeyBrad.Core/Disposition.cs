namespace KeyBrad.Core;

/// <summary>Une touche physique et sa place sur le dessin.</summary>
/// <param name="Retrait">Entrée en équerre : sa moitié basse est plus étroite de cette largeur, à gauche.</param>
/// <param name="HautH">Entrée en équerre : hauteur de sa moitié large.</param>
public sealed record TouchePhysique(string Id, byte Usage, double X, double Y, double L, double H, double Retrait = 0, double HautH = 0)
{
    /// <summary>La touche Fn est gérée par le clavier lui-même : il n'envoie rien à l'ordinateur.</summary>
    public bool Muette => Usage == 0;
    public bool EstEntree => Retrait > 0;
}

/// <summary>
/// Plan d'un clavier : ses touches et leur place. Une touche commune à deux plans y porte le même
/// identifiant : changer de plan garde donc les actions déjà réglées.
/// </summary>
public sealed class PlanClavier
{
    public string Id { get; }
    public string Nom { get; }
    public double Largeur { get; }
    public double Hauteur { get; }
    public IReadOnlyList<TouchePhysique> Touches { get; }
    /// <summary>Codes absents du plan de base, découverts pendant la vérification.</summary>
    public IReadOnlyList<byte> Ajoutees { get; } = [];
    private readonly PlanClavier? _base;
    private readonly Dictionary<string, TouchePhysique> _parId;
    private readonly Dictionary<byte, TouchePhysique> _parUsage;
    private readonly Dictionary<byte, string> _alias;
    /// <summary>
    /// Autres codes d'une même touche. Celle de droite, avant Entrée, s'annonce 31 ou 32 selon les
    /// fabricants, même entre deux variantes du clavier Raspberry Pi ; le reste se règle par clavier.
    /// </summary>
    private readonly Dictionary<byte, string> _memes = new() { [0x31] = "M12" };
    private readonly (double X, double Y)[] _libres;
    private readonly double _ajoutL, _ajoutH;

    private PlanClavier(string id, string nom, double largeur, double hauteur, List<TouchePhysique> touches, Dictionary<byte, string> alias,
        (double, double)[] libres, double ajoutL, double ajoutH, PlanClavier? origine = null, IReadOnlyList<byte>? ajoutees = null, IEnumerable<KeyValuePair<byte, string>>? memes = null)
    {
        foreach (var (code, touche) in memes ?? []) _memes[code] = touche;
        (Id, Nom, Largeur, Hauteur, Touches, _alias, _libres, _ajoutL, _ajoutH, _base) = (id, nom, largeur, hauteur, touches, alias, libres, ajoutL, ajoutH, origine);
        Ajoutees = ajoutees ?? [];
        _parId = touches.ToDictionary(t => t.Id);
        _parUsage = touches.Where(t => !t.Muette).ToDictionary(t => t.Usage);
    }

    public static PlanClavier Compact { get; } = new("RPI79", Tr("Compact, sans pavé numérique (clavier Raspberry Pi, 79 touches)"), 1137, 458, ToucheCompactes(), AliasCompact(), [], 69, 46);

    private static Dictionary<byte, string> AliasCompact() => new()
    {
        // Codes envoyés par la même touche avec Fn ou le pavé numérique intégré : ramenés à la touche physique.
        [0x44] = "F1", [0x45] = "F2", [0x47] = "F10", [0x4A] = "Gauche", [0x4D] = "Droite", [0x4B] = "Haut", [0x4E] = "Bas",
        [0x49] = "Suppr", [0x9A] = "ImprEcran",
        [0x5F] = "N7", [0x60] = "N8", [0x61] = "N9", [0x55] = "N0",
        [0x5C] = "L7", [0x5D] = "L8", [0x5E] = "L9", [0x56] = "L10",
        [0x59] = "M7", [0x5A] = "M8", [0x5B] = "M9", [0x57] = "M10",
        [0x62] = "B7", [0x63] = "B9", [0x54] = "B10", [0x58] = "Entree",
    };

    /// <summary>Plan ISO courant : 105 touches avec pavé numérique. Dessiné d'après la norme, pas d'après un modèle.</summary>
    public static PlanClavier Complet { get; } = new("ISO105", Tr("Complet, avec pavé numérique (105 touches)"), 22.7 * U - Jeu, 5 * U + 50, TouchesCompletes(),
        new() { [0x9A] = "ImprEcran" }, [.. Enumerable.Range(0, 4).Select(i => (Pave + i * U, 0.0))], U - Jeu, 46);

    /// <summary>
    /// Plans américains (ANSI) : pas de touche à gauche de Z, une Entrée droite, et « \ » au-dessus d'elle.
    /// La touche « \ » garde l'identifiant et le code de la touche ISO voisine d'Entrée (Windows leur donne le même) : ses actions la suivent d'un plan à l'autre.
    /// </summary>
    public static PlanClavier CompletAnsi { get; } = new("ANSI104", Tr("Complet américain, avec pavé numérique (104 touches)"), Complet.Largeur, Complet.Hauteur, Ansi(TouchesCompletes()),
        new() { [0x9A] = "ImprEcran" }, Complet._libres, Complet._ajoutL, 46);

    public static PlanClavier CompactAnsi { get; } = new("RPI78", Tr("Compact américain, sans pavé numérique (clavier Raspberry Pi, 78 touches)"), 1137, 458, Ansi(ToucheCompactes()), AliasCompact(), [], 69, 46);

    public static IReadOnlyList<PlanClavier> Tous { get; } = [Complet, Compact, CompletAnsi, CompactAnsi];

    /// <summary>Plan Raspberry Pi d'après le pays du clavier.</summary>
    public static PlanClavier Raspberry(string? variante) => variante == "US" ? CompactAnsi : Compact;

    /// <summary>Le même clavier en ANSI : Maj gauche s'étend sur la touche « &lt; », Entrée devient droite, « \ » prend sa moitié haute.</summary>
    private static List<TouchePhysique> Ansi(List<TouchePhysique> iso)
    {
        TouchePhysique Prendre(string id) { var t = iso.Single(x => x.Id == id); iso.Remove(t); return t; }
        var (maj, inf, entree, diese) = (Prendre("MajG"), Prendre("B0"), Prendre("Entree"), Prendre("M12"));
        iso.Add(maj with { L = inf.X + inf.L - maj.X });
        iso.Add(new("M12", diese.Usage, entree.X, entree.Y, entree.L, entree.HautH));
        iso.Add(new("Entree", 0x28, diese.X, diese.Y, entree.X + entree.L - diese.X, diese.H));
        return iso;
    }
    // ---------- Clavier dessiné par l'utilisateur ----------

    public const string IdPersonnel = "PERSO";

    /// <summary>Haut et bas de chaque rangée, vides comprises.</summary>
    public static IReadOnlyList<(double Haut, double Bas)> Bandes(DessinClavier d)
    {
        var l = new List<(double, double)>();
        var y = 0.0;
        for (var i = 0; i < d.Rangees.Count; i++)
        {
            if (i > 0) y += d.Rangees[i].Ecart * U;
            var h = d.Rangees[i].Profondeur * U;
            l.Add((y, y + h - Jeu));
            y += h;
        }
        return l;
    }

    public static PlanClavier Dessine(DessinClavier d)
    {
        var t = new List<TouchePhysique>();
        var bandes = Bandes(d);
        foreach (var (r, (y, _)) in d.Rangees.Zip(bandes))
        {
            var x = 0.0;
            foreach (var c in r.Touches)
            {
                x += c.Avant * U;
                var l = c.Largeur * U - Jeu;
                t.Add(c.Equerre && l > .6 * U ? new(c.Id, c.Code, x, y, l, 2 * U - Jeu, .25 * U, U - Jeu) : new(c.Id, c.Code, x, y, l, c.Hauteur * U - Jeu));
                x += c.Largeur * U;
            }
        }
        return new(IdPersonnel, TrF($"Mon dessin ({t.Count} touches)"), t.Select(k => k.X + k.L).DefaultIfEmpty(0).Max(), t.Select(k => k.Y + k.H).DefaultIfEmpty(0).Max(), t, [], [], U - Jeu, 46);
    }

    public static PlanClavier? Trouver(string? id) => Tous.FirstOrDefault(p => p.Id == id);

    public TouchePhysique? Touche(string id) => _parId.GetValueOrDefault(id);
    public TouchePhysique? DepuisUsage(byte usage) =>
        _parUsage.GetValueOrDefault(usage) ?? (_memes.TryGetValue(usage, out var id) || _alias.TryGetValue(usage, out id) ? _parId.GetValueOrDefault(id) : null);

    /// <summary>Code ordinaire de la touche, et non celui qu'elle prend avec Fn ou le pavé numérique intégré.</summary>
    public bool EstOrdinaire(byte usage) => _parUsage.ContainsKey(usage) || _memes.ContainsKey(usage);

    /// <summary>Une vraie touche, et non un code d'erreur ou hors de la plage des claviers.</summary>
    public static bool EstTouche(byte usage) => usage is >= 0x04 and <= 0xE7;

    /// <summary>Le même plan, plus des touches qu'il ne prévoyait pas : dans ses places libres, puis sur une rangée en bas.</summary>
    /// <param name="memes">Codes que l'utilisateur a reconnus comme ceux d'une touche déjà dessinée.</param>
    public PlanClavier Avec(IEnumerable<byte> usages, IReadOnlyDictionary<byte, string>? memes = null)
    {
        var b = _base ?? this;
        memes ??= _base is null ? null : _memes;
        var reconnus = (memes ?? new Dictionary<byte, string>()).Where(m => b.DepuisUsage(m.Key) is null && b.Touche(m.Value) is { Muette: false }).ToDictionary();
        var l = usages.Where(u => EstTouche(u) && b.DepuisUsage(u) is null && !reconnus.ContainsKey(u)).Distinct().ToList();
        if (l.Count == 0 && reconnus.Count == 0) return b;
        var touches = b.Touches.ToList();
        var pas = b._ajoutL + 13;
        var parRang = (int)((b.Largeur + 13) / pas);
        var h = b.Hauteur;
        for (var i = 0; i < l.Count; i++)
        {
            var n = i - b._libres.Length;
            var (x, y) = n < 0 ? b._libres[i] : (n % parRang * pas, b.Hauteur + 14 + n / parRang * (b._ajoutH + 14));
            touches.Add(new($"X{l[i]:X2}", l[i], x, y, b._ajoutL, b._ajoutH));
            h = Math.Max(h, y + b._ajoutH);
        }
        return new(b.Id, b.Nom, b.Largeur, h, touches, b._alias, b._libres, b._ajoutL, b._ajoutH, b, l, reconnus);
    }

    // ---------- Clavier officiel Raspberry Pi, variante européenne, d'après son plan officiel ----------

    private const double Pas = 79.3, Lt = 66, Ht = 64;
    private const double Y0 = 0, Y1 = 60, Y2 = 138, Y3 = 216, Y4 = 294, Y5 = 372;

    private static List<TouchePhysique> ToucheCompactes()
    {
        var t = new List<TouchePhysique>();
        (string, byte)[] f = [("Echap", 0x29), ("F1", 0x3A), ("F2", 0x3B), ("F3", 0x3C), ("F4", 0x3D), ("F5", 0x3E), ("F6", 0x3F),
            ("F7", 0x40), ("F8", 0x41), ("F9", 0x42), ("F10", 0x43), ("VerrNum", 0x53), ("ImprEcran", 0x46), ("Suppr", 0x4C)];
        for (var i = 0; i < f.Length; i++) t.Add(new(f[i].Item1, f[i].Item2, i * 82.15, Y0, 69, 46));

        (string, byte)[] n = [("N00", 0x35), ("N1", 0x1E), ("N2", 0x1F), ("N3", 0x20), ("N4", 0x21), ("N5", 0x22), ("N6", 0x23), ("N7", 0x24),
            ("N8", 0x25), ("N9", 0x26), ("N0", 0x27), ("N11", 0x2D), ("N12", 0x2E)];
        for (var i = 0; i < n.Length; i++) t.Add(new(n[i].Item1, n[i].Item2, i * Pas, Y1, Lt, Ht));
        t.Add(new("Retour", 0x2A, 1031, Y1, 106, Ht));

        // A Z E R T Y… en français
        t.Add(new("Tab", 0x2B, 0, Y2, 106, Ht));
        byte[] l = [0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13, 0x2F];
        for (var i = 0; i < l.Length; i++) t.Add(new("L" + (i + 1), l[i], 119 + i * Pas, Y2, Lt, Ht));
        t.Add(new("L12", 0x30, 992, Y2, 46, Ht));
        t.Add(new("Entree", 0x28, 1051, Y2, 86, Y3 + Ht - Y2, 20, Ht));

        // Q S D F…
        t.Add(new("VerrMaj", 0x39, 0, Y3, 126, Ht));
        byte[] m = [0x04, 0x16, 0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x33, 0x34];
        for (var i = 0; i < m.Length; i++) t.Add(new("M" + (i + 1), m[i], 139 + i * Pas, Y3, Lt, Ht));
        t.Add(new("M12", 0x32, 1011, Y3, 46, Ht));

        // < W X C V…
        t.Add(new("MajG", 0xE1, 0, Y4, 86, Ht));
        t.Add(new("B0", 0x64, 99, Y4, Lt, Ht));
        byte[] b = [0x1D, 0x1B, 0x06, 0x19, 0x05, 0x11, 0x10, 0x36, 0x37, 0x38];
        for (var i = 0; i < b.Length; i++) t.Add(new("B" + (i + 1), b[i], 178 + i * Pas, Y4, Lt, Ht));
        t.Add(new("MajD", 0xE5, 972, Y4, 165, Ht));

        t.Add(new("CtrlG", 0xE0, 0, Y5, Lt, 86));
        t.Add(new("Fn", 0, 79, Y5, Lt, 86));
        t.Add(new("Framboise", 0xE3, 158, Y5, Lt, 86));
        t.Add(new("AltG", 0xE2, 238, Y5, 86, 86));
        t.Add(new("Espace", 0x2C, 337, Y5, 375, 86));
        t.Add(new("AltD", 0xE6, 725, Y5, 86, 86));
        t.Add(new("CtrlD", 0xE4, 824, Y5, Lt, 86));
        t.Add(new("Gauche", 0x50, 903, Y5 + 45, 69, 41));
        t.Add(new("Haut", 0x52, 986, Y5, 69, 41));
        t.Add(new("Bas", 0x51, 986, Y5 + 45, 69, 41));
        t.Add(new("Droite", 0x4F, 1068, Y5 + 45, 69, 41));
        return t;
    }

    // ---------- Clavier complet ISO ----------

    /// <summary>Largeur d'une touche ordinaire avec l'espace qui la suit ; les autres en sont des multiples.</summary>
    public const double U = 62, Jeu = 10;
    private const double Nav = 15.35 * U, Pave = 18.7 * U;

    private static List<TouchePhysique> TouchesCompletes()
    {
        var t = new List<TouchePhysique>();
        static double Rang(int r) => r == 0 ? 0 : 60 + (r - 1) * U;
        void T(string id, byte usage, double x, int rang, double largeur = 1, double hauteur = 1) =>
            t.Add(new(id, usage, x, Rang(rang), largeur * U - Jeu, rang == 0 ? 46 : hauteur * U - Jeu));
        void Suite(string prefixe, byte[] usages, double x, int rang) { for (var i = 0; i < usages.Length; i++) T(prefixe + (i + 1), usages[i], (x + i) * U, rang); }

        T("Echap", 0x29, 0, 0);
        for (var i = 0; i < 12; i++) T("F" + (i + 1), (byte)(0x3A + i), (2 + i + i / 4 * .5) * U, 0);

        (string, byte)[] n = [("N00", 0x35), ("N1", 0x1E), ("N2", 0x1F), ("N3", 0x20), ("N4", 0x21), ("N5", 0x22), ("N6", 0x23), ("N7", 0x24),
            ("N8", 0x25), ("N9", 0x26), ("N0", 0x27), ("N11", 0x2D), ("N12", 0x2E)];
        for (var i = 0; i < n.Length; i++) T(n[i].Item1, n[i].Item2, i * U, 1);
        T("Retour", 0x2A, 13 * U, 1, 2);
        T("Tab", 0x2B, 0, 2, 1.5);
        Suite("L", [0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13, 0x2F, 0x30], 1.5, 2);
        t.Add(new("Entree", 0x28, 13.5 * U, Rang(2), 1.5 * U - Jeu, 2 * U - Jeu, .25 * U, U - Jeu));
        T("VerrMaj", 0x39, 0, 3, 1.75);
        Suite("M", [0x04, 0x16, 0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x33, 0x34, 0x32], 1.75, 3);
        T("MajG", 0xE1, 0, 4, 1.25);
        T("B0", 0x64, 1.25 * U, 4);
        Suite("B", [0x1D, 0x1B, 0x06, 0x19, 0x05, 0x11, 0x10, 0x36, 0x37, 0x38], 2.25, 4);
        T("MajD", 0xE5, 12.25 * U, 4, 2.75);
        (string, byte, double)[] bas = [("CtrlG", 0xE0, 1.25), ("Framboise", 0xE3, 1.25), ("AltG", 0xE2, 1.25), ("Espace", 0x2C, 6.25),
            ("AltD", 0xE6, 1.25), ("LogoD", 0xE7, 1.25), ("Menu", 0x65, 1.25), ("CtrlD", 0xE4, 1.25)];
        var x = 0.0;
        foreach (var (id, usage, l) in bas) { T(id, usage, x * U, 5, l); x += l; }

        (string, byte, int, int)[] nav = [("ImprEcran", 0x46, 0, 0), ("ArretDefil", 0x47, 1, 0), ("Pause", 0x48, 2, 0), ("Inser", 0x49, 0, 1), ("Debut", 0x4A, 1, 1),
            ("PageHaut", 0x4B, 2, 1), ("Suppr", 0x4C, 0, 2), ("Fin", 0x4D, 1, 2), ("PageBas", 0x4E, 2, 2), ("Haut", 0x52, 1, 4), ("Gauche", 0x50, 0, 5), ("Bas", 0x51, 1, 5), ("Droite", 0x4F, 2, 5)];
        foreach (var (id, usage, col, rang) in nav) T(id, usage, Nav + col * U, rang);

        (string, byte, int, int, double, double)[] pave = [("VerrNum", 0x53, 0, 1, 1, 1), ("PDiv", 0x54, 1, 1, 1, 1), ("PMul", 0x55, 2, 1, 1, 1), ("PMoins", 0x56, 3, 1, 1, 1),
            ("P7", 0x5F, 0, 2, 1, 1), ("P8", 0x60, 1, 2, 1, 1), ("P9", 0x61, 2, 2, 1, 1), ("PPlus", 0x57, 3, 2, 1, 2), ("P4", 0x5C, 0, 3, 1, 1), ("P5", 0x5D, 1, 3, 1, 1), ("P6", 0x5E, 2, 3, 1, 1),
            ("P1", 0x59, 0, 4, 1, 1), ("P2", 0x5A, 1, 4, 1, 1), ("P3", 0x5B, 2, 4, 1, 1), ("PEntree", 0x58, 3, 4, 1, 2), ("P0", 0x62, 0, 5, 2, 1), ("PPoint", 0x63, 2, 5, 1, 1)];
        foreach (var (id, usage, col, rang, l, h) in pave) T(id, usage, Pave + col * U, rang, l, h);
        return t;
    }
}

/// <summary>Ce qui est imprimé sur les touches, selon la langue du clavier.</summary>
public static class Disposition
{
    private static readonly Dictionary<string, string> Communes = new()
    {
        ["Echap"] = "Échap", ["VerrNum"] = "Verr num", ["ImprEcran"] = "Impr", ["Suppr"] = "Suppr", ["Retour"] = "Retour", ["Tab"] = "Tab",
        ["Entree"] = "Entrée", ["VerrMaj"] = "Verr maj", ["MajG"] = "Maj", ["MajD"] = "Maj", ["CtrlG"] = "Ctrl", ["CtrlD"] = "Ctrl",
        ["Fn"] = "Fn", ["Framboise"] = "Logo", ["AltG"] = "Alt", ["AltD"] = "Alt Gr", ["Espace"] = "Espace",
        ["Gauche"] = "←", ["Droite"] = "→", ["Haut"] = "↑", ["Bas"] = "↓",
        ["ArretDefil"] = "Défil", ["Pause"] = "Pause", ["Inser"] = "Inser", ["Debut"] = "Début", ["Fin"] = "Fin", ["PageHaut"] = "Page ↑", ["PageBas"] = "Page ↓",
        ["LogoD"] = "Logo", ["Menu"] = "Menu", ["PDiv"] = "/", ["PMul"] = "*", ["PMoins"] = "-", ["PPlus"] = "+", ["PEntree"] = "Entrée", ["PPoint"] = ".",
    };

    /// <summary>Ce qui est imprimé sur les touches : chiffres, puis les trois rangées de lettres.</summary>
    public static IReadOnlyDictionary<string, (string Nom, string[] Rangees)> Legendes { get; } = new Dictionary<string, (string, string[])>
    {
        ["FR"] = (Tr("AZERTY (français)"), ["² 1 2 3 4 5 6 7 8 9 0 ) =", "A Z E R T Y U I O P ^ $", "Q S D F G H J K L M ù *", "< W X C V B N , ; : !"]),
        ["DE"] = (Tr("QWERTZ (allemand)"), ["^ 1 2 3 4 5 6 7 8 9 0 ß ´", "Q W E R T Z U I O P Ü +", "A S D F G H J K L Ö Ä #", "< Y X C V B N M , . -"]),
        ["UK"] = (Tr("QWERTY (britannique)"), ["` 1 2 3 4 5 6 7 8 9 0 - =", "Q W E R T Y U I O P [ ]", "A S D F G H J K L ; ' #", "\\ Z X C V B N M , . /"]),
        // Pas de touche à gauche de Z sur un clavier américain ; Windows y range aussi « \ ».
        ["US"] = (Tr("QWERTY (américain)"), ["` 1 2 3 4 5 6 7 8 9 0 - =", "Q W E R T Y U I O P [ ]", "A S D F G H J K L ; ' \\", "\\ Z X C V B N M , . /"]),
    };

    /// <summary>Touche d'un des plans, ou touche ajoutée : les seules qui aient une légende.</summary>
    public static bool Connue(string id) => PlanClavier.Tous.Any(p => p.Touche(id) is not null)
        || id.Length == 3 && id[0] == 'X' && byte.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out _);

    /// <summary>Lettres montrées tant que rien ne dit celles du clavier.</summary>
    public static string ParDefaut => ParDefautPour(Code, System.Globalization.CultureInfo.CurrentCulture.Name);

    /// <summary>En anglais, le clavier britannique au Royaume-Uni et en Irlande ; ailleurs, l'américain, le plus répandu.</summary>
    public static string ParDefautPour(string langue, string culture) =>
        langue != "en" ? "FR" : culture.EndsWith("-GB", StringComparison.OrdinalIgnoreCase) || culture.EndsWith("-IE", StringComparison.OrdinalIgnoreCase) ? "UK" : "US";

    /// <summary>Plan d'un clavier ordinaire tant que l'utilisateur n'en a pas choisi : ANSI pour des lettres américaines.</summary>
    public static string PlanPour(string variante) => variante == "US" ? PlanClavier.CompletAnsi.Id : "";

    private static readonly string[] IdsChiffres = ["N00", "N1", "N2", "N3", "N4", "N5", "N6", "N7", "N8", "N9", "N0", "N11", "N12"];

    /// <summary>
    /// Tant que Windows reçoit aussi le clavier, ces touches ouvriraient un menu, une capture d'écran,
    /// ou changeraient un verrou.
    /// </summary>
    public static IReadOnlyList<string> Remuantes { get; } = ["Framboise", "LogoD", "Menu", "ImprEcran", "VerrMaj", "VerrNum", "ArretDefil"];

    public static string Legende(string id, string variante)
    {
        // Un clavier américain n'a pas d'Alt Gr : sa touche Alt de droite fait comme celle de gauche.
        if (id == "AltD" && variante == "US") return Tr("Alt");
        if (Communes.TryGetValue(id, out var c)) return Tr(c);
        var r = Legendes[Legendes.ContainsKey(variante) ? variante : "FR"].Rangees;
        var i = Array.IndexOf(IdsChiffres, id);
        if (i >= 0) return r[0].Split(' ')[i];
        if (id[0] == 'F') return id;
        if (id[0] == 'Z') return ""; // sans code : seule l'étiquette dit ce qu'elle est
        if (id[0] == 'P') return id[1..];
        if (id[0] == 'X') return NomAjoutee(Convert.ToByte(id[1..], 16));
        var rang = int.Parse(id[1..]);
        return id[0] switch { 'L' => r[1].Split(' ')[rang - 1], 'M' => r[2].Split(' ')[rang - 1], _ => r[3].Split(' ')[rang] };
    }

    /// <summary>Distingue les touches du pavé numérique de celles qui portent le même signe.</summary>
    public static string NomComplet(string id, string variante) =>
        id[0] == 'P' && id is not ("Pause" or "PageHaut" or "PageBas") ? Legende(id, variante) + Tr(" du pavé numérique") : Legende(id, variante);

    private static string NomAjoutee(byte usage) => usage switch
    {
        >= 0x68 and <= 0x73 => "F" + (usage - 0x68 + 13),
        0x66 => Tr("Marche"),
        0x67 => "=",
        0x7F => Tr("Muet"),
        0x80 => "Vol +",
        0x81 => "Vol -",
        _ => TrF($"n° {usage:X2}"),
    };
}

/// <summary>Décode le rapport de 8 octets du protocole clavier de démarrage (HID 1.11, annexe B).</summary>
public sealed class DecodeurClavier
{
    private readonly HashSet<byte> _enfonces = [];

    /// <summary>Rend les changements depuis le rapport précédent, relâchements d'abord.</summary>
    public List<(byte Usage, bool Enfonce)> Lire(ReadOnlySpan<byte> rapport)
    {
        var changements = new List<(byte, bool)>();
        if (rapport.Length < 8) return changements;
        // 1 à 3 = trop de touches à la fois ou erreur : rien de fiable, on garde l'état connu.
        for (var i = 2; i < 8; i++) if (rapport[i] is >= 1 and <= 3) return changements;

        var maintenant = new HashSet<byte>();
        for (var b = 0; b < 8; b++) if ((rapport[0] & (1 << b)) != 0) maintenant.Add((byte)(0xE0 + b));
        for (var i = 2; i < 8; i++) if (rapport[i] != 0) maintenant.Add(rapport[i]);

        foreach (var u in _enfonces.Where(u => !maintenant.Contains(u)).ToList()) changements.Add((u, false));
        foreach (var u in maintenant.Where(u => !_enfonces.Contains(u))) changements.Add((u, true));
        _enfonces.Clear();
        _enfonces.UnionWith(maintenant);
        return changements;
    }

    public void Oublier() => _enfonces.Clear();
}
