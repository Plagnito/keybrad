using KeyBrad.Core;
using Xunit;

// Des essais simulent de vraies touches : deux à la fois se gêneraient.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace KeyBrad.Tests;

internal sealed class FausseSortie : ISortieClavier
{
    public readonly List<(ushort Vk, bool Bas)> Envois = [];
    public void Envoyer(ushort vk, bool enfoncer) { lock (Envois) Envois.Add((vk, enfoncer)); }
    public string Texte = "";
    public void Ecrire(char signe) => Texte += signe;
    public (ushort, bool)[] Copie() { lock (Envois) return [.. Envois]; }
    public HashSet<ushort> EncoreBas()
    {
        var s = new HashSet<ushort>();
        foreach (var (v, b) in Copie()) if (b) s.Add(v); else s.Remove(v);
        return s;
    }
}

internal sealed class FauxMixeur : IMixeur
{
    public readonly List<string> Joues = [];
    public int Silences;
    public void Jouer(string cle, EtapeSon son) => Joues.Add(son.Fichier);
    public void ToutArreter() => Silences++;
    public void Dispose() { }
}

internal sealed class FauxLanceur : ILanceur
{
    public readonly List<string> Ouverts = [];
    public void Ouvrir(string cible, string arguments) => Ouverts.Add(cible);
    public void Commander(string ligne, bool montrer, Action<string> siEchec) { Ouverts.Add("> " + ligne); siEchec("code 3"); }
}

public sealed class TestsMoteur : IDisposable
{
    private readonly FausseSortie _sortie = new();
    private readonly FauxMixeur _mixeur = new();
    private readonly FauxLanceur _lanceur = new();
    private readonly List<Trace> _traces = [];
    private readonly Moteur _moteur;

    public TestsMoteur()
    {
        _moteur = new Moteur(new TouchesTenues(_sortie), _mixeur, _lanceur) { DureeAppuiMs = 20 };
        _moteur.Trace += t => { lock (_traces) _traces.Add(t); };
    }

    public void Dispose() => _moteur.Dispose();

    private static Affectation Faire(params Etape[] e) => new() { Etapes = [.. e] };
    private static async Task Attendre(Func<bool> vrai)
    {
        for (var i = 0; i < 200 && !vrai(); i++) await Task.Delay(10);
        Assert.True(vrai());
    }
    private int NbTraces { get { lock (_traces) return _traces.Count; } }

    [Fact]
    public async Task Texte_ecrit_lettre_par_lettre_puis_Entree()
    {
        _moteur.Enfoncer("F1", Faire(new EtapeTexte { Texte = "Ça va ?\r\nOui, à 100 € 😀", Valider = true }), "F1");
        await Attendre(() => NbTraces == 1);
        Assert.Equal("Ça va ?Oui, à 100 € 😀", _sortie.Texte);
        Assert.Equal([(0x0D, true), (0x0D, false), (0x0D, true), (0x0D, false)], _sortie.Copie());
        _moteur.Enfoncer("F2", Faire(new EtapeTexte()), "F2");
        await Attendre(() => NbTraces == 2);
        Assert.True(_traces[1].Erreur);
    }

    [Fact]
    public async Task Raccourci_bref_enfonce_puis_relache_en_ordre_inverse()
    {
        _moteur.Enfoncer("F5", Faire(new EtapeRaccourci { Vk = 0x7C, Mods = Modificateurs.Ctrl | Modificateurs.Alt | Modificateurs.Maj }), "F5");
        await Attendre(() => NbTraces == 1);
        Assert.Equal([(0xA2, true), (0xA4, true), (0xA0, true), (0x7C, true), (0x7C, false), (0xA0, false), (0xA4, false), (0xA2, false)], _sortie.Copie());
    }

