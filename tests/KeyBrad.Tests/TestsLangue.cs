using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public partial class TestsLangue
{
    private static readonly string Src = Path.GetFullPath(Path.Combine(Ici(), "..", "..", "..", "src"));
    private static string Ici([CallerFilePath] string f = "") => f;
    private static IEnumerable<string> Fichiers(string motif) => Directory.GetFiles(Src, motif, SearchOption.AllDirectories)
        .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && Path.GetFileName(f) != "Langue.cs");
    private static readonly Dictionary<string, string> Anglais = Langue.Anglais();

    [GeneratedRegex("""\bTrF?\(\$?"|\bNombre\([^"\n]*?, (?=")""")] private static partial Regex Appel();
    [GeneratedRegex(@"\{l:T '((?:\\.|[^'\\])*)'\}")] private static partial Regex EnXaml();
    [GeneratedRegex(@"\{\d+(:[^}]*)?\}")] private static partial Regex Trou();

    /// <summary>La clé du texte qui commence à cette place : chaque trou devient {0}, {1}…</summary>
    private static string Cle(string s, int i, bool aTrous)
    {
        var cle = new StringBuilder();
        for (var n = 0; s[i] != '"'; i++)
        {
            if (s[i] == '\\') { i++; cle.Append(s[i] == 'n' ? '\n' : s[i]); continue; }
            if (!aTrous || s[i] != '{') { cle.Append(s[i]); continue; }
            var (niveau, guillemets, format) = (0, false, -1);
            for (i++; guillemets || niveau > 0 || s[i] != '}'; i++)
            {
                if (s[i] == '"') guillemets = !guillemets;
                else if (guillemets) continue;
                else if (s[i] is '(' or '[' or '{') niveau++;
                else if (s[i] is ')' or ']' or '}') niveau--;
                else if (s[i] == ':' && niveau == 0 && format < 0) format = i;
            }
            cle.Append($"{{{n++}{(format < 0 ? "" : s[format..i])}}}");
        }
        return cle.ToString();
    }

    private static IEnumerable<(string Fichier, string Cle)> Cles()
    {
        foreach (var f in Fichiers("*.cs"))
        {
            var s = File.ReadAllText(f);
            foreach (Match m in Appel().Matches(s))
            {
                if (m.Value.StartsWith("Nombre"))
                {
                    var mot = Cle(s, m.Index + m.Length + 1, false);
                    yield return (f, mot);
                    yield return (f, mot + "s");
                }
                else yield return (f, Cle(s, m.Index + m.Length, m.Value.StartsWith("TrF")));
            }
        }
        foreach (var f in Fichiers("*.xaml"))
            foreach (Match m in EnXaml().Matches(File.ReadAllText(f))) yield return (f, System.Net.WebUtility.HtmlDecode(Regex.Unescape(m.Groups[1].Value)));
    }

    [Fact]
    public void ChaqueTexteAUneTraduction()
    {
        var l = Cles().ToList();
        Assert.True(l.Count > 700, $"{l.Count} textes seulement : le relevé ne lit plus le code.");
        Assert.Empty(l.Where(x => !Anglais.ContainsKey(x.Cle)).Select(x => $"{Path.GetFileName(x.Fichier)} : {x.Cle}").Distinct());
    }

    [Fact]
    public void LesTrousSontLesMemesDansLesDeuxLangues()
    {
        static string Trous(string s) => string.Join(' ', Trou().Matches(s).Select(m => m.Value).Order(StringComparer.Ordinal));
        Assert.Empty(Anglais.Where(x => Trous(x.Key) != Trous(x.Value)).Select(x => x.Key));
        // Les morceaux de phrase se collent : l'espace du bord compte.
        Assert.Empty(Anglais.Where(x => x.Value.Trim() == "" || x.Key[0] == ' ' && x.Key.Length > 3 != (x.Value[0] == ' ' && x.Key.Length > 3) || x.Key[^1] == ' ' != (x.Value[^1] == ' ')).Select(x => x.Key));
        Assert.Empty(Anglais.Where(x => x.Value.IndexOfAny(['«', '»', 'è', 'ê', 'à', 'ù']) >= 0).Select(x => x.Value));
    }

    /// <summary>Un texte français ajouté sans Tr resterait français pour tout le monde.</summary>
    [Fact]
    public void AucunTexteFrancaisOublie()
    {
        // Listes traduites d'un bloc, ou outils de développement.
        string[] ailleurs = ["Captures.cs", "ExemplesDessin.cs", "Caracteres.cs", "Disposition.cs", "TouchesWindows.cs"];
        var oublis = new List<string>();
        foreach (var f in Fichiers("*.cs").Where(f => !ailleurs.Contains(Path.GetFileName(f))))
            foreach (var ligne in File.ReadLines(f).Select(l => l.Trim()).Where(l => !l.StartsWith("//")))
            {
                // Un nom de ressource traduit plante la fenêtre, en anglais seulement.
                if (Regex.IsMatch(ligne, @"FindResource\([^;]*?\bTr\(") && !Regex.IsMatch(ligne, @"FindResource\(""\w+""\)")) oublis.Add($"{Path.GetFileName(f)} : {ligne}");
                foreach (Match m in Regex.Matches(ligne, """(?<!Tr\()(?<!TrF\(\$)"[^"]*(?:[éèêàùçôîû«»]|[a-z]'[a-z])[^"]*""" + "\""))
                    if (!ligne[..m.Index].Contains("//") && !ligne[..m.Index].Contains("Tr(\"") && !ligne[..m.Index].Contains("TrF($\"") && !m.Value.Contains("Titres likés") && !m.Value.Contains("Toute la bibliothèque") && !m.Value.Contains("Égaliseur éteint")
                        && !m.Value.Contains("Français") && !ligne.Contains("Name = ")) oublis.Add($"{Path.GetFileName(f)} : {m.Value}");
            }
        foreach (var f in Fichiers("*.xaml"))
            foreach (Match m in Regex.Matches(File.ReadAllText(f), """\b(Text|Content|ToolTip|Title|Header|AutomationProperties\.Name)="([^"{]*[A-Za-zÀ-ÿ]{3}[^"]*)\x22"""))
                if (!new[] { "PlagniDeck", "Ctrl", "Alt", "Win", "Ctrl + C", "Ctrl + V", "shutdown /s /t 60", "Langue / Language" }.Contains(m.Groups[2].Value) && !m.Value.Contains("&#x"))
                    oublis.Add($"{Path.GetFileName(f)} : {m.Value}");
        Assert.Empty(oublis);
    }

    /// <summary>KeyBrad.Core chargé à part : la langue se choisit une fois, les autres essais gardent le français.</summary>
    private static Assembly CoeurEnAnglais()
    {
        var a = new AssemblyLoadContext("anglais").LoadFromAssemblyPath(typeof(Langue).Assembly.Location);
        a.GetType("KeyBrad.Core.Langue")!.GetMethod("Choisir")!.Invoke(null, ["en"]);
        return a;
    }

    [Fact]
    public void EnAnglaisLesListesLeSontAussi()
    {
        var a = CoeurEnAnglais();
        dynamic touches = a.GetType("KeyBrad.Core.TouchesWindows")!.GetProperty("Toutes")!.GetValue(null)!;
        var noms = new List<string>();
        foreach (var t in touches) if ((int)t.Vk is < 0xBA or > 0xE2) { noms.Add(t.Nom); noms.Add(t.Groupe); }
        Assert.Contains("Left arrow", noms);
        Assert.Contains("Num 5", noms);
        Assert.DoesNotContain(noms, n => Regex.IsMatch(n, "[À-ÿ]|Pavé|gauche|droit|Maj"));
        var legende = a.GetType("KeyBrad.Core.Disposition")!.GetMethod("Legende")!;
        Assert.DoesNotContain(PlanClavier.Complet.Touches, t => Regex.IsMatch((string)legende.Invoke(null, [t.Id, "UK"])!, "[À-ÿ]|Maj|Retour|Suppr|Fin|Impr"));
        dynamic groupes = a.GetType("KeyBrad.Core.Caracteres")!.GetProperty("Groupes")!.GetValue(null)!;
        foreach (var g in groupes) Assert.DoesNotMatch("[À-ÿ]", (string)g.Nom);
    }

    [Theory]
    [InlineData("arrow", "→"), InlineData("heart", "❤️"), InlineData("euro", "€"), InlineData("car", "🚗"), InlineData("happy", "😀"), InlineData("flag france", "🇫🇷"), InlineData("flag germany", "🇩🇪")]
    [InlineData("e acute", "é"), InlineData("coffee", "☕"), InlineData("gift", "🎁"), InlineData("bike", "🚲"), InlineData("tick", "✅")]
    public void CaractereTrouveEnAnglais(string texte, string attendu)
    {
        dynamic l = CoeurEnAnglais().GetType("KeyBrad.Core.Caracteres")!.GetMethod("Chercher")!.Invoke(null, [texte, 400])!;
        var signes = new List<string>();
        foreach (var c in l) signes.Add(c.Signe);
        Assert.Contains(attendu, signes);
    }

    [Fact]
    public void LeChoixEnregistreSeLitAvantLeReste()
    {
        var d = Directory.CreateTempSubdirectory("keybrad-langue").FullName;
        try
        {
            Assert.Null(Langue.Enregistree(d));
            var s = new Stockage(d);
            var r = s.Lire();
            r.Langue = "en";
            File.WriteAllText(s.Fichier, Stockage.Serialiser(r));
            Assert.Equal("en", Langue.Enregistree(d));
            File.WriteAllText(s.Fichier, "{abîmé");
            Assert.Null(Langue.Enregistree(d));
            Assert.Equal(CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en", Langue.Pour(""));
        }
        finally { Directory.Delete(d, true); }
    }
}
