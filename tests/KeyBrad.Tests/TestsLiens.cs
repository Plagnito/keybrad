using KeyBrad.App;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public class TestsLiens
{
    [Theory]
    [InlineData("keybrad://preset/navigateur-web", "keybrad://preset/navigateur-web")]
    [InlineData("keybrad:preset/navigateur-web/", "keybrad://preset/navigateur-web")]
    [InlineData("keybrad://extension/vlc", null)]
    [InlineData("keybrad://claviers/", "keybrad://claviers")]
    [InlineData("keybrad://claviers", "keybrad://claviers")]
    [InlineData("https://preset/navigateur-web", null)]
    [InlineData("keybrad://preset/../../x", null)]
    [InlineData("keybrad://preset/a b", null)]
    [InlineData("keybrad://preset/", null)]
    [InlineData("keybrad://preset/abc?x=1", null)]
    [InlineData("keybrad://preset/abc\n", null)]
    [InlineData("keybrad://claviers/x", null)]
    [InlineData("KeyBrad://commande/calc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Un_lien_ne_designe_qu_une_fiche(string? adresse, string? lu) => Assert.Equal(lu, Lien.Lire(adresse)?.ToString());

    [Fact]
    public void Une_demande_se_prend_une_fois_et_s_oublie()
    {
        var d = Path.Combine(Path.GetTempPath(), "keybrad-lien-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(Lien.Prendre(d));
            Lien.Lire("keybrad://preset/vlc-a1")!.Deposer(d);
            Assert.Equal(new Lien(SorteLien.Preset, "vlc-a1"), Lien.Prendre(d));
            Assert.Null(Lien.Prendre(d));
            new Lien(SorteLien.Claviers, "").Deposer(d);
            var f = Assert.Single(Directory.GetFiles(d));
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(-5));
            Assert.Null(Lien.Prendre(d));
            File.WriteAllText(f, "keybrad://preset/" + new string('a', 5000));
            Assert.Null(Lien.Prendre(d));
            Assert.Empty(Directory.GetFiles(d));
        }
        finally { if (Directory.Exists(d)) Directory.Delete(d, true); }
    }

    [Fact]
    public void La_forme_des_claviers_tient_dans_une_adresse()
    {
        var complet = new FicheClavier { Nom = "Grand~ <b>! é", Plan = "ISO105", Ajoutees = [0x64, 0x87] };
        var compact = new FicheClavier { Nom = "Petit", Plan = "RPI79" };
        var t = FormesClaviers.Ecrire([complet, compact], _ => "FR");
        Assert.StartsWith("Grand%20%20%3Cb%3E%21%20%C3%A9~FR~T", t);
        Assert.Contains(".X87", t);
        Assert.Equal(2, t.Split('!').Length);
        Assert.Matches("^[A-Za-z0-9%~!._-]+$", t);
        Assert.DoesNotContain("Fn", t);
        // Relu comme le fait la page.
        var lu = t.Split('!')[1].Split('~')[2].Split('.').ToList();
        var touches = lu.Contains("T") ? PlanClavier.Complet.Touches.Where(x => !x.Muette).Select(x => x.Id).ToHashSet() : [];
        foreach (var x in lu.Where(x => x != "T")) if (x[0] == '-') touches.Remove(x[1..]); else touches.Add(x);
        Assert.Equal(PlanClavier.Compact.Touches.Where(x => !x.Muette).Select(x => x.Id).Order(), touches.Order());
        Assert.True(FormesClaviers.Ecrire(Enumerable.Repeat(compact, 50), _ => "FR").Length < 1800);
        Assert.Equal("", FormesClaviers.Ecrire([], _ => "FR"));
    }

    /// <summary>« T » veut dire la même chose ici et sur la page du site : sans quoi « compatible » serait faux.</summary>
    [Fact]
    public void Le_site_connait_les_memes_touches() => Assert.Equal(
        "AltD.AltG.ArretDefil.B0.B1.B10.B2.B3.B4.B5.B6.B7.B8.B9.Bas.CtrlD.CtrlG.Debut.Droite.Echap.Entree.Espace.F1.F10.F11.F12.F2.F3.F4.F5.F6.F7.F8.F9.Fin.Framboise.Gauche.Haut.ImprEcran.Inser.L1.L10.L11.L12.L2.L3.L4.L5.L6.L7.L8.L9.LogoD.M1.M10.M11.M12.M2.M3.M4.M5.M6.M7.M8.M9.MajD.MajG.Menu.N0.N00.N1.N11.N12.N2.N3.N4.N5.N6.N7.N8.N9.P0.P1.P2.P3.P4.P5.P6.P7.P8.P9.PDiv.PEntree.PMoins.PMul.PPlus.PPoint.PageBas.PageHaut.Pause.Retour.Suppr.Tab.VerrMaj.VerrNum",
        string.Join('.', PlanClavier.Complet.Touches.Where(t => !t.Muette).Select(t => t.Id).Order(StringComparer.Ordinal)));

    [Fact]
    public void Un_preset_porte_son_jeu_et_la_forme_dessinee()
    {
        var f = new FicheClavier { Plan = "PERSO", Dessin = new() { Rangees = [new() { Touches = [new() { Id = "L1", Code = 0x14 }, new() { Id = "Z1", Largeur = 2 }] }] } }.Reparer();
        var p = new Profil { Nom = "Jeu", Jeu = "Mon jeu", Programmes = ["monjeu", "a\\b", "MonJeu"] };
        p.Touches["L1"] = new Affectation { Nom = "A", Etapes = [new EtapePause()] };
        var r = Presets.Creer(p, f, "FR", "Jeu", "", false, out _);
        Assert.Equal((double[])[0, 0, 1, 1], r.Forme!["L1"]);
        Assert.Equal((double[])[1, 0, 2, 1], r.Forme["Z1"]);
        var json = Stockage.Serialiser(r);
        Assert.Contains("\"forme\"", json);
        var lu = Presets.Analyser(json);
        Assert.Equal(("Mon jeu", "monjeu"), (lu.Jeu, Assert.Single(lu.Programmes)));
        Assert.DoesNotContain("forme", Stockage.Serialiser(lu));
        // Le lien avec le jeu ne vient pas tout seul : c'est à l'utilisateur de l'accepter.
        Assert.Empty(Presets.Adapter(lu, PlanClavier.Complet, false, true).Profil.Programmes);
    }
}

public class TestsProfilAuto
{
    private static FicheClavier Fiche()
    {
        var f = new FicheClavier
        {
            Profils = [new() { Id = "a", Nom = "Bureau" }, new() { Id = "b", Nom = "Camion", Programmes = ["eurotrucks2"] }, new() { Id = "c", Nom = "Page 2" }, new() { Id = "d", Nom = "Autre", Programmes = ["autre"] }],
            ProfilActif = "a",
        };
        return f;
    }
    private static string Passer(FicheClavier f, string programme) { if (ProfilAuto.Choisir(f, programme) is { } id) f.ProfilActif = id; return f.ProfilActif; }

    [Fact]
    public void Le_jeu_amene_son_profil_et_rend_celui_d_avant()
    {
        var f = Fiche();
        Assert.Equal("a", Passer(f, "chrome"));
        Assert.Equal("b", Passer(f, "EuroTrucks2"));
        Assert.Equal("d", Passer(f, "autre"));
        Assert.Equal("b", Passer(f, "eurotrucks2"));
        f.ProfilActif = "c"; // une touche du jeu a changé de page
        Assert.Equal("a", Passer(f, "chrome"));
        Assert.Equal("", f.ProfilAvant);
        Assert.Equal("a", Passer(f, "explorer"));
        // Déjà choisi à la main : on n'y touche pas en partant.
        f.ProfilActif = "b";
        Assert.Equal("b", Passer(f, "eurotrucks2"));
        Assert.Equal("b", Passer(f, "chrome"));
    }

    [Fact]
    public void Un_profil_d_avant_disparu_ne_casse_rien()
    {
        var f = Fiche();
        Passer(f, "eurotrucks2");
        f.Profils.RemoveAt(0);
        f.Reparer();
        Assert.Equal("b", Passer(f, "chrome"));
    }
}

[Collection("ets2")]
public class TestsAtelierJeux
{
    private static void Aller(Atelier a, string programme) { a.SuivreProgramme(programme); a.SuivreProgramme(programme); }

    [Fact]
    public void Le_profil_suit_le_jeu_dans_l_atelier() => TestsAtelier.SurFilWpf((a, _) =>
    {
        var bureau = a.ProfilActif;
        a.AjouterProfil("Camion");
        var camion = a.ProfilActif;
        Assert.Null(a.Lier(camion, ["eurotrucks2"], "Euro Truck"));
        a.ProfilActif = bureau;
        a.SuivreProgramme("eurotrucks2");
        Assert.Same(bureau, a.ProfilActif); // vu une seule fois : peut-être un simple passage
        a.SuivreProgramme("eurotrucks2");
        Assert.Same(camion, a.ProfilActif);
        Aller(a, "chrome");
        Assert.Same(bureau, a.ProfilActif);
        // Choisi à la main pendant le jeu : ce choix reste.
        Aller(a, "eurotrucks2");
        a.AjouterProfil("Troisième");
        var troisieme = a.ProfilActif;
        Aller(a, "chrome");
        Assert.Same(troisieme, a.ProfilActif);
        // Le même jeu pour un autre profil : le premier le perd.
        Assert.Equal("Camion", a.Lier(troisieme, ["EuroTrucks2"], ""));
        Assert.Empty(camion.Programmes);
        // Un preset lié, ajouté pendant qu'on est ailleurs : on retrouve le profil d'avant en quittant le jeu.
        a.ProfilActif = bureau;
        a.AjouterProfilPret(new Profil { Nom = "Reçu", Programmes = ["jeu"] });
        Assert.Equal("Reçu", a.ProfilActif.Nom);
        Aller(a, "jeu");
        Assert.Equal("Reçu", a.ProfilActif.Nom);
        Aller(a, "chrome");
        Assert.Same(bureau, a.ProfilActif);
    });

    [Fact]
    public void Supprimer_un_clavier_emporte_ses_profils_et_rien_d_autre() => TestsAtelier.SurFilWpf((a, d) =>
    {
        const string un = @"USB\VID_12AB&PID_3401&MI_00\1", deux = @"USB\VID_12AB&PID_3402&MI_00\2";
        var reserves = new HashSet<string>();
        var branches = new HashSet<string> { un, deux };
        a.LireClavier = id => new EtatInterface(id, branches.Contains(id), reserves.Contains(id) ? "WinUSB" : "HidUsb", "");
        a.ChoisirClavier(un, "principal", "Premier");
        a.AjouterProfil("À garder");
        var cleUn = a.Reglages.Actif;
        a.ChoisirClavier(deux, "principal", "Second");
        var cleDeux = a.Reglages.Actif;
        reserves.Add(deux);
        Assert.True(a.ARendreAvant(a.Fiche));
        Assert.False(a.SupprimerClavier(cleDeux));
        Assert.Equal(2, a.Claviers.Count());
        // Débranché : il peut partir, même s'il est resté réservé sur sa prise.
        branches.Remove(deux);
        Assert.True(a.ResteReserve(a.Fiche));
        Assert.True(a.SupprimerClavier(cleDeux));
        Assert.Equal(cleUn, a.Reglages.Actif);
        Assert.Equal("À garder", a.ProfilActif.Nom);
        Assert.Equal("Premier", a.Fiche.NomAffiche);
        Assert.True(a.SupprimerClavier(cleUn));
        Assert.Empty(a.Claviers);
        Assert.Equal("", a.Reglages.Actif);
        Assert.False(a.SupprimerClavier(""));
        a.EnregistrerMaintenant();
        var relu = new Stockage(d).Lire();
        Assert.Equal([""], relu.Claviers.Keys);
        // Et l'on peut en choisir un nouveau.
        a.ChoisirClavier(un, "principal", "Premier");
        Assert.Single(a.Claviers);
    });
}