    [Fact]
    public async Task Raccourci_maintenu_suit_la_touche_et_ignore_la_repetition()
    {
        var a = Faire(new EtapeRaccourci { Vk = 'W', Maintenir = true });
        Assert.True(_moteur.Enfoncer("L1", a, "A"));
        for (var i = 0; i < 5; i++) Assert.False(_moteur.Enfoncer("L1", a, "A"));
        await Task.Delay(120);
        Assert.Equal([('W', true)], _sortie.Copie());
        _moteur.Relacher("L1");
        await Attendre(() => NbTraces == 1);
        Assert.Equal([('W', true), ('W', false)], _sortie.Copie());
    }

    [Fact]
    public async Task Debranchement_relache_tout_meme_au_milieu_d_une_suite()
    {
        _moteur.Enfoncer("L1", Faire(new EtapeRaccourci { Vk = 'W', Mods = Modificateurs.Maj, Maintenir = true }), "A");
        _moteur.Enfoncer("L2", Faire(new EtapePause { Millisecondes = 5000 }, new EtapeRaccourci { Vk = 'X' }), "Z");
        await Attendre(() => _sortie.EncoreBas().Count == 2);
        _moteur.ToutRelacher();
        Assert.Empty(_sortie.EncoreBas());
        var n = _sortie.Copie().Length;
        await Task.Delay(150);
        Assert.Equal(n, _sortie.Copie().Length);
        Assert.DoesNotContain(_sortie.Copie(), e => e.Item1 == 'X');
    }

    [Fact]
    public async Task Deux_touches_qui_tiennent_le_meme_modificateur_ne_se_le_volent_pas()
    {
        _moteur.Enfoncer("L1", Faire(new EtapeRaccourci { Vk = 'A', Mods = Modificateurs.Ctrl, Maintenir = true }), "");
        _moteur.Enfoncer("L2", Faire(new EtapeRaccourci { Vk = 'B', Mods = Modificateurs.Ctrl, Maintenir = true }), "");
        await Attendre(() => _sortie.EncoreBas().Count == 3);
        _moteur.Relacher("L1");
        await Attendre(() => _sortie.EncoreBas().Count == 2);
        Assert.Contains((ushort)0xA2, _sortie.EncoreBas());
        _moteur.Relacher("L2");
        await Attendre(() => _sortie.EncoreBas().Count == 0);
    }

    [Fact]
    public async Task Suite_dans_l_ordre_et_une_erreur_n_arrete_pas_la_suite()
    {
        _moteur.Enfoncer("F1", Faire(new EtapeSon { Fichier = @"Z:\absent.wav" }, new EtapeOuvrir { Cible = "plagnito.com" }, new EtapeSilence(), new EtapeMedia()), "F1");
        _moteur.Relacher("F1");
        await Attendre(() => NbTraces == 4);
        Assert.Equal([true, false, false, false], _traces.Select(t => t.Erreur));
        Assert.Contains("introuvable", _traces[0].Texte);
        Assert.Equal(["plagnito.com"], _lanceur.Ouverts);
        Assert.Equal(1, _mixeur.Silences);
        Assert.Equal((ushort)0xB3, _sortie.Copie()[0].Item1);
    }

    [Fact]
    public async Task Commande_lancee_et_son_echec_tardif_est_dit()
    {
        _moteur.Enfoncer("F1", Faire(new EtapeCommande { Ligne = "ver" }, new EtapeCommande()), "F1");
        await Attendre(() => NbTraces == 3);
        Assert.Equal(["> ver"], _lanceur.Ouverts);
        Assert.Contains("code 3", _traces[0].Texte);
        Assert.True(_traces[2].Erreur); // commande vide
    }

    [Fact]
    public async Task Une_touche_dont_la_suite_tourne_encore_ne_repart_pas()
    {
        var a = Faire(new EtapePause { Millisecondes = 200 }, new EtapeSilence());
        Assert.True(_moteur.Enfoncer("F1", a, ""));
        _moteur.Relacher("F1");
        Assert.False(_moteur.Enfoncer("F1", a, ""));
        _moteur.Relacher("F1");
        await Attendre(() => NbTraces == 2);
        Assert.Equal(1, _mixeur.Silences);
    }
}

