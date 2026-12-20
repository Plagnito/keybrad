using KeyBrad.App;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public sealed class TestsDessin
{
    private static PlanClavier Faire(Action<EditeurDessin> quoi)
    {
        var e = new EditeurDessin();
        quoi(e);
        return PlanClavier.Dessine(e.Terminer()!);
    }

    /// <summary>Rien ne se recouvre, quelle que soit la forme. L'équerre compte pour ses deux morceaux.</summary>
    private static void SansRecouvrement(PlanClavier p)
    {
        static IEnumerable<(double X, double Y, double X2, double Y2)> Morceaux(TouchePhysique t) => t.EstEntree
            ? [(t.X, t.Y, t.X + t.L, t.Y + t.HautH), (t.X + t.Retrait, t.Y, t.X + t.L, t.Y + t.H)] : [(t.X, t.Y, t.X + t.L, t.Y + t.H)];
        foreach (var a in p.Touches)
            foreach (var b in p.Touches.Where(b => string.CompareOrdinal(a.Id, b.Id) < 0))
                Assert.False(Morceaux(a).Any(m => Morceaux(b).Any(n => m.X < n.X2 && n.X < m.X2 && m.Y < n.Y2 && n.Y < m.Y2)), $"{a.Id} et {b.Id} se recouvrent");
    }

    [Fact]
    public void Demi_clavier_avec_touches_de_macro()
    {
        var p = Faire(ExemplesDessin.Demi);
        SansRecouvrement(p);
        Assert.Equal((38, 4), (p.Touches.Count, p.Touches.Count(t => t.Muette)));
        Assert.Equal("M2", p.DepuisUsage(0x16)!.Id); // même nom que sur un plan fourni : les actions suivent
        Assert.Equal(p.Touche("Z1")!.X, p.Touche("Z3")!.X);
    }

    [Fact]
    public void Grand_clavier_a_entree_droite()
    {
        var p = Faire(ExemplesDessin.Grand);
        SansRecouvrement(p);
        Assert.False(p.Touche("Entree")!.EstEntree);
        Assert.Equal("M12", p.DepuisUsage(0x31)!.Id);
        Assert.Null(p.DepuisUsage(0x64)); // pas de touche <
        // Flèches et pavé s'alignent seuls, sans réglage.
        Assert.Equal(p.Touche("P7")!.X, p.Touche("P4")!.X, .01);
        Assert.Equal(p.Touche("P4")!.X, p.Touche("P1")!.X, .01);
        Assert.Equal(p.Touche("Bas")!.X, p.Touche("Haut")!.X, .01);
        Assert.True(p.DepuisUsage(0x57)!.H > 100); // + du pavé, sur deux rangées
    }

    [Fact]
    public void Clavier_complet_repris_a_l_identique()
    {
        var p = PlanClavier.Dessine(DessinClavier.Complet().Reparer()!);
        SansRecouvrement(p);
        Assert.Equal(PlanClavier.Complet.Touches.Select(t => t.Id).Order(), p.Touches.Select(t => t.Id).Order());
        Assert.All(p.Touches, t => Assert.Equal(PlanClavier.Complet.Touche(t.Id)!.X, t.X, 1.0));
    }

    [Fact]
    public void Chaque_geste_s_annule()
    {
        var e = new EditeurDessin();
        ExemplesDessin.Grand(e);
        e.Choisir("L3");
        Action[] gestes = [() => e.Elargir(.25), () => e.Ecarter(.5), () => e.Deplacer(1), () => e.Deplacer(-1), () => e.Hausser(.5), () => { e.Saisir(); e.Tailler(2, 1); e.Tailler(3, 2); e.Lacher(); }, e.Supprimer, e.SupprimerRangee, () => e.RangeeAuDessus(), () => e.Espacer(.1), () => e.AjouterSansCode(), () => e.Remplacer(new())];
        foreach (var g in gestes)
        {
            e.Choisir("L3");
            var avant = Stockage.Serialiser(e.Dessin);
            g();
            Assert.NotEqual(avant, Stockage.Serialiser(e.Dessin));
            e.Annuler();
            Assert.Equal(avant, Stockage.Serialiser(e.Dessin));
            Assert.Equal("L3", e.Choisie?.Id);
        }
        while (e.PeutAnnuler) e.Annuler();
        Assert.Null(e.Terminer());
    }

    [Fact]
    public void Elargir_puise_dans_le_vide_suivant_et_un_aller_retour_ne_laisse_rien()
    {
        var e = new EditeurDessin();
        ExemplesDessin.Grand(e);
        double X(string id) => PlanClavier.Dessine(e.Dessin).Touche(id)!.X;
        var avant = Stockage.Serialiser(e.Dessin);
        var fleche = X("Gauche");
        e.Choisir("Espace");
        e.Saisir();
        e.Tailler(6.5, 1);
        Assert.Equal(fleche, X("Gauche"), .01); // Ctrl se décale, pas les flèches
        e.Tailler(9, 1); // plus que le vide : elles finissent poussées
        Assert.True(X("Gauche") > fleche + 60);
        e.Tailler(6.25, 1);
        e.Lacher();
        Assert.Equal(avant, Stockage.Serialiser(e.Dessin));
        e.Tailler(-4, 99);
        Assert.Equal((.5, 4.0), (e.Choisie!.Largeur, e.Choisie.Hauteur));
    }

    [Fact]
    public void Une_rangee_de_petites_touches_remonte_la_suite()
    {
        var e = new EditeurDessin();
        ExemplesDessin.Demi(e);
        double Y(string id) => PlanClavier.Dessine(e.Dessin).Touche(id)!.Y;
        var y = Y("N1");
        e.Choisir("F1");
        e.Hausser(-.5);
        Assert.Equal(y, Y("N1")); // une seule petite touche ne change rien
        e.EgaliserHauteur();
        Assert.Equal(y - 31, Y("N1"), .01);
        SansRecouvrement(PlanClavier.Dessine(e.Dessin));
        e.Choisir("F1");
        e.Hausser(1.5);
        Assert.Equal(y, Y("N1"), .01); // une seule grande non plus
    }

    [Fact]
    public void Un_dessin_de_la_version_precedente_garde_ses_touches_hautes()
    {
        var json = Stockage.Serialiser(new DessinClavier { Rangees = [new() { Touches = [new() { Id = "M1", Code = 4 }] }] });
        Assert.DoesNotContain("haute\"", json);
        var d = Stockage.Deserialiser<DessinClavier>("""{"rangees":[{"ecart":0,"touches":[{"id":"M1","code":4,"largeur":1,"avant":0,"haute":true},{"id":"M2","code":22,"haute":false}]}]}""").Reparer()!;
        Assert.Equal([2.0, 1.0], d.Rangees[0].Touches.Select(t => t.Hauteur));
    }

    [Fact]
    public void Une_touche_deja_dessinee_est_montree_et_non_doublee()
    {
        var e = new EditeurDessin();
        Assert.Equal(Appui.Ajoutee, e.Appuyer(0x04));
        Assert.Equal(Appui.Ajoutee, e.Appuyer(0x16));
        Assert.Equal(Appui.DejaLa, e.Appuyer(0x04));
        Assert.Equal(Appui.Refusee, e.Appuyer(0x01));
        Assert.Equal("M1", e.Choisie!.Id);
        e.Appuyer(0x07); // après la touche choisie : c'est ainsi qu'on répare un oubli
        Assert.Equal(["M1", "M3", "M2"], e.Dessin.Rangees[0].Touches.Select(t => t.Id));
        // Deux codes pour une même place selon les fabricants : deux touches distinctes si le clavier a les deux.
        e.Appuyer(0x31);
        e.Appuyer(0x32);
        Assert.Equal(5, e.Dessin.Rangees[0].Touches.Select(t => t.Id).Distinct().Count());
        Assert.Equal(5, e.Terminer()!.Rangees[0].Touches.Count);
    }

    [Fact]
    public void Dessin_abime_remis_d_aplomb()
    {
        var d = new DessinClavier
        {
            Rangees = [new() { Ecart = double.NaN, Touches = [new() { Id = "M1", Code = 0x04, Largeur = 900, Avant = -3 }, new() { Id = "M1", Code = 0x04 }, new() { Id = "M9", Code = 0x05 }, new() { Id = "n'importe", Code = 0 }, null!, new() { Id = "Z1" }] }, null!, new()],
        };
        var r = Assert.Single(d.Reparer()!.Rangees);
        Assert.Equal(["M1", "Z1"], r.Touches.Select(t => t.Id));
        Assert.Equal((12.0, 0.0, 0.0), (r.Touches[0].Largeur, r.Touches[0].Avant, r.Ecart));
        Assert.Null(new DessinClavier { Rangees = [new() { Touches = [new() { Id = "Z1" }] }] }.Reparer());
        Assert.Equal("", new FicheClavier { Plan = PlanClavier.IdPersonnel }.Reparer().Plan);
    }

    [Fact]
    public void Dessin_enregistre_puis_relu_avec_ses_actions() => TestsAtelier.SurFilWpf((a, d) =>
    {
        a.ChoisirClavier(@"USB\VID_1234&PID_0001&MI_00\6&12AB34D3&0&0000", "x", "usb keyboard");
        a.ChoisirPlan("ISO105");
        a.Selection = a.Touches.First(t => t.Id == "L2");
        a.Edition!.Nom = "Garde";
        var e = new EditeurDessin();
        ExemplesDessin.Demi(e);
        a.PoserDessin(e.Terminer()!, e.Vus, ExemplesDessin.Etiquettes(e).ToDictionary(x => x.Id, x => x.Texte));
        Assert.Equal((38, PlanClavier.IdPersonnel, true), (a.Touches.Count, a.Fiche.Plan, a.Fiche.Releve!.Terminee)); // rien à revérifier
        Assert.Equal(("Garde", "G1"), (a.Touches.First(t => t.Id == "L2").Nom, a.Touches.First(t => t.Id == "Z1").Legende));
        a.EnregistrerMaintenant();
        var f = new Stockage(d).Lire().Fiche;
        Assert.Equal(Stockage.Serialiser(a.Fiche.Dessin!), Stockage.Serialiser(f.Dessin!));
        Assert.Equal(38, f.PlanNomme(f.Plan)!.Touches.Count);
        a.ChoisirPlan("ISO105");
        a.ChoisirPlan(PlanClavier.IdPersonnel); // le dessin n'est pas perdu
        Assert.Equal(38, a.Touches.Count);
    });

    [Fact]
    public void Pendant_le_dessin_rien_n_agit_et_l_autre_clavier_ne_prend_pas_la_main() => TestsAtelier.SurFilWpf((a, d) =>
    {
        const string un = @"USB\VID_1234&PID_0001&MI_00\6&12AB34D3&0&0000", deux = @"USB\VID_1238&PID_0001&MI_00\6&12AB34D4&0&0000";
        a.ChoisirClavier(un, "x", "un");
        a.ChoisirPlan("ISO105");
        a.ChoisirClavier(deux, "x", "deux");
        var recus = new List<byte>();
        a.Capturer((u, b) => { if (b) recus.Add(u); });
        a.RecevoirDe(deux, 0x04, true);
        a.RecevoirDe(un, 0x05, true);
        Assert.Equal([0x04], recus);
        Assert.Equal(("deux", false), (a.NomClavier, a.Touches.Any(t => t.Enfoncee)));
        a.Capturer(null);
        a.RecevoirDe(un, 0x05, true);
        Assert.Equal("un", a.NomClavier);
    });

    [Fact]
    public void Seuls_les_claviers_annexes_du_meme_modele_peuvent_etre_coupes()
    {
        const string id = @"USB\VID_1234&PID_0001&MI_00\6&12AB34D3&0&0000";
        Assert.True(PiloteClavier.AnnexeAutorisee(@"HID\VID_1234&PID_0001&MI_01&COL04\7&12AB34D4&0&0003", id));
        Assert.True(PiloteClavier.AnnexeAutorisee(@"HID\VID_1234&PID_0001&MI_01\7&12AB34D4&0&0000", id));
        string[] refusees =
        [
            @"HID\VID_1234&PID_0001&MI_00\7&12AB34D4&0&0000", // les touches principales
            @"HID\VID_1234&PID_0002&MI_01&COL04\7&12AB34D4&0&0003", // autre modèle
            @"USB\VID_1234&PID_0001&MI_01\6&12AB34D3&0&0001", // toute la partie multimédia
            @"USB\VID_1234&PID_0001\5&12AB34D3&0&1", // l'appareil entier
            @"HID\VID_1234&PID_0001&MI_01&COL04\7&12AB34D4&0&0003\..\x", "",
        ];
        Assert.All(refusees, r => Assert.False(PiloteClavier.AnnexeAutorisee(r, id)));
        Assert.False(PiloteClavier.AnnexeAutorisee(@"HID\VID_1B1C&PID_1BA4&MI_01&COL04\7&12AB34D4&0&0003", @"USB\VID_1B1C&PID_1BA4&MI_00\6&12AB34D0&0&0000")); // Corsair
        Assert.False(PiloteClavier.AnnexeAutorisee(@"HID\VID_1234&PID_0001&MI_01&COL04\7&12AB34D4&0&0003", ""));
    }

    [Fact]
    public void Le_clavier_d_un_portable_compte_et_un_clavier_virtuel_non()
    {
        Assert.False(PiloteClavier.EstVirtuel(@"ACPI\MSFT0001\4&12AB34D4&0"));
        Assert.False(PiloteClavier.EstVirtuel(@"HID\CONVERTEDDEVICE&COL01\5&12AB34D4&0&0000"));
        Assert.False(PiloteClavier.EstVirtuel(@"HID\VID_1234&PID_0001&MI_00\7&12AB34D4&0&0000"));
        Assert.True(PiloteClavier.EstVirtuel(@"HID\VirtualDevice&10\1&12AB34D4"));
        Assert.True(PiloteClavier.EstVirtuel(@"TERMINPUT_BUS\UMB\2&12AB34D4&0&SESSION1KEYBOARD0"));
        Assert.False(PiloteClavier.PorteClavier(""));
        Assert.False(PiloteClavier.PorteClavier(@"USB\VID_1234&PID_0001&MI_00\6&12AB34D3&0&0000"));
    }

    [Fact]
    public void La_raison_d_un_refus_est_celle_du_pilote()
    {
        Assert.Equal("ce clavier n'est pas branché.", FenetreClavier.Raison("2026-12-19 22:37:00  Clavier annexe coupé.\r\n2026-12-19 22:38:00  Refusé : Ce clavier n'est pas branché.\r\n"));
        Assert.Null(FenetreClavier.Raison(""));
    }

    [Fact]
    public void Une_vraie_souris_reste_intouchable()
    {
        string[] clavier = [@"HID\VID_1234&PID_0001&MI_01&Col04", "HID_DEVICE_SYSTEM_KEYBOARD", "HID_DEVICE_UP:0001_U:0006"], son = ["HID_DEVICE_UP:000C_U:0001"];
        Assert.False(PiloteClavier.PorteSouris([clavier, son]));
        Assert.True(PiloteClavier.PorteSouris([clavier, ["HID_DEVICE_SYSTEM_MOUSE"]]));
        Assert.True(PiloteClavier.PorteSouris([clavier, ["HID_DEVICE_UP:0001_U:0002"]]));
        Assert.True(PiloteClavier.PorteSouris([])); // rien de lisible : dans le doute, non
        Assert.True(PiloteClavier.PorteSouris([clavier, []]));
    }
}
