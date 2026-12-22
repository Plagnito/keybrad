using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using KeyBrad.App;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

/// <summary>Essais sur le vrai Windows : seulement avec KEYBRAD_REEL=1, car ils simulent F24 et ouvrent la sortie audio.</summary>
public sealed class FaitReelAttribute : FactAttribute
{
    public FaitReelAttribute() { if (Environment.GetEnvironmentVariable("KEYBRAD_REEL") != "1") Skip = "KEYBRAD_REEL=1 pour simuler de vraies touches"; }
}

public sealed partial class TestsReels
{
    private const ushort F24 = 0x87;
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int vk);
    internal static bool Basse(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
    internal static bool Attendre(Func<bool> f, int ms = 4000)
    {
        for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Thread.Sleep(10))
            try { if (f()) return true; }
            catch (IOException) { /* l'autre programme tient encore le fichier ouvert */ }
        return f();
    }

    [FaitReel]
    public void Windows_voit_la_touche_simulee_puis_son_relachement()
    {
        using var t = new TouchesTenues(new SortieWindows());
        Assert.False(Basse(F24));
        t.Enfoncer(F24);
        Assert.True(Attendre(() => Basse(F24)));
        t.ToutRelacher();
        Assert.True(Attendre(() => !Basse(F24)));
    }

    [FaitReel]
    public void KeyBrad_tue_brutalement_le_gardien_relache()
    {
        using var parent = Process.Start(new ProcessStartInfo("ping", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        using var gardien = Process.Start(Path.Combine(AppContext.BaseDirectory, "KeyBrad.exe"), ["--gardien", parent.Id.ToString()]);
        var t = new TouchesTenues(new SortieWindows(), Gardien.NomPartage(parent.Id));
        try
        {
            Thread.Sleep(800);
            t.Enfoncer(F24);
            Assert.True(Attendre(() => Basse(F24)));
            Thread.Sleep(300);
            Assert.True(Basse(F24)); // le gardien ne relâche pas tant que l'application vit
            parent.Kill();
            Assert.True(Attendre(() => !Basse(F24)));
            Assert.True(gardien.WaitForExit(3000));
        }
        finally { t.Dispose(); if (!parent.HasExited) parent.Kill(); if (!gardien.HasExited) gardien.Kill(); }
    }

    /// <summary>« Par le Bureau » est le chemin pris quand KeyBrad est en administrateur.</summary>
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Commande_et_programme_se_lancent(bool parLeBureau)
    {
        if (Environment.GetEnvironmentVariable("KEYBRAD_REEL") != "1") return;
        var d = Directory.CreateTempSubdirectory("keybrad essai ").FullName; // espace voulu dans le chemin
        try
        {
            var l = new LanceurWindows { ParLeBureau = parLeBureau };
            var temoin = Path.Combine(d, "témoin.txt");
            l.Commander($"echo \"a b\"> \"{temoin}\"", false, e => Assert.Fail(e));
            Assert.True(Attendre(() => File.Exists(temoin) && File.ReadAllText(temoin).Contains("\"a b\"")));
            var autre = Path.Combine(d, "autre.txt");
            File.WriteAllText(Path.Combine(d, "x.cmd"), "@cd > \"%~dp0autre.txt\"\r\n@exit");
            l.Ouvrir(Path.Combine(d, "x.cmd"), "");
            Assert.True(Attendre(() => File.Exists(autre) && new FileInfo(autre).Length > 0));
            Thread.Sleep(300);
        }
        finally { Directory.Delete(d, true); }
    }

    [FaitReel]
    public void Commande_en_erreur_signalee()
    {
        string? echec = null;
        new LanceurWindows { ParLeBureau = false }.Commander("exit 7", false, e => echec = e);
        Assert.True(Attendre(() => echec is not null));
        Assert.Contains("7", echec);
    }

    [FaitReel]
    public void La_sortie_audio_joue_superpose_arrete_et_se_libere()
    {
        var f = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wav");
        using (var w = new BinaryWriter(File.Create(f)))
        {
            const int n = 48000 * 2; // 2 s de silence : rien ne s'entend
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2); w.Write(new byte[n * 2]);
        }
        try
        {
            using var m = new MixeurWindows();
            m.Jouer("a", new EtapeSon { Fichier = f, Mode = ModeSon.Superposer });
            m.Jouer("a", new EtapeSon { Fichier = f, Mode = ModeSon.Superposer });
            Assert.Equal(2, m.EnCours);
            m.Jouer("a", new EtapeSon { Fichier = f, Mode = ModeSon.MarcheArret });
            var t = Stopwatch.StartNew();
            Assert.True(Attendre(() => m.EnCours == 0, 1000)); // arrêtés bien avant leurs 2 s
            m.Jouer("a", new EtapeSon { Fichier = f, Mode = ModeSon.Recommencer });
            t.Restart();
            Assert.True(Attendre(() => m.EnCours == 0));
            Assert.InRange(t.ElapsedMilliseconds, 1800, 3000); // va au bout, à la bonne vitesse
            m.Sortie = "Sortie qui n'existe pas";
            Assert.Throws<InvalidOperationException>(() => m.Jouer("a", new EtapeSon { Fichier = f }));
        }
        finally { File.Delete(f); }
    }
}