public sealed class TestsClavier
{
    public static TheoryData<string> Plans => [.. PlanClavier.Tous.Select(p => p.Id)];

    [Theory]
    [InlineData("RPI79", 79, 78, 0)] [InlineData("ISO105", 105, 105, 0)] [InlineData("RPI79", 82, 81, 3)] [InlineData("ISO105", 111, 111, 6)]
    [InlineData("ANSI104", 104, 104, 0)] [InlineData("RPI78", 78, 77, 0)] [InlineData("ANSI104", 108, 108, 4)]
    public void Plan_complet_sans_code_en_double_ni_chevauchement(string id, int touches, int codes, int ajoutees)
    {
        // Des codes qu'aucun clavier courant n'envoie, dont un déjà présent et un hors plage, à ignorer.
        var plan = PlanClavier.Trouver(id)!.Avec([.. Enumerable.Range(0x85, ajoutees).Select(u => (byte)u), 0x04, 0xF0, 0x01]);
        var t = plan.Touches;
        Assert.Equal(touches, t.Count);
        Assert.Equal(codes, t.Where(x => !x.Muette).Select(x => x.Usage).Distinct().Count());
        Assert.Equal(touches, t.Select(x => x.Id).Distinct().Count());
        foreach (var a in t)
        {
            Assert.InRange(a.X + a.L, 0, plan.Largeur + 0.5);
            Assert.InRange(a.Y + a.H, 0, plan.Hauteur + 0.5);
            foreach (var b in t.Where(b => b != a))
                Assert.False(a.X < b.X + b.L && b.X < a.X + a.L && a.Y < b.Y + b.H && b.Y < a.Y + a.H
                    && !(a.EstEntree || b.EstEntree), $"{a.Id} chevauche {b.Id}");
        }
    }

    [Theory]
    [InlineData("FR", "L1", "A")] [InlineData("FR", "M1", "Q")] [InlineData("FR", "B1", "W")] [InlineData("FR", "M10", "M")]
    [InlineData("DE", "L6", "Z")] [InlineData("DE", "B1", "Y")] [InlineData("UK", "L1", "Q")] [InlineData("FR", "N0", "0")]
    [InlineData("US", "L1", "Q")] [InlineData("US", "M12", "\\")] [InlineData("US", "M11", "'")] [InlineData("US", "B1", "Z")] [InlineData("US", "AltD", "Alt")] [InlineData("UK", "AltD", "Alt Gr")] [InlineData("US", "N00", "`")]
    public void Legendes(string v, string id, string attendu) => Assert.Equal(attendu, Disposition.Legende(id, v));

    [Theory]
    [InlineData("ANSI104", "ISO105")] [InlineData("RPI78", "RPI79")]
    public void Un_plan_américain_est_le_plan_ISO_sans_touche_à_gauche_de_Z_et_avec_une_Entrée_droite(string ansi, string iso)
    {
        var (a, i) = (PlanClavier.Trouver(ansi)!, PlanClavier.Trouver(iso)!);
        Assert.Null(a.Touche("B0"));
        var entree = a.Touche("Entree")!;
        Assert.False(entree.EstEntree);
        Assert.Equal(i.Touche("M1")!.Y, entree.Y);
        // « \ » au-dessus d'Entrée, alignées à droite ; Maj gauche finit où finissait la touche « < ».
        var barre = a.Touche("M12")!;
        Assert.Equal(i.Touche("L1")!.Y, barre.Y);
        Assert.Equal(entree.X + entree.L, barre.X + barre.L, 3);
        Assert.Equal(i.Touche("B0")!.X + i.Touche("B0")!.L, a.Touche("MajG")!.L, 3);
        // Les deux codes que les fabricants donnent à cette touche y mènent.
        Assert.Equal("M12", a.DepuisUsage(0x31)!.Id);
        Assert.Equal("M12", a.DepuisUsage(0x32)!.Id);
        // Le reste ne bouge pas : changer de plan garde les actions et leur place.
        foreach (var t in a.Touches.Where(t => t.Id is not ("MajG" or "Entree" or "M12")))
            Assert.Equal((i.Touche(t.Id)!.X, i.Touche(t.Id)!.Y, i.Touche(t.Id)!.Usage), (t.X, t.Y, t.Usage));
    }

