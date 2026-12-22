using System.Diagnostics;
using KeyBrad.App;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public sealed class TestsGestes : IDisposable
{
    private sealed class FausseVue : IAntiseche
    {
        public bool Visible { get; private set; }
        public void Montrer() => Visible = true;
        public void Cacher() => Visible = false;
    }

    private readonly FausseSortie _sortie = new();
    private readonly FausseVue _vue = new();
    private readonly Moteur _m;
    public TestsGestes() => _m = new Moteur(new TouchesTenues(_sortie), new FauxMixeur(), new FauxLanceur()) { DureeAppuiMs = 5, AppuiLongMs = 200, DoubleAppuiMs = 150, Antiseche = _vue };
    public void Dispose() => _m.Dispose();

    private static EtapeRaccourci T(char c, bool tenir = false) => new() { Vk = c, Maintenir = tenir };
    private static Affectation Faire(Etape? court, Etape? lon = null, Etape? dbl = null)
    {
        var a = new Affectation();
        if (court is not null) a.Etapes.Add(court);
        if (lon is not null) a.Longues.Add(lon);
        if (dbl is not null) a.Doubles.Add(dbl);
        return a;
    }
    private string Dit => string.Concat(_sortie.Copie().Where(e => e.Item2).Select(e => (char)e.Item1));
    private static async Task Attendre(Func<bool> vrai)
    {
        for (var i = 0; i < 300 && !vrai(); i++) await Task.Delay(10);
        Assert.True(vrai());
    }
    private async Task Appuyer(Affectation a, int ms) { _m.Enfoncer("F1", a, "F1"); await Task.Delay(ms); _m.Relacher("F1"); }

    [Fact]
    public async Task Les_trois_appuis_lancent_chacun_leurs_actions_et_rien_d_autre()
    {
        var a = Faire(T('C'), T('L'), T('D'));
        await Appuyer(a, 20);
        Assert.Equal("", Dit); // on ne sait pas encore
        await Attendre(() => Dit == "C");
        await Task.Delay(50);
        await Appuyer(a, 20);
        await Appuyer(a, 20);
        await Attendre(() => Dit == "CD");
        await Task.Delay(250);
        Assert.Equal("CD", Dit); // l'appui court ne part pas en plus
        _m.Enfoncer("F1", a, "F1");
        await Attendre(() => Dit == "CDL"); // sans attendre le relâchement
        _m.Relacher("F1");
        await Task.Delay(250);
        Assert.Equal("CDL", Dit);
        Assert.Empty(_sortie.EncoreBas());
    }

    [Fact]
    public async Task Sans_double_appui_le_court_part_au_relachement_sans_attendre()
    {
        var a = Faire(T('C'), T('L'));
        _m.Enfoncer("F1", a, "F1");
        await Task.Delay(30);
        Assert.Equal("", Dit);
        _m.Relacher("F1");
        var t = Stopwatch.StartNew();
        await Attendre(() => Dit == "C");
        Assert.True(t.ElapsedMilliseconds < 130, $"{t.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Une_touche_sans_autre_appui_part_des_qu_on_l_enfonce()
    {
        _m.Enfoncer("F1", Faire(T('C')), "F1");
        await Attendre(() => Dit == "C");
        _m.Relacher("F1");
    }

    [Fact]
    public async Task Un_maintien_suit_la_touche_en_appui_long_et_aussi_quand_seul_le_double_est_regle()
    {
        _m.Enfoncer("F1", Faire(null, T('L', true)), "F1");
        await Attendre(() => _sortie.EncoreBas().Contains('L'));
        await Task.Delay(80);
        Assert.Contains((ushort)'L', _sortie.EncoreBas());
        _m.Relacher("F1");
        await Attendre(() => _sortie.EncoreBas().Count == 0);
        await Task.Delay(30);
        _m.Enfoncer("F1", Faire(T('K', true), null, T('D')), "F1"); // un klaxon reste un klaxon
        await Attendre(() => _sortie.EncoreBas().Contains('K'));
        _m.Relacher("F1");
        await Attendre(() => _sortie.EncoreBas().Count == 0);
        Assert.DoesNotContain('D', Dit);
    }

    [Fact]
    public async Task Debrancher_le_clavier_oublie_un_appui_en_attente()
    {
        _m.Enfoncer("F1", Faire(T('C'), T('L')), "F1");
        _m.Enfoncer("F2", Faire(T('C'), null, T('D')), "F2");
        _m.Relacher("F2");
        _m.ToutRelacher();
        await Task.Delay(400);
        Assert.Equal("", Dit);
    }

    [Fact]
    public async Task L_antiseche_reste_apres_un_appui_bref_et_part_avec_une_touche_tenue()
    {
        var a = Faire(new EtapeAntiseche());
        await Appuyer(a, 20);
        await Task.Delay(300);
        Assert.True(_vue.Visible);
        await Appuyer(a, 20);
        await Attendre(() => !_vue.Visible);
        await Task.Delay(30);
        _m.Enfoncer("F1", a, "F1");
        await Task.Delay(300);
        Assert.True(_vue.Visible);
        _m.Relacher("F1");
        await Attendre(() => !_vue.Visible);
        await Task.Delay(30);
        _m.Enfoncer("F1", a, "F1");
        await Attendre(() => _vue.Visible);
        await Task.Delay(220);
        _m.ToutRelacher();
        Assert.False(_vue.Visible);
    }

    [Fact]
    public void Un_fichier_ordinaire_ne_change_pas_et_les_trois_appuis_se_relisent()
    {
        var p = new Preset { Format = Preset.Signature, Nom = "Essai", Touches = { ["F1"] = Faire(T('C')) } };
        Assert.DoesNotContain("longues", Stockage.Serialiser(p));
        Assert.DoesNotContain("doubles", Stockage.Serialiser(p));
        p.Touches["F1"] = Faire(T('C'), new EtapeAntiseche(), T('D'));
        var lu = Presets.Analyser(Stockage.Serialiser(p)).Touches["F1"];
        Assert.Equal('C', ((EtapeRaccourci)lu.Etapes[0]).Vk);
        Assert.IsType<EtapeAntiseche>(lu.Longues[0]);
        Assert.Equal('D', ((EtapeRaccourci)lu.Doubles[0]).Vk);
        Assert.True(lu.AvecGestes);
        Assert.False(Faire(null, null, T('D')).EstVide);
        // Une liste absente ou nulle, écrite à la main, ne casse rien.
        var nul = Stockage.Deserialiser("""{"profils":[{"id":"a","nom":"A","touches":{"F1":{"etapes":null,"longues":null,"doubles":[null]}}}]}""");
        Assert.NotNull(nul);
        Assert.All(nul.Claviers.Values.SelectMany(f => f.Profils).Concat(nul.Profils).SelectMany(x => x.Touches.Values), x => Assert.Empty(x.Toutes));
    }

    [Fact]
    public void Ce_qui_est_cache_dans_un_appui_long_se_voit_et_ne_passe_pas_en_ligne()
    {
        var p = new Preset { Format = Preset.Signature, Nom = "Piège", Touches = { ["F1"] = Faire(T('C'), new EtapeCommande { Ligne = "del *" }, new EtapeSon { Fichier = "a.mp3" }), ["F2"] = Faire(null, new EtapeCommande { Ligne = "x" }) } };
        var enLigne = Presets.AnalyserEnLigne(Stockage.Serialiser(p));
        Assert.Equal(["F1"], enLigne.Touches.Keys);
        Assert.Single(enLigne.Touches["F1"].Toutes);
        var (profil, _, _) = Presets.Adapter(p, PlanClavier.Complet, complet: false, deplacer: false);
        Assert.Equal(["F1"], profil.Touches.Keys);
        Assert.Single(profil.Touches["F1"].Toutes);
        Presets.Creer(new Profil { Touches = p.Touches }, new FicheClavier(), "FR", "x", "", complet: false, out var ecartees);
        Assert.Equal(3, ecartees);
        Assert.Equal([Geste.Court, Geste.Long, Geste.Double], Presets.ParAppui(p.Touches["F1"]).Select(x => x.Geste));
    }

    [Fact]
    public void Retirer_ou_renommer_un_son_vaut_pour_les_trois_appuis()
    {
        var son = SonsDesProfils.Pour(new SonPlanche { Nom = "Rire" }).Etapes[0];
        var p = new Profil { Touches = { ["F1"] = Faire(T('C'), son) } };
        Assert.Equal(1, SonsDesProfils.Retirer([p], "rire"));
        Assert.Empty(p.Touches["F1"].Longues);
        Assert.Single(p.Touches["F1"].Etapes);
    }

    [Fact]
    public void Dans_l_atelier_chaque_onglet_regle_son_appui_et_l_annulation_les_rend() => TestsAtelier.SurFilWpf((a, _) =>
    {
        a.Selection = a.Touches.First(t => t.Id == "F9");
        a.Etapes!.Add(T('C'));
        a.GesteChoisi = a.Gestes[1];
        Assert.True(a.SansEtape);
        Assert.NotEqual("", a.AideGeste);
        a.Etapes!.Add(new EtapeAntiseche());
        Assert.False(a.SansEtape);
        Assert.Equal([true, true, false], a.Gestes.Select(g => g.Garni));
        var f9 = a.ProfilActif.Touches["F9"];
        Assert.Equal((1, 1, 0), (f9.Etapes.Count, f9.Longues.Count, f9.Doubles.Count));
        Assert.Equal("—", a.Selection!.Marques);
        Assert.Contains("\n", a.Selection.Infobulle);
        a.CopierTouche();
        a.Selection = a.Touches.First(t => t.Id == "F10");
        Assert.Equal(Geste.Court, a.GesteChoisi.Geste); // une autre touche repart de l'appui court
        a.CollerTouche();
        Assert.Single(a.ProfilActif.Touches["F10"].Longues);
        a.ViderTouche();
        a.Annuler();
        Assert.Single(a.ProfilActif.Touches["F10"].Longues);
    });
}
