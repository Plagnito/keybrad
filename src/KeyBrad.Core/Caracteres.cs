using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace KeyBrad.Core;

/// <summary>Un signe visible : il peut tenir sur plusieurs codes (émoji, drapeau, lettre et son accent).</summary>
public sealed class Caractere(string signe, string? nom = null)
{
    private string? _nom = nom;
    public string Signe { get; } = signe;
    /// <summary>Nom donné par Windows : en français pour la plupart, en anglais pour les émojis et quand KeyBrad est en anglais.</summary>
    public string Nom => _nom ??= Caracteres.Nommer(Signe);
    public string Infobulle => $"{Nom}\n{Caracteres.Codes(Signe)}".Trim();
    public override string ToString() => Signe;
}

public sealed record GroupeCaracteres(string Nom, IReadOnlyList<Caractere> Signes);

/// <summary>Les caractères proposés au choix ; tous les autres s'obtiennent en les collant ou par leur code Unicode.</summary>
public static partial class Caracteres
{
    public static IReadOnlyList<GroupeCaracteres> Groupes { get; } =
    [
        Groupe("Lettres françaises", "éèêëàâäçùûüîïôöœæÿÉÈÊËÀÂÄÇÙÛÜÎÏÔÖŒÆŸ«»’"),
        Groupe("Ponctuation", "«»“”„‘’‚‹›–—…•·†‡§¶°ªº¦|\\~^`´¨@#&_{}[]¿¡", (0xA1, 0xBF), (0x2010, 0x205E), (0x2E00, 0x2E5D)),
        Groupe("Monnaies", "€$£¥¢₿₽₹₩₺₴₫¤ƒ", (0x20A0, 0x20C0)),
        Groupe("Calcul", "±×÷≠≈≤≥∞√∑∏∫∂∆∇∈∉∩∪⊂∅∀∃¬∧∨‰µ", (0x2200, 0x22FF), (0x27C0, 0x27EF), (0x2A00, 0x2AFF)),
        Groupe("Chiffres et fractions", "¹²³⁴⁵⁶⁷⁸⁹⁰¼½¾", (0x2070, 0x209C), (0x2150, 0x218B), (0x2460, 0x249B), (0x24EA, 0x24FF), (0x2776, 0x2793)),
        Groupe("Flèches", "←→↑↓↔↕⇐⇒⇑⇓⇔➜➤", (0x2190, 0x21FF), (0x27F0, 0x27FF), (0x2794, 0x27BE), (0x2900, 0x297F), (0x2B00, 0x2B11), (0x2B30, 0x2B4F), (0x2B5A, 0x2B73)),
        Groupe("Symboles", "©®™✓✗★☆♥♦♣♠♪♫☀☁☂☎", (0x2600, 0x26FF), (0x2701, 0x2775), (0x2100, 0x214F), (0x2B50, 0x2B59)),
        Groupe("Formes", "■□▲▼◆○●", (0x25A0, 0x25FF), (0x2580, 0x259F), (0x2B12, 0x2B2F)),
        Groupe("Cadres", "", (0x2500, 0x257F)),
        Groupe("Technique", "⌘⌥⏎⌫⎋", (0x2300, 0x23FF), (0x2400, 0x2426)),
        Groupe("Jeux et musique", "♔♕♖♗♘♙♚♛♜♝♞♟♩♪♫♬♭♮♯⚀⚁⚂⚃⚄⚅", (0x1F0A1, 0x1F0DF), (0x1F000, 0x1F02B), (0x1F030, 0x1F093)),
        Groupe("Émojis : visages", "", (0x1F600, 0x1F644), (0x1F910, 0x1F917), (0x1F920, 0x1F925), (0x1F927, 0x1F92F), (0x1F970, 0x1F97A), (0x1F9D0, 0x1F9D0),
            (0x1FAE0, 0x1FAE9), (0x1F479, 0x1F47F), (0x1F480, 0x1F480), (0x1F4A9, 0x1F4A9), (0x1F916, 0x1F916)),
        Groupe("Émojis : gestes et personnes", "✊✋✌️✍️☝️", (0x1F440, 0x1F478), (0x1F481, 0x1F487), (0x1F590, 0x1F596), (0x1F645, 0x1F64F), (0x1F918, 0x1F91F), (0x1F926, 0x1F926),
            (0x1F930, 0x1F93E), (0x1F9B5, 0x1F9BB), (0x1F9D1, 0x1F9DF), (0x1FAC0, 0x1FAC5), (0x1FAF0, 0x1FAF8)),
        Groupe("Émojis : cœurs et signes", "❤️🧡💛💚💙💜🖤🤍🤎💔❣️💕💞💓💗💖💘💝💟✅❌❓❔❗❕⭕🚫💯✨⭐🌟💫⚡🔥💥💢💦💤⚠️☢️☣️♻️✔️✖️➕➖➗♾️‼️⁉️🔴🟠🟡🟢🔵🟣🟤⚫⚪🟥🟧🟨🟩🟦🟪🟫⬛⬜0️⃣1️⃣2️⃣3️⃣4️⃣5️⃣6️⃣7️⃣8️⃣9️⃣🔟#️⃣*️⃣▶️⏸️⏹️⏺️⏭️⏮️⏩⏪🔀🔁🔂🆕🆓🆗🆘🔞",
            (0x1F493, 0x1F49F), (0x1F500, 0x1F53D), (0x1F170, 0x1F19A)),
        Groupe("Émojis : animaux et nature", "", (0x1F400, 0x1F43F), (0x1F980, 0x1F9AE), (0x1FAB0, 0x1FABF), (0x1FACE, 0x1FACF), (0x1F330, 0x1F344), (0x1F490, 0x1F490), (0x1F300, 0x1F32C)),
        Groupe("Émojis : nourriture", "☕", (0x1F345, 0x1F37F), (0x1F32D, 0x1F32F), (0x1F950, 0x1F96F), (0x1F9C0, 0x1F9CB), (0x1FAD0, 0x1FADF)),
        Groupe("Émojis : fêtes, sports et jeux", "⚽⚾⛳⛸️⛷️", (0x1F380, 0x1F3D3), (0x1F3F8, 0x1F3FA), (0x1F93F, 0x1F94F), (0x1F0CF, 0x1F0CF), (0x1F9E9, 0x1F9E9), (0x1FA80, 0x1FA89)),
        Groupe("Émojis : voyages et lieux", "✈️⛽⛵⚓⛺⛪⛲", (0x1F680, 0x1F6FC), (0x1F3D4, 0x1F3F0), (0x1F5FA, 0x1F5FF), (0x1F54B, 0x1F54D)),
        Groupe("Émojis : objets", "⌚⌛⏰⏱️⏳✂️✏️✒️✉️☎️⚙️⚖️⚔️⛏️", (0x1F451, 0x1F462), (0x1F484, 0x1F484), (0x1F488, 0x1F489), (0x1F48A, 0x1F48F), (0x1F4A0, 0x1F4A8), (0x1F4AA, 0x1F4FF), (0x1F54E, 0x1F58D),
            (0x1F5A4, 0x1F5F3), (0x1F9AF, 0x1F9AF), (0x1F9E0, 0x1F9FF), (0x1FA70, 0x1FA7C), (0x1FA8F, 0x1FAAE)),
        new(Tr("Drapeaux"), Drapeaux()),
        Groupe("Latin, autres langues", "", (0xC0, 0xFF), (0x100, 0x24F), (0x1E00, 0x1EFF)),
        Groupe("Grec", "", (0x391, 0x3C9), (0x370, 0x390), (0x3CA, 0x3FF), (0x1F00, 0x1FFE)),
        Groupe("Cyrillique", "", (0x410, 0x44F), (0x400, 0x40F), (0x450, 0x52F)),
        Groupe("Arménien et géorgien", "", (0x531, 0x58A), (0x10A0, 0x10FF)),
        Groupe("Hébreu", "", (0x5D0, 0x5F4)),
        Groupe("Arabe", "", (0x60C, 0x64A), (0x660, 0x6D3)),
        Groupe("Japonais", "", (0x3041, 0x3096), (0x30A1, 0x30FF), (0x3001, 0x3020)),
        Groupe("Coréen", "", (0x3131, 0x318E)),
        Groupe("Phonétique", "", (0x250, 0x2AF), (0x1D00, 0x1D7F), (0x2B0, 0x2FF)),
        Groupe("Lettres décoratives", "", (0x249C, 0x24E9), (0x1D400, 0x1D7FF)),
        Groupe("Braille", "", (0x2800, 0x28FF)),
    ];