    [Fact]
    public void Le_clavier_Raspberry_Pi_américain_se_reconnaît_à_son_nom()
    {
        Assert.Equal("US", PiloteClavier.VarianteDepuisNom("RPI Wired Keyboard 4"));
        Assert.Equal("RPI78", PlanClavier.Raspberry("US").Id);
        Assert.Equal("RPI79", PlanClavier.Raspberry("DE").Id);
        Assert.Equal("RPI79", PlanClavier.Raspberry(null).Id);
    }

    [Theory]
    [InlineData("fr", "fr-FR", "FR")] [InlineData("fr", "en-US", "FR")] [InlineData("en", "en-US", "US")] [InlineData("en", "en-GB", "UK")]
    [InlineData("en", "en-IE", "UK")] [InlineData("en", "en-AU", "US")] [InlineData("en", "de-DE", "US")]
    public void Lettres_par_défaut_selon_la_langue_et_le_pays(string langue, string culture, string attendu)
    {
        Assert.Equal(attendu, Disposition.ParDefautPour(langue, culture));
        Assert.Equal(attendu == "US" ? "ANSI104" : "", Disposition.PlanPour(attendu));
    }

    [Fact]
    public void Toutes_les_touches_ont_une_legende_dans_chaque_variante()
    {
        foreach (var v in Disposition.Legendes.Keys)
            foreach (var t in PlanClavier.Tous.SelectMany(p => p.Avec([0x66, 0x68, 0x85]).Touches)) Assert.NotEqual("", Disposition.Legende(t.Id, v));
    }

    [Fact]
    public void Chaque_touche_est_aussi_reconnue_par_son_code_materiel()
    {
        var vus = new HashSet<byte>();
        for (ushort c = 1; c < 0x60; c++) { vus.Add(CodesMateriels.VersUsage(c, false)); vus.Add(CodesMateriels.VersUsage(c, true)); }
        vus.Add(CodesMateriels.VersUsage(0x1D, 4, 0x13)); // Pause
        foreach (var t in PlanClavier.Tous.SelectMany(p => p.Touches).Where(t => !t.Muette)) Assert.True(vus.Contains(t.Usage), t.Id);
        Assert.Equal(0, CodesMateriels.VersUsage(0x2A, true)); // faux Maj ajouté par Windows autour des flèches
    }

    [Fact]
    public void Pause_et_faux_Maj_ne_sont_pas_pris_pour_d_autres_touches()
    {
        Assert.Equal(0x48, CodesMateriels.VersUsage(0x1D, 4, 0x13));
        Assert.Equal(0x48, CodesMateriels.VersUsage(0x1D, 5, 0x13));
        Assert.Equal(0, CodesMateriels.VersUsage(0x45, 0, 0xFF)); // second morceau de Pause
        Assert.Equal(0x53, CodesMateriels.VersUsage(0x45, 0, 0x90)); // le vrai Verr num
        Assert.Equal(0xE0, CodesMateriels.VersUsage(0x1D, 0, 0x11));
        Assert.Equal(0, CodesMateriels.VersUsage(0x2A, 2, 0xFF));
        Assert.Equal(0x59, CodesMateriels.VersUsage(0x4F, 0, 0x23)); // 1 du pavé, verrou éteint
        Assert.Equal(0x4D, CodesMateriels.VersUsage(0x4F, 2, 0x23)); // Fin
    }