[Collection("ets2")]
public sealed class TestsAtelier
{
    internal static void SurFilWpf(Action<Atelier, string> faire)
    {
        Exception? erreur = null;
        var d = Path.Combine(Path.GetTempPath(), "keybrad-atelier-" + Guid.NewGuid().ToString("N"));
        var fil = new Thread(() =>
        {
            try { using var a = new Atelier(d, materiel: false); faire(a, d); }
            catch (Exception e) { erreur = e; }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        if (Directory.Exists(d)) Directory.Delete(d, true);
        if (erreur is not null) throw new Xunit.Sdk.XunitException(erreur.ToString());
    }

    internal static void Pomper(int ms)
    {
        var f = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); f.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(f);
    }

    [Fact]
    public void Devant_la_touche_se_choisit_ailleurs_elle_agit() => SurFilWpf((a, _) =>
    {
        a.Selection = a.Touches.First(t => t.Id == "F5");
        a.Edition!.Etapes.Add(new EtapePause { Millisecondes = 1 });
        a.Selection = a.Touches.First(t => t.Id == "L1");
        var traces = 0;
        a.Moteur.Trace += _ => Interlocked.Increment(ref traces);

        a.Devant = true;
        a.Recevoir(0x3E, true);
        Assert.Equal("F5", a.Selection!.Id);
        a.Recevoir(0x3E, false);
        Pomper(80);
        Assert.Equal(0, traces);

        a.Devant = false;
        a.Recevoir(0x3E, true);
        Assert.True(a.Selection.Enfoncee);
        a.Recevoir(0x3E, false);
        Assert.False(a.Selection.Enfoncee);
        Pomper(80);
        Assert.Equal(1, traces);
    });

    [Fact]
    public void La_verification_compte_sans_rien_declencher() => SurFilWpf((a, _) =>
    {
        a.Selection = a.Touches.First(t => t.Id == "F1");
        a.Edition!.Etapes.Add(new EtapePause { Millisecondes = 1 });
        var traces = 0;
        a.Moteur.Trace += _ => Interlocked.Increment(ref traces);
        a.CommencerVerification(false);
        foreach (var u in new byte[] { 0x3A, 0x44, 0xF0 }) a.Recevoir(u, true);
        Assert.Equal(1, a.Verification!.Vues); // Fn + F1 et un code inconnu ne comptent pas comme des touches vues
        Assert.Equal("3 au plus", a.Verification.Ensemble);
        Assert.Contains("44", a.Verification.AvecFn);
        Assert.Equal("F0", a.Verification.Inconnues);
        Assert.Equal("1 sur 74", a.Verification.Compte); // 78, moins les 4 mises de côté en mode essai
        Pomper(80);
        Assert.Equal(0, traces);
        a.FinirVerification();
        Assert.DoesNotContain(a.Touches, t => t.Verif != EtatVerif.Aucun || t.Enfoncee);
    });

    [Fact]
    public void Verification_interrompue_reprise_puis_completee_apres_reservation() => SurFilWpf((a, _) =>
    {
        a.Reglages.ModeEssai = true;
        Assert.True(a.VerificationRequise);
        a.CommencerVerification(false);
        a.Recevoir(0x29, true);
        a.FinirVerification(); // « Continuer plus tard »
        Assert.True(a.VerificationRequise);

        a.CommencerVerification(false);
        Assert.Equal(1, a.Verification!.Vues);
        Assert.Equal("F1", a.Verification.Cible);
        a.PasserTouche("F1");
        Assert.Equal("F2", a.Verification.Cible);
        a.PasserTouche("F1"); // un second clic la redemande
        Assert.Equal("F1", a.Verification.Cible);
        a.PasserLeReste();
        Assert.True(a.Verification.Terminee);
        a.FinirVerification();
        Assert.False(a.VerificationRequise);
        Assert.True(a.VerificationFaite(reserve: false));
        Assert.False(a.VerificationFaite(reserve: true)); // logo, Impr et les verrous restent dus

        var releve = a.Reglages.Fiche.Releve!;
        var suite = new Verification(PlanClavier.Compact, "DE", reserve: true, releve);
        var remuantes = Verification.Remuantes.Where(i => PlanClavier.Compact.Touche(i) is not null).ToList();
        Assert.Equal(4, suite.Reste);
        foreach (var id in remuantes) suite.Noter(PlanClavier.Compact.Touche(id)!.Usage, true);
        Assert.True(suite.Terminee);

        a.CommencerVerification(refaire: true);
        a.FinirVerification(); // abandon d'une reprise : l'ancienne reste valable
        Assert.True(a.VerificationFaite(reserve: false));
    });

    [Fact]
    public void Copier_coller_vider_annuler() => SurFilWpf((a, _) =>
    {
        ToucheVue T(string id) => a.Touches.First(t => t.Id == id);
        a.Selection = T("F1");
        a.CopierTouche();
        Assert.False(a.PeutColler); // rien à copier
        a.Edition!.Nom = "Soins";
        a.Edition.Etapes.Add(new EtapeCommande { Ligne = "ver" });
        a.CopierTouche();
        a.Selection = T("F2");
        a.CollerTouche();
        a.Edition!.Nom = "Autre"; // la copie est indépendante
        Assert.Equal("Soins", a.ProfilActif.Touches["F1"].Nom);
        a.Annuler();
        Assert.False(a.ProfilActif.Touches.ContainsKey("F2"));
        a.Selection = T("F1");
        a.ViderTouche();
        Assert.Empty(a.ProfilActif.Touches);
        a.AjouterProfil("Jeu");
        a.Annuler(); // revient dans le bon profil
        Assert.Equal("Principal", a.ProfilActif.Nom);
        Assert.Equal("ver", ((EtapeCommande)a.ProfilActif.Touches["F1"].Etapes[0]).Ligne);
    });

    [Fact]
    public void Chaque_famille_d_action_a_son_type_son_icone_et_se_sauvegarde()
    {
        foreach (var f in Famille.Toutes)
        {
            var e = f.Creer();
            Assert.IsType(Famille.De(e)!.Creer().GetType(), e); // deux familles peuvent partager un type
            var copie = Stockage.Copier(new Affectation { Etapes = [e] });
            Assert.IsType(e.GetType(), copie.Etapes[0]);
        }
    }

    [Fact]
    public void Chaque_clavier_garde_son_plan_ses_lettres_et_ses_actions() => SurFilWpf((a, d) =>
    {
        const string allemand = @"USB\VID_04D9&PID_0006&MI_00\7&12AB34CD&0&0000", azerty = @"USB\VID_C0F4&PID_01B0&MI_00\6&12AB34D2&0&0000", ecrire = @"USB\VID_1B1C&PID_1BA4&MI_00\6&12AB34D0&0&0000";
        void Nommer(string id, string nom) { a.Selection = a.Touches.First(t => t.Id == id); a.Edition!.Nom = nom; }
        Nommer("F1", "Écran");
        a.ChoisirClavier(allemand, ecrire, "RPI Wired Keyboard 5");
        Assert.Equal(("RPI79", "DE", 79), (a.Plan.Id, a.Variante, a.Touches.Count));
        Assert.Equal("Écran", a.ProfilActif.Touches["F1"].Nom); // ce qui était préparé à l'écran suit le premier clavier
        a.AjouterProfil("Jeu");
        a.Reglages.ModeEssai = true;

        a.ChoisirClavier(azerty, ecrire, "usb keyboard");
        Assert.False(a.PlanChoisi); // jamais deviné
        Assert.False(a.Reglages.ModeEssai);
        Assert.Equal("Plan du clavier à choisir", a.EtatClavier);
        Assert.Empty(a.ProfilActif.Touches);
        Assert.Equal(["Principal"], a.Profils.Select(p => p.Nom));
        a.ChoisirPlan("ISO105");
        Assert.Equal((105, "FR", "A"), (a.Touches.Count, a.Variante, a.Touches.First(t => t.Id == "L1").Legende));
        Nommer("P5", "Cinq");

        a.ChoisirClavier(allemand, ecrire, "RPI Wired Keyboard 5");
        Assert.Equal(("Jeu", 79), (a.ProfilActif.Nom, a.Touches.Count));
        // Autre prise : même fiche, autre interface.
        a.ChoisirClavier(azerty.Replace("12AB34D2", "12AB34D9"), ecrire, "usb keyboard");
        Assert.Equal("Cinq", a.Touches.First(t => t.Id == "P5").Nom);
        Pomper(600);
        var r = new Stockage(d).Lire();
        Assert.Equal(2, r.Claviers.Count);
        Assert.Equal(("ISO105", ecrire), (r.Fiche.Plan, r.ClavierPrincipal));
        Assert.Contains("12AB34D9", r.Clavier);
    });

    [Fact]
    public void Une_touche_de_l_autre_clavier_le_met_en_service() => SurFilWpf((a, d) =>
    {
        const string allemand = @"USB\VID_04D9&PID_0006&MI_00\7&12AB34CD&0&0000", azerty = @"USB\VID_C0F4&PID_01B0&MI_00\6&12AB34D2&0&0000";
        ReleveClavier Fait() => new() { Terminee = true };
        a.ChoisirClavier(allemand, "x", "RPI Wired Keyboard 5");
        a.Fiche.Releve = Fait();
        a.Reglages.ModeEssai = true;
        a.ChoisirClavier(azerty, "x", "usb keyboard");
        a.ChoisirPlan("ISO105");
        a.Fiche.Releve = Fait();
        a.RenommerClavier("Bureau");
        Assert.Equal("Bureau", a.NomClavier);

        a.Devant = true;
        a.RecevoirDe(allemand, 0x3A, false); // un relâchement ne change rien
        Assert.Equal("Bureau", a.NomClavier);
        a.RecevoirDe(allemand, 0x3A, true);
        Assert.Equal(("Raspberry Pi", 79, "F1"), (a.NomClavier, a.Touches.Count, a.Selection!.Id));
        Assert.True(a.Reglages.ModeEssai); // chacun garde le sien
        a.RecevoirDe(azerty, 0x59, true);
        Assert.Equal((105, "P1", false), (a.Touches.Count, a.Selection!.Id, a.Reglages.ModeEssai));
        a.RecevoirDe(@"USB\VID_1234&PID_0001&MI_00\6&12AB34D3&0&0000", 0x3A, true); // clavier inconnu
        Assert.Equal("Bureau", a.NomClavier);

        a.CommencerVerification(false);
        a.RecevoirDe(allemand, 0x3A, true);
        Assert.Equal("Bureau", a.NomClavier);
        Assert.False(a.PasserA(a.Claviers.First().Key));
        a.FinirVerification();
        Pomper(600);
        Assert.Equal([("Raspberry Pi", true), ("Bureau", false)], new Stockage(d).Lire().Claviers.Values.Select(f => (f.NomAffiche, f.ModeEssai)));
    });

    [Fact]
    public void La_verification_confirme_le_plan() => SurFilWpf((a, d) =>
    {
        a.ChoisirClavier(@"USB\VID_C0F4&PID_01B0&MI_00\6&12AB34D2&0&0000", "x", "usb keyboard");
        a.ChoisirPlan("ISO105");
        a.CommencerVerification(false);
        Assert.Equal("0 sur 98", a.Verification!.Compte); // 105, moins les 7 mises de côté en mode essai
        a.Recevoir(0x85, true);
        Assert.True(a.Touches.Single(t => t.Id == "X85").Enfoncee); // ajoutée au dessin, tout de suite
        var dessin = a.Touches;
        a.Recevoir(0x85, false);
        a.Recevoir(0x85, true);
        Assert.Same(dessin, a.Touches); // redessiné une seule fois, pas à chaque frappe
        Assert.Equal((106, "1 sur 99", "n° 85"), (a.Touches.Count, a.Verification.Compte, a.Verification.Ajoutees));
        a.Recevoir(0x59, true);
        Assert.Contains("pavé numérique", a.Verification.Derniere);
        a.PasserTouche("F12");
        Assert.Null(a.Verification.Doute);
        a.PasserLeReste();
        Assert.NotNull(a.Verification.Doute); // presque tout manque : le plan est sans doute trop grand
        a.FinirVerification();
        Assert.True(a.Touches.First(t => t.Id == "F12").Absente);
        Assert.False(a.Touches.First(t => t.Id == "P1").Absente);
        a.Selection = a.Touches.First(t => t.Id == "X85");
        a.Edition!.Nom = "Calculatrice";
        Pomper(600);
        var r = new Stockage(d).Lire();
        Assert.Equal([(byte)0x85], r.Fiche.Ajoutees);
        Assert.Equal("Calculatrice", r.Profils[0].Touches["X85"].Nom);

        a.ChoisirPlan("RPI79"); // les actions restent, le relevé est à refaire
        Assert.False(a.VerificationFaite(false));
        a.CommencerVerification(false);
        foreach (var u in new byte[] { 0x59, 0x5A, 0x5B, 0x5C }) a.Recevoir(u, true);
        Assert.Contains("clavier complet", a.Verification!.Avis);
        Assert.Equal(4, a.Verification.Vues);
    });

    [FaitReel]
    public void Windows_recoit_le_texte_signe_par_signe() => SurFilWpf((_, _) =>
    {
        var lu = "";
        Crochet proc = (_, _, l) =>
        {
            if (Marshal.ReadInt32(l) == 0xE7 && (Marshal.ReadInt32(l, 8) & 0x80) == 0) lu += (char)Marshal.ReadInt32(l, 4);
            return 1; // avalé : le texte d'essai ne doit s'écrire nulle part
        };
        var h = SetWindowsHookEx(13, proc, 0, 0);
        Assert.NotEqual(0, h);
        try
        {
            var s = new SortieWindows();
            foreach (var c in "Ça 5 € 😀") s.Ecrire(c);
            Pomper(200);
        }
        finally { UnhookWindowsHookEx(h); }
        Assert.Equal("Ça 5 € 😀", lu);
    });

    private delegate nint Crochet(int code, nint w, nint l);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")] private static extern nint SetWindowsHookEx(int type, Crochet proc, nint module, uint fil);
    [DllImport("user32.dll")] private static extern int UnhookWindowsHookEx(nint h);

    [FaitReel]
    public void Raccourci_saisi_sans_arriver_a_Windows_meme_interface_bloquee()
    {
        const ushort f22 = 0x85, f23 = 0x86, f24 = 0x87;
        var lus = new List<RaccourciLu>();
        using (var c = new SaisieClavier(lu => { lock (lus) lus.Add(lu); }))
        {
            Assert.True(c.Active);
            using var t = new TouchesTenues(new SortieWindows());
            // Ce fil-ci ne traite aucun message, comme une interface occupée à se dessiner.
            foreach (var vk in new[] { f22, f23, f24 }) { t.Enfoncer(vk); Thread.Sleep(30); }
            Assert.False(TestsReels.Basse(f24)); // avalée
            lock (lus) Assert.False(lus[^1].Relachee);
            t.ToutRelacher();
            Thread.Sleep(200);
            lock (lus)
            {
                Assert.True(lus[^1].Relachee);
                Assert.Equal("F22 + F23 + F24", TouchesWindows.Decrire(lus[^1].Mods, lus[^1].Vk, lus[^1].Suite));
            }
        }
        using var apres = new TouchesTenues(new SortieWindows());
        apres.Enfoncer(f24);
        Assert.True(TestsReels.Attendre(() => TestsReels.Basse(f24))); // le clavier est rendu
        apres.ToutRelacher();
    }

    [Fact]
    public void Touche_imprevue_nommee_ou_rattachee_a_une_touche_du_dessin() => SurFilWpf((a, d) =>
    {
        ToucheVue T(string id) => a.Touches.First(t => t.Id == id);
        a.CommencerVerification(false);
        a.Recevoir(0x31, true); // la touche « # » de certains claviers Raspberry Pi
        Assert.True(a.Verification!.EstVue("M12"));
        Assert.Null(a.ANommer);
        a.Recevoir(0x5F, true); // 7 avec Verr num : c'est bien la touche 7 qui répond
        Assert.True(a.Verification.EstVue("N7"));

        a.Recevoir(0x87, true);
        Assert.Equal("X87", a.ANommer!.Id);
        a.Etiqueter("X87", " Ro ");
        Assert.Equal("Ro", T("X87").Legende);
        Assert.Null(a.ANommer);
        Assert.Equal("Ro", a.Verification.Ajoutees);

        a.Recevoir(0x89, true);
        var vues = a.Verification.Vues;
        Assert.Contains(a.SansReponse(), t => t.Id == "L11");
        a.Associer("X89", "L11");
        Assert.Equal((vues, 80), (a.Verification.Vues, a.Touches.Count)); // la touche en plus a disparu, la vraie est vue
        Assert.True(a.Verification.EstVue("L11"));
        Assert.DoesNotContain(a.SansReponse(), t => t.Id == "L11");
        a.Recevoir(0x89, false);
        a.Recevoir(0x89, true);
        Assert.True(T("L11").Enfoncee);
        a.PasserLeReste();
        a.FinirVerification();

        a.Etiqueter("F1", "Aide");
        a.Etiqueter("F2", "F2"); // identique à l'origine : rien à retenir
        Pomper(600);
        var f = new Stockage(d).Lire().Fiche;
        Assert.Equal("L11", f.Codes[0x89]);
        Assert.Equal(["X87", "F1"], f.Etiquettes.Keys);
        Assert.Contains("L11", f.Releve!.Vues);
        a.Etiqueter("F1", "");
        Assert.Equal("F1", T("F1").Legende);
    });

    [Fact]
    public void Touche_jamais_vue_ajoutee_meme_hors_verification() => SurFilWpf((a, _) =>
    {
        a.Devant = true;
        a.Recevoir(0x87, true);
        Assert.Equal("X87", a.Selection!.Id);
        a.Recevoir(0xF0, true); // pas un code de touche
        Assert.Equal(80, a.Touches.Count);
    });

    [Fact]
    public void Touche_ajoutee_a_tort_par_la_0_7_rejoint_sa_place()
    {
        var r = Stockage.Deserialiser("""
            {"version":3,"actif":"k","claviers":{"k":{"plan":"RPI79","ajoutees":[49],"releve":{"vues":["F1","X31"],"passees":["M12"]},
             "profils":[{"id":"a","touches":{"X31":{"nom":"Dièse"}}}]}}}
            """)!;
        var plan = PlanClavier.Compact.Avec(r.Fiche.Ajoutees, r.Fiche.Codes);
        r.Fiche.Rattacher(plan);
        Assert.Equal(79, plan.Touches.Count);
        Assert.Equal("Dièse", r.Profils[0].Touches["M12"].Nom);
        Assert.Equal(["F1", "M12"], r.Fiche.Releve!.Vues);
        Assert.Empty(r.Fiche.Releve.Passees);
        Assert.Empty(r.Fiche.Ajoutees);
        Assert.False(r.Fiche.Releve.Terminee);
        // Tout avait répondu, sauf elle : la vérification est finie.
        r.Fiche.Releve.Vues = [.. PlanClavier.Compact.Touches.Where(t => !t.Muette && t.Id != "M12").Select(t => t.Id), "X31"];
        r.Fiche.Rattacher(plan);
        Assert.True(r.Fiche.Releve.Terminee);
    }

    [Fact]
    public void Clavier_branche_apres_le_demarrage_repris_sans_erreur() => SurFilWpf((a, _) =>
    {
        EtatInterface? etat = null;
        const string id = @"USB\VID_04D9&PID_0006&MI_00\7&12AB34CD&0&0000";
        a.LireClavier = _ => etat;
        (a.Reglages.Clavier, a.Reglages.ModeEssai) = (id, true);
        a.ActualiserClavier();
        if (a.ClavierReserve) return; // le clavier de ce PC est réservé : le mode essai ne s'applique plus
        var attendu = a.EtatClavier;
        Assert.Contains("débranché", attendu);
        Assert.False(a.MessageErreur);
        etat = new(id, true, "HidUsb", "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}");
        Assert.True(etat.Normale);
        Pomper(2600);
        Assert.NotEqual(attendu, a.EtatClavier);
        Assert.False(a.MessageErreur);
    });

    [Fact]
    public void Profil_Euro_Truck_une_touche_a_apprendre_par_commande() => SurFilWpf((a, _) =>
    {
        void Ajouter()
        {
            var p = TestsEts2.PresetDuDepot("euro-truck-au-volant");
            Logiciels.Adopter(p);
            a.AjouterProfilPret(Presets.Adapter(p, PlanClavier.Complet, false, false).Profil);
        }
        Ajouter();
        Assert.Equal("Euro Truck : au volant", a.ProfilActif.Nom);
        var l = a.ProfilActif.Touches.Values.Select(t => (EtapeJeu)t.Etapes[0]).ToList();
        Assert.Equal(l.Count, l.Select(e => (e.ApprendreMods, e.ApprendreVk)).Distinct().Count());
        Ajouter(); // mêmes commandes, mêmes touches
        Assert.Equal(l.Select(e => e.ApprendreVk), a.ProfilActif.Touches.Values.Select(t => ((EtapeJeu)t.Etapes[0]).ApprendreVk));
    });

    [Fact]
    public void Reglages_gardes_par_profil_et_relus_apres_fermeture() => SurFilWpf((a, d) =>
    {
        a.Selection = a.Touches.First(t => t.Id == "N1");
        a.Edition!.Nom = "Soins";
        a.AjouterProfil("Jeu");
        Assert.Equal("", a.Edition!.Nom); // même touche, autre profil : vide
        a.Edition.Etapes.Add(new EtapeRaccourci { Vk = 0x7C });
        a.Edition.Couleur = "#D7695A";
        a.Edition.Etapes.Clear();
        a.Edition.Couleur = "";
        Assert.Empty(a.ProfilActif.Touches); // une touche revenue à vide ne laisse pas de trace
        a.ProfilActif = a.Profils[0];
        Assert.Equal("Soins", a.Edition!.Nom);
        Pomper(600);
        var r = new Stockage(d).Lire();
        Assert.Equal(["Principal", "Jeu"], r.Profils.Select(p => p.Nom));
        Assert.Equal("Soins", r.Profils[0].Touches["N1"].Nom);
        a.SupprimerProfil();
        Assert.Equal("Jeu", a.ProfilActif.Nom);
        a.SupprimerProfil();
        Assert.Single(a.Profils);
    });
}
