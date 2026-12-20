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