    [Fact]
    public void Fn_ramene_a_la_touche_physique_et_le_pave_numerique_reste_distinct()
    {
        Assert.Equal("F1", PlanClavier.Compact.DepuisUsage(0x44)!.Id);
        Assert.Equal("Gauche", PlanClavier.Compact.DepuisUsage(0x4A)!.Id);
        Assert.Null(PlanClavier.Compact.DepuisUsage(0xF0));
        Assert.Equal("F11", PlanClavier.Complet.DepuisUsage(0x44)!.Id);
        Assert.Equal("P1", PlanClavier.Complet.DepuisUsage(0x59)!.Id);
        Assert.Equal("1", Disposition.Legende("P1", "FR"));
        Assert.Equal("1 du pavé numérique", Disposition.NomComplet("P1", "FR"));
        Assert.Equal("Pause", Disposition.NomComplet("Pause", "FR"));
        // Ce qui est commun aux deux plans garde son identifiant : changer de plan garde les actions.
        Assert.All(PlanClavier.Compact.Touches.Where(t => !t.Muette), t => Assert.Equal(t.Usage, PlanClavier.Complet.Touche(t.Id)!.Usage));
    }

    [Fact]
    public void Rapports_HID_enfoncement_relachement_et_debordement()
    {
        var d = new DecodeurClavier();
        Assert.Equal([((byte)0x3E, true)], d.Lire([0, 0, 0x3E, 0, 0, 0, 0, 0]));
        Assert.Empty(d.Lire([0, 0, 0x3E, 0, 0, 0, 0, 0]));
        Assert.Equal([((byte)0xE1, true), ((byte)0x04, true)], d.Lire([2, 0, 0x3E, 4, 0, 0, 0, 0]).OrderByDescending(x => x.Usage));
        Assert.Empty(d.Lire([2, 0, 1, 1, 1, 1, 1, 1])); // trop de touches : on garde l'état
        Assert.Empty(d.Lire([2, 0, 4]));                 // rapport tronqué
        Assert.Equal([((byte)0x04, false), ((byte)0x3E, false), ((byte)0xE1, false)], d.Lire(new byte[8]).OrderBy(x => x.Usage));
    }
}

public sealed class TestsPilote
{
    [Theory]
    [InlineData(@"USB\VID_04D9&PID_0006&MI_00\7&12AB34CD&0&0000", true)]
    [InlineData(@"USB\VID_C0F4&PID_01B0&MI_00\6&12AB34D2&0&0000", true)]
    [InlineData(@"USB\VID_C0F4&PID_01B0&MI_01\6&12AB34D2&0&0001", false)]
    [InlineData(@"USB\VID_C0F4&PID_01B0\5&12AB34CF&0&6", false)]
    [InlineData("USB\\VID_C0F4&PID_01B0&MI_00\\6&1\n", false)]
    [InlineData(@"HID\VID_C0F4&PID_01B0&MI_00\7&1&0&0000", false)]
    [InlineData(@"USB\VID_04D9&PID_0006\6&12AB34CE&0&1", false)]
    [InlineData(@"USB\VID_04D9&PID_0006&MI_01\7&12AB34CD&0&0001", false)]
    [InlineData(@"USB\VID_05E3&PID_0610\5&12AB34CF&0&11", false)]
    [InlineData(@"USB\VID_1B1C&PID_1BA4&MI_00\7&12AB34D0&0&0000", false)]
    [InlineData(@"USB\VID_0461&PID_4ED4&MI_01\7&12AB34D1&0&0000", false)]
    [InlineData(@"USB\VID_04D9&PID_0006&MI_00\..\x", false)]
    [InlineData("USB\\VID_04D9&PID_0006&MI_00\\7&1\nUSB\\VID_1B1C&PID_1BA4&MI_00\\7", false)]
    [InlineData("", false)]
    public void Seules_les_touches_principales_d_un_clavier_ordinaire(string id, bool ok) => Assert.Equal(ok, PiloteClavier.EstAutorise(id));