    /// <summary>D'abord les plus demandés, puis les familles entières, sans ce qui ne s'affiche pas seul.</summary>
    private static GroupeCaracteres Groupe(string nom, string premiers, params (int De, int A)[] plages) =>
        new(Tr(nom), [.. Decouper(premiers).Concat(plages.SelectMany(p => Enumerable.Range(p.De, p.A - p.De + 1)).Where(Visible).Select(c => new Rune(c).ToString()))
            .DistinctBy(s => s.Replace("\uFE0F", "")).Select(s => new Caractere(s))]);

    private static bool Visible(int code) => Rune.IsValid(code) && code is not (>= 0x1F3FB and <= 0x1F3FF) && Rune.GetUnicodeCategory(new Rune(code)) is not
        (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate
        or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
        or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    /// <summary>Un drapeau est le code du pays écrit en lettres spéciales. Windows montre ces lettres, les autres le drapeau.</summary>
    private static List<Caractere> Drapeaux()
    {
        var codes = CultureInfo.GetCultures(CultureTypes.SpecificCultures).Select(c => c.Name.Split('-')[^1])
            .Where(c => c is [>= 'A' and <= 'Z', >= 'A' and <= 'Z']).Append("EU").Distinct();
        return [.. codes.Select(c => (Code: c, Pays: NommerPays(c))).OrderBy(p => p.Pays, StringComparer.Create(CultureInfo.GetCultureInfo(Code == "en" ? "en-GB" : "fr-FR"), true))
            .Select(p => new Caractere(string.Concat(p.Code.Select(l => new Rune(0x1F1E6 + l - 'A').ToString())), Tr("Drapeau : ") + p.Pays))];
    }

    private static unsafe string NommerPays(string code)
    {
        var b = stackalloc char[200];
        var erreur = 0;
        try { return uloc_getDisplayCountry("und_" + code, Langue.Code, b, 200, &erreur) is > 0 and var l && erreur <= 0 ? new string(b, 0, l) : code; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return code; }
    }

    public static IEnumerable<string> Decouper(string texte)
    {
        var e = StringInfo.GetTextElementEnumerator(texte);
        while (e.MoveNext()) yield return e.GetTextElement();
    }

    /// <summary>« U+20AC » donne « € » ; le reste est pris tel quel. Null si le code n'existe pas.</summary>
    public static string? Lire(string saisie)
    {
        var s = saisie.Trim();
        if (!s.StartsWith("U+", StringComparison.OrdinalIgnoreCase) || s.Length == 2) return s == "" ? null : s;
        return int.TryParse(s.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) && code >= 0x20
            && Rune.IsValid(code) ? new Rune(code).ToString() : null;
    }

    public static string Codes(string signe) => string.Join(" ", signe.EnumerateRunes().Select(r => $"U+{r.Value:X4}"));

    // ---------- Noms ----------

    [LibraryImport("getuname.dll")] private static unsafe partial int GetUName(ushort code, char* nom);
    [LibraryImport("icu.dll", StringMarshalling = StringMarshalling.Utf8)] private static unsafe partial int uloc_getDisplayCountry(string pays, string langue, char* nom, int taille, int* erreur);
    [LibraryImport("icu.dll")] private static unsafe partial int u_charName(int code, int choix, byte* nom, int taille, int* erreur);

    internal static unsafe string Nommer(string signe)
    {
        if (!Rune.TryGetRuneAt(signe, 0, out var r)) return "";
        try
        {
            if (r.IsBmp && Code != "en") // Windows répond dans sa propre langue
            {
                var b = stackalloc char[1024];
                b[0] = '\0';
                GetUName((ushort)r.Value, b);
                if (new string(b) is { Length: > 0 } n) return n;
            }
            var o = stackalloc byte[256];
            var erreur = 0;
            return u_charName(r.Value, 0, o, 256, &erreur) is > 0 and var l && erreur <= 0 ? Encoding.ASCII.GetString(o, l).ToLowerInvariant() : "";
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return ""; }
    }

    // ---------- Recherche ----------

    private static readonly Lazy<List<(Caractere C, string Cle)>> Index = new(() =>
        [.. Groupes.SelectMany(g => g.Signes.Select(c => (c, " " + Simplifier(c.Nom + " " + g.Nom)))).DistinctBy(x => x.c.Signe)]);

    /// <summary>Sans accents ni majuscules : « Flèche » et « fleche » se valent.</summary>
    private static string Simplifier(string s) => new([.. s.ToLowerInvariant().Replace("œ", "oe").Replace("æ", "ae").Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(c => char.IsLetterOrDigit(c) ? c : ' ')]);

    /// <summary>Les émojis n'ont de nom qu'en anglais dans Windows : les mots courants sont traduits ici.</summary>
    private static readonly Dictionary<string, string[]> DepuisFrancais = Lexique("""
        abeille=honeybee|alerte=warning,police|ampoule=bulb|anniversaire=birthday|arbre=tree|arc=rainbow|argent=money|avion=airplane|baleine=whale|ballon=ball,soccer|banane=banana|batterie=battery,drum|bebe=baby
        bisou=kiss|bombe=bomb|bouche=mouth|bras=biceps|cadeau=present|cadenas=lock|cafe=beverage|camion=truck,lorry|casque=headphone,helmet|champignon=mushroom|chat=cat|cheval=horse|chien=dog|ciseaux=scissors|clavier=keyboard
        cle=key,wrench|clin=winking|cloche=bell|cochon=pig|coeur=heart|colere=angry,rage,pouting|coche=check|content=smiling|couronne=crown|crane=skull|crayon=pencil|croix=cross|danse=dancer|dent=tooth|diable=horns,imp
        doigt=finger,index|dragon=dragon|eau=water|eclair=voltage,lightning|ecran=screen,monitor,television|epee=sword|etoile=star|explosion=collision|fantome=ghost|femme=woman|fete=party|feu=fire|feuille=leaf,page
        fleur=flower,blossom,tulip,rose|fraise=strawberry|fromage=cheese|fusee=rocket|gateau=cake|glace=ice|homme=man|horloge=clock|interdit=prohibited,entry|jeu=game|lapin=rabbit|larme=tear,crying|livre=book|loup=wolf
        lune=moon|lunettes=glasses,eyeglasses|main=hand|maison=house|manette=game|medaille=medal|micro=microphone|mignon=smiling|montagne=mountain|moto=motorcycle|musique=musical|neige=snow,snowflake|nuage=cloud|oeil=eye
        oiseau=bird|ordinateur=computer|ours=bear|pain=bread|panneau=sign|papillon=butterfly|parapluie=umbrella|pleure=crying|pleurer=crying|pluie=rain,umbrella|poisson=fish|poing=fist,fisted|police=police|pomme=apple|pouce=thumbs|poule=chicken
        priere=folded|radio=radio|renard=fox|reveil=alarm|rire=joy,laughing,grinning|robot=robot|roi=king,crown|route=road,motorway|serpent=snake|singe=monkey|soleil=sun|souris=mouse|sourire=smiling,grinning|telephone=telephone,phone
        tete=face,head|tigre=tiger|tortue=turtle|train=train,railway|triste=disappointed,crying,pensive,frowning|trophee=trophy|vache=cow|velo=bicycle|verre=glass|vin=wine|visage=face|voiture=automobile,car|yeux=eyes,eye|biere=beer|chaud=hot|froid=cold
        fleche=arrow|droite=right|gauche=left|haut=up|bas=down|noir=black|blanc=white|rouge=red|bleu=blue|vert=green|jaune=yellow|violet=purple|marron=brown
        """);

    /// <summary>En anglais, le nom officiel n'est pas toujours le mot qu'on tape : « car » s'appelle « automobile ».</summary>
    private static readonly Dictionary<string, string[]> DepuisAnglais = Lexique("""
        alarm=clock|angry=pouting,rage|bee=honeybee|bike=bicycle|bin=wastebasket|boat=ship,sailboat|car=automobile|cart=trolley|coffee=beverage|cold=freezing,snowflake|congrats=popper,confetti|cool=sunglasses|cry=crying,tear|dollar=dollar,money
        email=envelope|football=soccer,football|forbidden=prohibited,entry|fun=joy,laughing|game=game,joystick|gift=present|glasses=eyeglasses,sunglasses|gun=pistol|handshake=handshake,shaking|happy=smiling,grinning|hello=waving|hi=waving
        house=house,home|idea=bulb|king=king,crown|laugh=laughing,joy|light=light,bulb|lightning=voltage,lightning|like=thumbs|lock=lock,padlock|lol=joy,laughing|love=heart,love|luck=clover|mail=envelope,mailbox|medal=medal|mic=microphone
        money=money,banknote|moon=moon|motorbike=motorcycle|mute=muted,cancellation|ok=ok,check|party=party,confetti|phone=phone,telephone|pin=pushpin,pin|plane=airplane|poo=poo|pray=folded|query=question|recycle=recycling|rich=money
        sad=disappointed,crying,pensive,frowning|scared=fearful,screaming|search=magnifying|settings=gear|sick=thermometer,nauseated|skull=skull|sleep=sleeping,zzz|smile=smiling,smile,grinning|speaker=speaker|star=star|stop=stop,octagonal,prohibited
        strong=biceps|sun=sun|thanks=folded|tick=check|tv=television|unhappy=disappointed,frowning|warning=warning|win=trophy|wink=winking|wow=astonished|wrong=cross|yes=check,thumbs|no=cross,prohibited,no
        """);

    private static Dictionary<string, string[]> Lexique(string texte) => texte.Split(['|', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1].Split(','));

    /// <summary>Tous les mots doivent y être ; ceux dont le nom contient le mot entier passent devant.</summary>
    public static IReadOnlyList<Caractere> Chercher(string texte, int maximum = 400)
    {
        if (Lire(texte) is not { } brut) return [];
        // Le signe lui-même, collé ou donné par son code.
        var exact = Decouper(brut).Count() == 1 && !char.IsAsciiLetterOrDigit(brut[0]) ? new[] { new Caractere(brut) } : [];
        var mots = Simplifier(brut).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => (Code == "en" ? DepuisAnglais : DepuisFrancais).TryGetValue(m, out var a) ? [m, .. a] : new[] { m }).ToList();
        if (mots.Count == 0) return exact;
        // Au début d'un mot seulement : « or » ne doit pas trouver « north ».
        var trouves = Index.Value.Where(x => mots.All(m => m.Any(v => x.Cle.Contains(" " + v))))
            .OrderByDescending(x => mots.Count(m => m.Any(v => (x.Cle + " ").Contains(" " + v + " ")))).Select(x => x.C);
        return [.. exact.Concat(trouves).DistinctBy(c => c.Signe).Take(maximum)];
    }
}
