using System.Text;
using System.Text.RegularExpressions;

namespace KeyBrad.Core;

/// <summary>Touche réglée dans le jeu, déjà traduite pour Windows.</summary>
public readonly record struct ToucheJeu(Modificateurs Mods, ushort Vk);

public sealed record FichierJeu(string Chemin, string Profil, IReadOnlyDictionary<string, ToucheJeu?> Touches);

/// <summary>
/// Lit les touches réglées dans un jeu de SCS Software (fichier controls.sii de son dossier, dans Documents). Un
/// preset ne choisit que le nom de ce dossier. LECTURE SEULE : KeyBrad n'écrit jamais dans les dossiers du jeu.
/// </summary>
public sealed partial class LecteurScs
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, LecteurScs> Tous = new(StringComparer.OrdinalIgnoreCase);
    public static LecteurScs Pour(string dossier) => Tous.GetOrAdd(dossier, d => new(d));

    /// <summary>Dossier qui contient ceux des jeux ; réglable pour les essais.</summary>
    public static string Documents { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private readonly string _dossier;
    private LecteurScs(string dossier) => _dossier = dossier;
    private string Racine => Path.Combine(Documents, _dossier);

    private readonly object _verrou = new();
    private FichierJeu? _cache;
    private (string, DateTime, long) _signature;
    private long _verifieA = long.MinValue;

    /// <summary>Profil du jeu modifié en dernier. Relu dès que le fichier change ; <c>null</c> si absent ou illisible.</summary>
    public FichierJeu? Actuel(bool tout_de_suite = false)
    {
        lock (_verrou)
        {
            if (!tout_de_suite && _verifieA != long.MinValue && Environment.TickCount64 - _verifieA < 1000) return _cache;
            _verifieA = Environment.TickCount64;
            try
            {
                // Noms exacts : « steam_profiles(1.62…).bak » est une vieille copie, pas les réglages en cours.
                var f = new[] { "steam_profiles", "profiles" }.Select(d => new DirectoryInfo(Path.Combine(Racine, d))).Where(d => d.Exists)
                    .SelectMany(d => d.GetDirectories()).Select(d => new FileInfo(Path.Combine(d.FullName, "controls.sii"))).Where(x => x.Exists)
                    .MaxBy(x => x.LastWriteTimeUtc);
                if (f is null) { _cache = null; _signature = default; return null; }
                var s = (f.FullName, f.LastWriteTimeUtc, f.Length);
                if (s == _signature) return _cache;
                using var flux = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var r = new StreamReader(flux);
                var touches = Analyser(r.ReadToEnd());
                // Fichier en cours d'écriture par le jeu : on garde la version précédente et on réessaie.
                if (touches.Count == 0) return _cache;
                _cache = new(f.FullName, NomProfil(f.Directory!.Name), touches);
                _signature = s;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* jeu en train d'écrire : prochaine fois */ }
            return _cache;
        }
    }

    /// <summary>Le jeu nomme ses dossiers de profil par le nom du profil, écrit en hexadécimal.</summary>
    public static string NomProfil(string dossier)
    {
        try { return Encoding.UTF8.GetString(Convert.FromHexString(dossier)); }
        catch (FormatException) { return dossier; }
    }

    [GeneratedRegex(@"config_lines\[\d+\]:\s*""mix (\w+) `(.*)`""")] private static partial Regex Ligne();
    [GeneratedRegex(@"^keyboard\.(\w+)\?\d+$")] private static partial Regex Simple();
    [GeneratedRegex(@"^modifier\(\s*(\w+)\s*,\s*keyboard\.(\w+)\?\d+\s*\)$")] private static partial Regex Modifie();

    public static Dictionary<string, ToucheJeu?> Analyser(string texte)
    {
        var d = new Dictionary<string, ToucheJeu?>();
        if (!texte.TrimStart('\uFEFF').StartsWith("SiiNunit", StringComparison.Ordinal)) return d;
        foreach (Match m in Ligne().Matches(texte)) d[m.Groups[1].Value] = Choisir(m.Groups[2].Value);
        return d;
    }

    /// <summary>Première touche de clavier utilisable ; souris, volant et combinaisons particulières sont ignorés.</summary>
    private static ToucheJeu? Choisir(string expression)
    {
        ToucheJeu? avecModif = null;
        foreach (var a in Alternatives(expression))
        {
            if (Simple().Match(a) is { Success: true } s && VersWindows(s.Groups[1].Value) is { } v) return new(0, v);
            if (Modifie().Match(a) is { Success: true } x && Modifs(x.Groups[1].Value) is { } mods && VersWindows(x.Groups[2].Value) is { } w)
            {
                if (mods == 0) return new(0, w);
                avecModif ??= new(mods, w);
            }
        }
        return avecModif;
    }

    private static IEnumerable<string> Alternatives(string e)
    {
        int debut = 0, niveau = 0;
        for (var i = 0; i <= e.Length; i++)
        {
            if (i < e.Length && e[i] == '(') niveau++;
            else if (i < e.Length && e[i] == ')') niveau--;
            else if (i == e.Length || (e[i] == '|' && niveau == 0))
            {
                var m = e[debut..i].Trim();
                if (m != "") yield return m;
                debut = i + 1;
            }
        }
    }

    private static Modificateurs? Modifs(string nom) => nom switch
    {
        "no_modifier" => 0,
        "shift_only" => Modificateurs.Maj,
        "ctrl_only" => Modificateurs.Ctrl,
        "alt_only" => Modificateurs.Alt,
        "cmd_only" => Modificateurs.Win,
        "ctr_shf" => Modificateurs.Ctrl | Modificateurs.Maj,
        "shf_alt" => Modificateurs.Maj | Modificateurs.Alt,
        "ctr_alt" => Modificateurs.Ctrl | Modificateurs.Alt,
        "ctr_shf_alt" => Modificateurs.Ctrl | Modificateurs.Maj | Modificateurs.Alt,
        _ => null,
    };

    // ---------- Noms de touches du jeu ----------

    /// <summary>
    /// Le jeu nomme les touches par POSITION, avec les noms d'un clavier américain : dans son programme,
    /// la table des noms suit l'ordre des codes matériels. « m » est la touche à droite du N, donc la
    /// virgule sur un clavier français. On passe par la disposition de Windows pour retrouver la touche.
    /// </summary>
    private static readonly Dictionary<string, int> Positions = ConstruirePositions();

    private static Dictionary<string, int> ConstruirePositions()
    {
        var d = new Dictionary<string, int>();
        void Suite(int debut, string noms) { foreach (var n in noms.Split(' ')) d[n] = debut++; }
        Suite(0x01, "esc key1 key2 key3 key4 key5 key6 key7 key8 key9 key0 minus equal backspace tab");
        Suite(0x10, "q w e r t y u i o p lbracket rbracket enter lctrl a s d f g h j k l semicolon apostrophe grave");
        Suite(0x2B, "bslash z x c v b n m comma period slash");
        d["space"] = 0x39;
        d["caps"] = 0x3A;
        Suite(0x3B, "f1 f2 f3 f4 f5 f6 f7 f8 f9 f10");
        d["scrollock"] = 0x46;
        d["f11"] = 0x57;
        d["f12"] = 0x58;
        return d;
    }

    /// <summary>Touches dont le code dépend de l'état du verrouillage numérique ou d'un préfixe : données directement.</summary>
    private static readonly Dictionary<string, ushort> Directes = new()
    {
        ["lshift"] = 0xA0, ["rshift"] = 0xA1, ["lctrl"] = 0xA2, ["rctrl"] = 0xA3, ["lalt"] = 0xA4, ["ralt"] = 0xA5, ["lcmd"] = 0x5B, ["rcmd"] = 0x5C,
        ["num0"] = 0x60, ["num1"] = 0x61, ["num2"] = 0x62, ["num3"] = 0x63, ["num4"] = 0x64, ["num5"] = 0x65, ["num6"] = 0x66, ["num7"] = 0x67, ["num8"] = 0x68, ["num9"] = 0x69,
        ["nummultiply"] = 0x6A, ["numplus"] = 0x6B, ["numminus"] = 0x6D, ["numperiod"] = 0x6E, ["numslash"] = 0x6F, ["numenter"] = 0x0D, ["numlock"] = 0x90,
        ["pause"] = 0x13, ["prtscr"] = 0x2C, ["home"] = 0x24, ["end"] = 0x23, ["pgup"] = 0x21, ["pgdn"] = 0x22, ["ins"] = 0x2D, ["del"] = 0x2E,
        ["uarrow"] = 0x26, ["darrow"] = 0x28, ["larrow"] = 0x25, ["rarrow"] = 0x27,
    };

    public static ushort? VersWindows(string nom)
    {
        if (Directes.TryGetValue(nom, out var v)) return v;
        // « f13 » par son nom, ou « x64 » par son code : le jeu appelle « touche utilisateur » ce qu'il ne nomme pas.
        if (nom.Length is 3 && nom[0] == 'f' && int.TryParse(nom[1..], out var f) && f is >= 13 and <= 24) return (ushort)(0x6F + f);
        if (!Positions.TryGetValue(nom, out var code))
        {
            if (nom.Length != 3 || nom[0] != 'x' || !int.TryParse(nom[1..], System.Globalization.NumberStyles.HexNumber, null, out code)) return null;
            if (code >= 0x80) code = 0xE000 | (code - 0x80);
        }
        var vk = TouchesWindows.MapVirtualKey((uint)code, 3);
        return vk == 0 ? null : (ushort)vk;
    }
}