    [Theory]
    [InlineData("RPI Wired Keyboard 5", "DE")] [InlineData("RPI Wired Keyboard 2", "FR")] [InlineData("RPI Wired Keyboard 1", "UK")]
    [InlineData("RPI Wired Keyboard 4", "US")] [InlineData("Clavier 5", null)] [InlineData("", null)]
    public void Variante_lue_dans_le_nom_USB(string nom, string? attendu) => Assert.Equal(attendu, PiloteClavier.VarianteDepuisNom(nom));

    [Fact]
    public void Le_chemin_WinUSB_doit_etre_celui_de_MI_00()
    {
        const string choisi = @"USB\VID_04D9&PID_0006&MI_00\7&12AB34CD&0&0000";
        Assert.True(PiloteClavier.CheminAutorise(@"\\?\usb#vid_04d9&pid_0006&mi_00#7&12ab34cd&0&0000#{6b0c6b59}", choisi));
        Assert.False(PiloteClavier.CheminAutorise(@"\\?\usb#vid_04d9&pid_0006&mi_01#7&12ab34cd&0&0001#{6b0c6b59}", choisi));
        Assert.False(PiloteClavier.CheminAutorise(@"\\?\usb#vid_c0f4&pid_01b0&mi_00#6&12ab34d2&0&0000#{6b0c6b59}", choisi)); // l'autre clavier
        Assert.False(PiloteClavier.CheminAutorise(@"\\?\usb#vid_04d9&pid_0006&mi_00#7&12ab34cd&0&0000#{6b0c6b59}", ""));
    }

    [Fact]
    public void Refus_sans_clavier_pour_ecrire_ou_hors_des_claviers()
    {
        var dits = new List<string>();
        Assert.Equal(ResultatPilote.Refuse, PiloteClavier.Reserver(@"USB\VID_1B1C&PID_1BA4&MI_00\6&12AB34D0&0&0000", "", dits.Add, simuler: true));
        Assert.Contains("logiciel", dits[0]);
        Assert.Contains("secondaire", PiloteClavier.Refus(@"USB\VID_C0F4&PID_01B0&MI_01\6&12AB34D2&0&0001"));
        Assert.NotNull(PiloteClavier.Refus(@"USB\VID_05E3&PID_0610\5&12AB34CF&0&11"));
        Assert.NotNull(PiloteClavier.Refus(""));
    }
}

