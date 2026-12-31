using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public class TestsPreset
{
    private static Affectation A(params Etape[] e) => new() { Nom = "n", Couleur = "#112233", Etapes = [.. e] };

    private static Profil Exemple() => new()
    {
        Nom = "Stream",
        Touches =
        {
            ["F1"] = A(new EtapeRaccourci { Mods = Modificateurs.Ctrl, Vk = 0x53, Suite = [0x44] }),
            ["F2"] = A(new EtapeSon { Fichier = @"C:\Users\quelquun\a.mp3" }),
            ["F3"] = A(new EtapeTexte { Texte = "Salut", Valider = true }, new EtapeCommande { Ligne = "calc" }, new EtapeProfil { Profil = "abcd1234" }),
            ["F4"] = A(new EtapeOuvrir { Cible = "plagnito.com" }),
            ["F5"] = A(new EtapeOuvrir { Cible = @"C:\x\y.exe" }),
            ["P5"] = A(new EtapeJeu { Commande = "horn" }),
        },
    };

    private static string Ecrire(bool complet, out int ecartees) =>
        Stockage.Serialiser(Presets.Creer(Exemple(), new FicheClavier { Plan = "ISO105", Nom = "usb", Interface = @"USB\INSTANCE" }, "FR", "Stream", "Essai", complet, out ecartees));

    [Fact]
    public void Partage_sans_chemins_ni_commandes()
    {
        var json = Ecrire(false, out var n);
        Assert.Equal(4, n);
        foreach (var x in new[] { "quelquun", "calc", "y.exe", "abcd1234", "INSTANCE" }) Assert.DoesNotContain(x, json);
        var p = Presets.Analyser(json);
        Assert.Equal(["F1", "F3", "F4", "P5"], p.Touches.Keys);
        Assert.Equal(("Ctrl + S + D", "ISO105", "FR", "Essai"), (p.Touches["F1"].Etapes[0].Resume, p.Plan, p.Lettres, p.Description));
    }

    [Fact]
    public void Sauvegarde_complete_puis_import_prudent()
    {
        var p = Presets.Analyser(Ecrire(true, out var n));
        Assert.Equal(1, n); // seul le lien vers un autre profil ne survit pas
        var (prudent, deplacees, sans) = Presets.Adapter(p, PlanClavier.Compact, complet: false, deplacer: true);
        Assert.Equal(["F1", "F3", "F4", "F6"], prudent.Touches.Keys);
        Assert.Equal("F6", deplacees["P5"]); // pas de pavé numérique ici : première touche libre
        Assert.Empty(sans);
        Assert.Single(prudent.Touches["F3"].Etapes);
        var (tout, _, reste) = Presets.Adapter(p, PlanClavier.Compact, complet: true, deplacer: false);
        Assert.Equal(["F1", "F2", "F3", "F4", "F5"], tout.Touches.Keys);
        Assert.Equal(["P5"], reste);
        Assert.Equal(2, p.Touches["F3"].Etapes.Count); // le preset montré à l'écran reste entier
    }

    [Fact]
    public void L_avertissement_montre_chaque_commande_en_entier_et_rien_d_autre()
    {
        var longue = "powershell -Command \"" + new string('a', 3000) + "\" & del fin.txt";
        var a = new Affectation { Etapes = [new EtapeCommande { Ligne = longue }, new EtapeTexte { Texte = "bonjour" }, new EtapeOuvrir { Cible = "https://plagnito.com" }] };
        a.Pour(Geste.Long).Add(new EtapeOuvrir { Cible = @"C:\x\outil.exe", Arguments = "/tout /effacer" });
        var l = Presets.Lancements(new Dictionary<string, Affectation> { ["F1"] = a, ["F2"] = new() { Etapes = [new EtapeTexte { Texte = "x" }] } }).ToList();
        Assert.Equal([("F1", Geste.Court), ("F1", Geste.Long)], l.Select(x => (x.Touche, x.Geste)));
        Assert.EndsWith(longue, l[0].Ligne);
        Assert.EndsWith(@"C:\x\outil.exe /tout /effacer", l[1].Ligne);
    }

    [Theory]
    [InlineData("echo ok", "echo ok")]
    [InlineData("a  b", "a  b")]
    [InlineData("echo ok          & del x", "echo ok [10 espaces] & del x")]
    [InlineData("echo ok\r\ndel x", "echo ok[U+000D][U+000A]del x")]
    [InlineData("a\u202Eexe.txt\u200B", "a[U+202E]exe.txt[U+200B]")]
    public void Une_commande_ne_peut_pas_cacher_sa_fin(string ligne, string montree) => Assert.Equal(montree, Presets.Lisible(ligne));

    private static EtapeRaccourci R(ushort vk, Modificateurs m = 0, params ushort[] suite) => new() { Vk = vk, Mods = m, Suite = suite };

    [Fact]
    public void Une_commande_tapee_au_clavier_compte_comme_une_commande()
    {
        static EtapeTexte T(string s, bool valider = false) => new() { Texte = s, Valider = valider };
        Etape[][] oui =
        [
            [R(0x52, Modificateurs.Win), new EtapePause(), T("cmd /c del x", true)],
            [R(0x52, Modificateurs.Win), T("cmd\n")],
            [R(0x5B), T("calc"), new EtapePause(), R(0x0D)],
            [R(0x1B, Modificateurs.Ctrl), T("calc"), R(0x0D)],
            [R(0x52, Modificateurs.Win), R(0x43), R(0x4D), R(0x44), R(0x0D)],
            [R(0x52, Modificateurs.Win), R(0x43, 0, 0x4D, 0x44, 0x0D)],
            [T("cmd"), R(0x52, Modificateurs.Win), R(0x56, Modificateurs.Ctrl), R(0x0D)],
        ];
        Etape[][] non =
        [
            [T("gg", true)],
            [R(0x44, Modificateurs.Win)],
            [R(0x45, Modificateurs.Win), R(0x0D)],
            [T("bonjour", true), R(0x44, Modificateurs.Win)],
            [R(0x52, Modificateurs.Win), T("cmd")],
        ];
        Assert.All(oui, s => Assert.Single(Presets.Tapees(s)));
        Assert.All(non, s => Assert.Empty(Presets.Tapees(s)));
    }

    [Fact]
    public void Une_commande_tapee_est_montree_en_une_ligne_et_ecartee_d_elle_meme()
    {
        var a = new Affectation { Etapes = [new EtapeTexte { Texte = "avant" }, R(0x52, Modificateurs.Win), new EtapePause(), new EtapeTexte { Texte = "cmd /c del x", Valider = true }, new EtapeMedia()] };
        var p = new Preset { Format = Preset.Signature, Nom = "x", Plan = PlanClavier.Complet.Id, Touches = new() { ["F5"] = a } };
        var l = Assert.Single(Presets.Lancements(p.Touches));
        Assert.Contains("cmd /c del x", l.Ligne);
        Assert.Contains(" → ", l.Ligne);
        var sans = Presets.Adapter(p, PlanClavier.Complet, false, false).Profil.Touches["F5"].Etapes;
        Assert.Equal([typeof(EtapeTexte), typeof(EtapeMedia)], sans.Select(e => e.GetType()));
        Assert.Equal(5, Presets.Adapter(p, PlanClavier.Complet, true, false).Profil.Touches["F5"].Etapes.Count);
        Assert.Equal(5, a.Etapes.Count);
    }

    [Fact]
    public void Ce_qui_peut_lancer_un_programme_est_signale()
    {
        foreach (var cible in new[] { "calc.exe", "file:///C:/x.bat", "ms-settings:", @"\\serveur\x", "javascript:alert(1)" })
            Assert.Equal((cible, Risque.Execute), (cible, Presets.Evaluer(new EtapeOuvrir { Cible = cible })));
        Assert.Equal(Risque.Execute, Presets.Evaluer(new EtapeCommande { Ligne = "x" }));
        Assert.Equal(Risque.ARegarder, Presets.Evaluer(new EtapeOuvrir { Cible = "https://plagnito.com" }));
        Assert.Equal(Risque.ARegarder, Presets.Evaluer(new EtapeRaccourci { Mods = Modificateurs.Win, Vk = 0x52 }));
        Assert.Equal(Risque.ARegarder, Presets.Evaluer(new EtapeRaccourci { Vk = 0x41, Suite = [0x0D] }));
        Assert.Equal(Risque.ARegarder, Presets.Evaluer(new EtapeTexte { Texte = "cmd\n" }));
        Assert.Equal(Risque.Aucun, Presets.Evaluer(new EtapeTexte { Texte = "bonjour" }));
        Assert.EndsWith("fin »", Presets.Detailler(new EtapeTexte { Texte = new string('a', 300) + "fin" })); // jamais abrégé
    }

    [Theory]
    [InlineData("pas du json")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("""{"touches":{"F1":{"nom":"a"}}}""")]
    [InlineData("""{"format":"keybrad-preset","version":9,"touches":{"F1":{"nom":"a"}}}""")]
    [InlineData("""{"format":"keybrad-preset","touches":null}""")]
    [InlineData("""{"format":"keybrad-preset","touches":{"F1":{"etapes":[{"type":"inconnu"}]}}}""")]
    [InlineData("""{"format":"keybrad-preset","touches":{"F1":{"etapes":[{"type":"raccourci","vk":231}]}}}""")]
    public void Fichier_douteux_refuse_avec_un_message(string json) => Assert.Throws<PresetInvalide>(() => Presets.Analyser(json));

    [Fact]
    public void Contenu_bizarre_remis_d_aplomb()
    {
        var p = Presets.Analyser("""
            {"format":"keybrad-preset","nom":"  A\nB  ","description":null,"touches":{
              "F1":{"nom":null,"couleur":"rouge","icone":"abc","etapes":[null,{"type":"pause","millisecondes":99999999},{"type":"raccourci","vk":65,"suite":null}]},
              "../x":{"nom":"z"}, "F2":null, "Z9":{"nom":"ailleurs"}}}
            """);
        Assert.Equal(("A B", ""), (p.Nom, p.Description));
        Assert.Equal(["F1", "Z9"], p.Touches.Keys);
        Assert.Equal(("", ""), (p.Touches["F1"].Couleur, p.Touches["F1"].Icone));
        Assert.Equal(["Attendre 60000 ms", "A"], p.Touches["F1"].Etapes.Select(e => e.Resume));
        Assert.False(Disposition.Connue("Z9"));
        Assert.Equal(["Z9"], Presets.Adapter(p, PlanClavier.Compact, true, false).SansPlace);
    }
}