public sealed class TestsStockage : IDisposable
{
    private readonly string _d = Path.Combine(Path.GetTempPath(), "keybrad-test-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_d)) Directory.Delete(_d, true); }

    private static Reglages Exemple()
    {
        var r = Reglages.Initiaux();
        r.Profils[0].Touches["F5"] = new Affectation
        {
            Nom = "Applaudissements", Couleur = "#D9705F",
            Etapes = [new EtapeSon { Fichier = @"C:\sons\été.mp3", Mode = ModeSon.MarcheArret }, new EtapeRaccourci { Vk = 0x7C, Mods = Modificateurs.Ctrl | Modificateurs.Alt }, new EtapePause(), new EtapeMedia { Commande = CommandeMedia.Muet }, new EtapeOuvrir { Cible = "x" }, new EtapeProfil { Profil = "y" }, new EtapeSilence()],
        };
        return r;
    }

    [Fact]
    public void Aller_retour_complet()
    {
        var s = new Stockage(_d);
        s.Ecrire(Exemple());
        var a = s.Lire().Profils[0].Touches["F5"];
        Assert.Equal("Applaudissements", a.Nom);
        Assert.Equal(7, a.Etapes.Count);
        Assert.Equal(Modificateurs.Ctrl | Modificateurs.Alt, ((EtapeRaccourci)a.Etapes[1]).Mods);
        Assert.Equal(ModeSon.MarcheArret, ((EtapeSon)a.Etapes[0]).Mode);
        Assert.Null(s.Avertissement);
        Assert.False(File.Exists(s.Fichier + ".tmp"));
    }

    [Fact]
    public void Le_nouveau_nom_s_annonce_une_seule_fois_a_qui_avait_des_reglages()
    {
        Assert.False(new Stockage(Path.Combine(_d, "neuf")).AnnoncerLeNom());
        var avant = new Stockage(Path.Combine(_d, "avant"));
        avant.Ecrire(Reglages.Initiaux());
        var texte = File.ReadAllText(avant.Fichier);
        Assert.True(avant.AnnoncerLeNom());
        Assert.False(avant.AnnoncerLeNom());
        Assert.Equal(texte, File.ReadAllText(avant.Fichier));
    }

    [Fact]
    public void Reglages_de_Pupitre_repris_une_seule_fois_sans_toucher_a_l_ancien()
    {
        var ancien = new Stockage(Path.Combine(_d, "Pupitre"));
        var neuf = new Stockage(Path.Combine(_d, "KeyBrad"));
        Assert.False(neuf.Reprendre(ancien.Dossier)); // rien à reprendre
        Assert.False(Directory.Exists(neuf.Dossier));
        ancien.Ecrire(Exemple());
        var avant = File.ReadAllText(ancien.Fichier);
        Assert.True(neuf.Reprendre(ancien.Dossier));
        Assert.Equal("Applaudissements", neuf.Lire().Profils[0].Touches["F5"].Nom);
        neuf.Ecrire(Reglages.Initiaux());
        Assert.False(neuf.Reprendre(ancien.Dossier)); // les nouveaux réglages ne sont jamais écrasés
        Assert.Empty(neuf.Lire().Profils[0].Touches);
        Assert.Equal(avant, File.ReadAllText(ancien.Fichier));
    }

    [Fact]
    public void Fichier_abime_la_sauvegarde_revient_et_l_original_est_garde()
    {
        var s = new Stockage(_d);
        s.Ecrire(Exemple());
        s.Ecrire(Exemple());
        File.WriteAllText(s.Fichier, "{ \"profils\": [");
        Assert.Single(s.Lire().Profils[0].Touches);
        Assert.NotNull(s.Avertissement);
        Assert.Single(Directory.GetFiles(_d, "reglages.illisible-*.json"));
    }

    [Fact]
    public void Fichier_incomplet_repare()
    {
        var r = Stockage.Deserialiser("""{"profils":[{"id":"a","nom":"X","touches":{"Inconnue":{},"F1":{"etapes":null}}},null],"legendes":"ZZ","profilActif":"rien"}""")!;
        Assert.Equal("a", r.ProfilActif);
        Assert.Equal("AUTO", r.Legendes);
        Assert.Equal("AUTO", Stockage.Deserialiser("""{"version":1,"legendes":"FR"}""")!.Legendes);
        Assert.Equal("FR", Stockage.Deserialiser("""{"version":2,"legendes":"FR"}""")!.Legendes);
        Assert.Equal(["Inconnue", "F1"], r.Profils[0].Touches.Keys); // peut-être d'un autre plan : gardée, sans être dessinée
        Assert.Empty(r.Profils[0].Touches["F1"].Etapes);
    }

    [Fact]
    public void Reglages_d_un_seul_clavier_repris_dans_une_fiche()
    {
        var r = Stockage.Deserialiser("""
            {"version":2,"profilActif":"b","profils":[{"id":"a","nom":"X","touches":{}},{"id":"b","nom":"Y","touches":{"F1":{"nom":"Z"}}}],"legendes":"DE",
             "clavier":"USB\\VID_04D9&PID_0006&MI_00\\7&12AB34CD&0&0000","modeEssai":true,"verifications":{"RPI Wired Keyboard 5":{"terminee":true,"vues":["F1"]}}}
            """)!;
        Assert.Equal("VID_04D9&PID_0006|RPI Wired Keyboard 5", r.Actif);
        Assert.Equal(("RPI79", "DE", "b"), (r.Fiche.Plan, r.Legendes, r.ProfilActif));
        Assert.True(r.ModeEssai && r.Fiche.Releve!.Terminee);
        Assert.Equal("Z", r.Profils[1].Touches["F1"].Nom);
        var json = Stockage.Serialiser(r);
        Assert.DoesNotContain("verifications", json); // l'ancienne forme n'est plus écrite
        var relu = Stockage.Deserialiser(json)!;
        Assert.Equal("Z", relu.Profils[1].Touches["F1"].Nom);
        Assert.Equal(r.Actif, relu.Actif);
    }
}

public sealed class TestsDivers
{
    [Fact]
    public void La_bulle_ne_cache_jamais_la_touche_et_ne_sort_jamais()
    {
        foreach (var (l, h) in new[] { (1084.0, 561.0), (1244, 701), (1904, 1001) })
        {
            var zone = new Cadre(10, 10, l - 20, h - 56);
            foreach (var plan in PlanClavier.Tous)
            foreach (var t in plan.Touches)
                foreach (var voulue in new[] { 150.0, 420, 2000 })
                {
                    double large = plan.Largeur + 58, echelle = Math.Min((l - 48) / large, (h - 114) / (plan.Hauteur + 58));
                    var touche = new Cadre((l - large * echelle) / 2 + (29 + t.X) * echelle, 62 + (27 + t.Y) * echelle, t.L * echelle, t.H * echelle);
                    var b = Placement.Calculer(touche, 456, voulue, zone);
                    Assert.False(b.Touche(touche), $"{t.Id} cachée en {l}x{h}");
                    Assert.True(b.X >= zone.X && b.Y >= zone.Y && b.Droite <= zone.Droite + .01 && b.Bas <= zone.Bas + .01, $"{t.Id} déborde en {l}x{h}");
                    Assert.True(b.H >= Math.Min(voulue, 280), $"{t.Id} : bulle de {b.H} px seulement en {l}x{h}");
                }
        }
    }

    [Theory]
    [InlineData("plagnito.com", "https://plagnito.com")]
    [InlineData("docu.plagnito.com/keybrad?x=1", "https://docu.plagnito.com/keybrad?x=1")]
    [InlineData("https://a.fr", "https://a.fr")]
    [InlineData("notepad.exe", "notepad.exe")]
    [InlineData("discord://", "discord://")]
    [InlineData(@"D:\absent\truc.mp3", @"D:\absent\truc.mp3")]
    [InlineData("notepad", "notepad")]
    public void Cibles(string tape, string attendu) => Assert.Equal(attendu, Ouverture.Normaliser(tape));

    [Fact]
    public void Media_Foundation_decode_un_wav_genere()
    {
        var f = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            const int freq = 44100, n = 22050;
            using (var w = new BinaryWriter(File.Create(f)))
            {
                w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(freq); w.Write(freq * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
                for (var i = 0; i < n; i++) w.Write((short)(8000 * Math.Sin(i * 2 * Math.PI * 440 / freq)));
            }
            var s = Decodeur.Lire(f);
            Assert.Equal((1, freq), (s.Canaux, s.Frequence));
            Assert.InRange(s.Duree.TotalSeconds, 0.49, 0.51);
            Assert.InRange(s.Echantillons.Max(), (short)7900, (short)8001);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Un_fichier_qui_n_est_pas_un_son_est_refuse_clairement()
    {
        var f = Path.GetTempFileName();
        File.WriteAllText(f, "pas un son");
        try { Assert.Contains("format audio", Assert.Throws<InvalidOperationException>(() => Decodeur.Lire(f)).Message); }
        finally { File.Delete(f); }
    }
}
