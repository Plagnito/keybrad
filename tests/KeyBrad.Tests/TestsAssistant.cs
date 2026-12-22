using Xunit;
using KeyBrad.App;
using KeyBrad.Core;

namespace KeyBrad.Tests;

/// <summary>L'assistant de démarrage, sans fenêtre ni vrai clavier.</summary>
public class TestsAssistant
{
    private const string Pave = @"USB\VID_AAAA&PID_0001&MI_00\1", Ecrire = @"USB\VID_BBBB&PID_0002&MI_00\2", Souris = @"USB\VID_CCCC&PID_0003&MI_00\3";
    private const byte A = 0x14, Z = 0x1A; // positions des deux premières lettres : L1 et L2

    private static ClavierVu Inconnu => new("Clavier d'essai", null, "FR");
    private static Assistant Neuf(ClavierVu? vu = null, (string, ClavierVu)? actuel = null) => new(id => id == Souris ? "Une souris partage cet appareil." : null, (a, b) => a == b, _ => vu ?? Inconnu,
        new ClavierVu("", PlanClavier.Compact, "FR")) { Actuel = actuel };

    private static bool Appui(Assistant x, string clavier, byte usage)
    {
        var agir = x.Recevoir(new(clavier, usage, true));
        x.Recevoir(new(clavier, usage, false));
        return agir;
    }

    private static Assistant JusquALaTouche(ClavierVu? vu = null)
    {
        var x = Neuf(vu);
        Appui(x, Pave, A);
        Appui(x, Ecrire, A);
        x.Avancer();
        if (x.Etape == EtapeAssistant.Forme) { x.ChoisirForme(true); x.Avancer(); }
        x.ChoisirAction(Assistant.Actions[0]);
        x.Avancer();
        Assert.Equal(EtapeAssistant.Touche, x.Etape);
        return x;
    }

    // ---------- S'ouvrir seul ----------

    [Fact]
    public void Il_s_ouvre_au_tout_premier_lancement_et_une_seule_fois()
    {
        var r = Reglages.Initiaux();
        Assert.True(Assistant.DoitSOuvrir(r));
        r = Stockage.Deserialiser(Stockage.Serialiser(r))!; // fermé brutalement avant d'avoir répondu
        Assert.True(Assistant.DoitSOuvrir(r));
        r.AssistantVu = true;
        Assert.False(Assistant.DoitSOuvrir(Stockage.Deserialiser(Stockage.Serialiser(r))!));
    }

    [Fact]
    public void Une_version_anterieure_deja_reglee_ne_le_voit_pas()
    {
        static bool Ouvre(Action<Reglages> regler)
        {
            var r = Reglages.Initiaux();
            regler(r);
            var json = Stockage.Serialiser(r).Replace("\"assistantVu\": false,", ""); // comme l'écrivait une version d'avant
            Assert.DoesNotContain("assistantVu", json);
            return Assistant.DoitSOuvrir(Stockage.Deserialiser(json)!);
        }
        Assert.True(Ouvre(_ => { }));
        Assert.True(Ouvre(r => r.Profils[0].Nom = "Main")); // le même profil d'origine, en anglais
        Assert.False(Ouvre(r => r.Claviers["VID_AAAA&PID_0001|x"] = new() { Interface = Pave }));
        Assert.False(Ouvre(r => r.Profils.Add(new() { Nom = "Jeu" })));
        Assert.False(Ouvre(r => r.Profils[0].Nom = "Montage"));
        Assert.False(Ouvre(r => r.Profils[0].Touches["L1"] = new() { Nom = "x" }));
        Assert.False(Ouvre(r => r.Extensions["obs"] = new()));
        Assert.False(Ouvre(r => r.Planche.Sons.Add(new() { Nom = "Rire", Fichier = "rire.mp3" })));
        // Les versions 1 et 2 n'avaient qu'un clavier, à la racine.
        Assert.False(Assistant.DoitSOuvrir(Stockage.Deserialiser("""{"version":2,"clavier":"USB\\VID_04D9&PID_0006&MI_00\\1","profils":[{"id":"a","nom":"Principal"}],"profilActif":"a"}""")!));
    }

    // ---------- Le clavier ----------

    [Fact]
    public void Les_deux_claviers_se_montrent_en_appuyant()
    {
        var x = Neuf();
        Assert.True(x.Ecoute);
        Assert.False(x.PeutAvancer);
        Assert.Equal("Étape 1 sur 4", x.Progression);
        // Le relâchement de la touche Entrée qui a ouvert l'assistant ne désigne rien.
        x.Recevoir(new(Ecrire, 0x28, false));
        Assert.Equal("", x.Interface);

        Appui(x, Souris, A);
        Assert.Equal("", x.Interface);
        Assert.Equal("Une souris partage cet appareil.", x.Avis);

        Appui(x, Pave, A);
        Assert.Equal(Pave, x.Interface);
        Assert.Equal("", x.Avis);
        Appui(x, Pave, Z); // un seul clavier branché
        Assert.Contains("même clavier", x.Avis);
        Assert.False(x.PeutAvancer);
        Appui(x, Ecrire, A);
        Assert.Equal(Ecrire, x.Principal);
        Assert.True(x.PeutAvancer);
        Assert.False(x.Ecoute); // Entrée peut de nouveau servir à continuer
        Appui(x, Souris, A);
        Assert.Equal((Pave, Ecrire), (x.Interface, x.Principal));

        x.Reculer(); // « Recommencer »
        Assert.Equal((EtapeAssistant.Clavier, "", ""), (x.Etape, x.Interface, x.Principal));
    }

    [Fact]
    public void Avec_un_seul_clavier_on_prepare_la_touche_a_l_ecran()
    {
        var x = Neuf();
        x.ContinuerSansClavier(); // pas sans avoir lu l'explication
        Assert.Equal(EtapeAssistant.Clavier, x.Etape);
        Appui(x, Pave, A);
        x.ExpliquerSeul();
        Assert.True(x.Seul);
        Assert.Equal("", x.Interface); // son seul clavier n'est surtout pas retenu
        Appui(x, Pave, A);
        Assert.Equal("", x.Interface);
        x.Reculer();
        Assert.False(x.Seul);
        x.ExpliquerSeul();
        x.ContinuerSansClavier();
        Assert.Equal((EtapeAssistant.Action, "Étape 2 sur 3"), (x.Etape, x.Progression));
        x.ChoisirAction(Assistant.Actions[1]);
        x.Avancer();
        Assert.False(x.Ecoute);
        Assert.False(x.Recevoir(new(Pave, A, true)));
        Assert.Equal("", x.Touche);
        Assert.False(x.Cliquer("F5")); // le premier clic choisit
        Assert.Equal("F5", x.Touche);
        Assert.True(x.Cliquer("F5"));
        x.Constater(null);
        Assert.True(x.Essayee);
        x.Finir(false, false);
        Assert.Contains("second clavier", x.Consigne);
        Assert.Equal("", x.NoteEssai);
    }

    [Fact]
    public void La_forme_ne_se_demande_que_si_elle_est_inconnue()
    {
        var x = Neuf();
        Appui(x, Pave, A);
        Appui(x, Ecrire, A);
        x.Avancer();
        Assert.Equal(EtapeAssistant.Forme, x.Etape);
        Assert.False(x.PeutAvancer); // rien n'est supposé
        x.ChoisirForme(true);
        Assert.Equal(PlanClavier.Complet.Id, x.PlanId);
        x.ChoisirLettres("US");
        Assert.Equal(PlanClavier.CompletAnsi.Id, x.PlanId);
        x.ChoisirForme(false);
        Assert.Equal(PlanClavier.CompactAnsi.Id, x.PlanId);
        x.ChoisirLettres("DE");
        Assert.Equal(PlanClavier.Compact.Id, x.PlanId);
        x.ChoisirLettres("??");
        Assert.Equal("DE", x.Lettres);

        x = Neuf(new("RPI Wired Keyboard 2", PlanClavier.Compact, "FR"));
        Appui(x, Pave, A);
        Appui(x, Ecrire, A);
        x.Avancer();
        Assert.Equal((EtapeAssistant.Action, "Étape 2 sur 3"), (x.Etape, x.Progression));
    }

    [Fact]
    public void Rouvert_il_garde_le_clavier_en_service_d_un_clic()
    {
        var x = Neuf(actuel: (Pave, new("Pavé", PlanClavier.Complet, "FR")));
        x.GarderActuel();
        Assert.Equal((EtapeAssistant.Action, Pave, true), (x.Etape, x.Interface, x.Garde));
        x.Reculer();
        Assert.Equal((EtapeAssistant.Clavier, "", false), (x.Etape, x.Interface, x.Garde));
        x = Neuf();
        x.GarderActuel();
        Assert.Equal(EtapeAssistant.Clavier, x.Etape);
    }

    // ---------- La touche ----------

    [Fact]
    public void Le_premier_appui_choisit_le_second_agit()
    {
        var x = JusquALaTouche();
        Assert.False(Appui(x, Pave, A));
        Assert.Equal("L1", x.Touche);
        Assert.Contains("«\u00A0A\u00A0»", x.Consigne);
        Assert.True(x.Recevoir(new(Pave, A, true)));
        Assert.False(x.Recevoir(new(Pave, A, true))); // tenue : Windows la répète, l'action ne part qu'une fois
        x.Recevoir(new(Pave, A, false));
        Assert.False(x.Essayee); // pas avant que l'action ait vraiment marché
        x.Constater("Ouvrir calc : introuvable");
        Assert.False(x.Essayee);
        Assert.Contains("introuvable", x.Avis);
        x.Constater(null);
        Assert.True(x.Essayee);
        Assert.Equal("", x.Avis);
        Assert.False(x.Cliquer("L1")); // un clic ne prouve pas que le vrai clavier répond
        Assert.False(Appui(x, Pave, Z)); // une autre touche : on change d'avis
        Assert.Equal(("L2", false), (x.Touche, x.Essayee));
        Assert.Equal(["L1", "L2"], x.Vues.Order());
    }

    [Fact]
    public void Les_mauvaises_touches_sont_refusees_avec_la_raison()
    {
        var x = JusquALaTouche(new("Pavé", PlanClavier.Complet, "FR") { Touches = new Dictionary<string, Affectation> { ["L2"] = new() { Nom = "À moi" } } });
        Appui(x, Pave, Z);
        Assert.Contains("a déjà une action", x.Avis);
        Appui(x, Pave, 0xE3); // touche Windows
        Assert.Contains("sert à Windows", x.Avis);
        Appui(x, Pave, 0xE1);
        Assert.Contains("sert à Windows", x.Avis);
        Appui(x, Ecrire, A);
        Assert.Contains("gardez pour écrire", x.Avis);
        Appui(x, Pave, 0x68); // F13, absente du dessin
        Assert.Contains("pas sur le dessin", x.Avis);
        Assert.Equal("", x.Touche);
        Assert.False(x.PeutAvancer);
        x.Debrancher(Ecrire);
        Assert.Contains("pas sur le dessin", x.Avis);
        x.Debrancher(Pave);
        Assert.Contains("débranché", x.Avis);
        Appui(x, Pave, A);
        Assert.Equal(("L1", ""), (x.Touche, x.Avis));

        x = JusquALaTouche(new("Pavé", PlanClavier.Complet, "FR") { Reserve = true });
        Appui(x, Pave, 0xE3); // réservé : Windows ne la voit plus
        Assert.Equal("Framboise", x.Touche);
    }

    [Fact]
    public void Revenir_en_arriere_oublie_la_touche()
    {
        var x = JusquALaTouche();
        Appui(x, Pave, A);
        x.Reculer();
        Assert.Equal((EtapeAssistant.Action, ""), (x.Etape, x.Touche));
        x.Reculer();
        Assert.Equal((EtapeAssistant.Forme, true), (x.Etape, x.Grand));
        x.Reculer();
        Assert.Equal((EtapeAssistant.Clavier, ""), (x.Etape, x.Interface));
    }

    // ---------- Enregistrer, ou rien ----------

    private static void Brancher(Atelier a, bool reserve = false) => a.LireClavier = id => id == "" ? null : new(id, true, reserve ? "WinUSB" : "HidUsb", "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}");

    private static Assistant Pour(Atelier a, Func<string, ClavierVu>? decrire = null) => new(_ => null, (p, q) => p == q, decrire ?? (_ => Inconnu), new("", a.Plan, "FR") { Touches = a.ProfilActif.Touches });

    private static void Parcourir(Assistant x, byte usage = A)
    {
        Appui(x, Pave, A);
        Appui(x, Ecrire, A);
        x.Avancer();
        if (x.Etape == EtapeAssistant.Forme) { x.ChoisirForme(true); x.Avancer(); }
        x.ChoisirAction(Assistant.Actions[0]);
        x.Avancer();
        Appui(x, Pave, usage);
    }

    [Fact]
    public void Tout_s_enregistre_d_un_coup_a_la_fin() => TestsAtelier.SurFilWpf((a, d) =>
    {
        Brancher(a);
        var x = Pour(a);
        a.Adopter(x); // trop tôt : rien
        var avant = Stockage.Serialiser(a.Reglages);
        Parcourir(x);
        Assert.Equal(avant, Stockage.Serialiser(a.Reglages)); // rien n'a bougé avant « Garder cette touche »
        Assert.False(File.Exists(Path.Combine(d, "reglages.json")));

        a.Adopter(x);
        Assert.Equal(EtapeAssistant.Fin, x.Etape);
        Assert.True(x.AVerifier && x.ModeEssai);
        Assert.NotEqual("", x.NoteEssai);
        Assert.Equal((Pave, Ecrire, "ISO105", "FR", true), (a.Reglages.Clavier, a.Reglages.ClavierPrincipal, a.Fiche.Plan, a.Fiche.Legendes, a.Reglages.ModeEssai));
        Assert.Equal(CommandeMedia.Muet, Assert.IsType<EtapeMedia>(Assert.Single(a.ProfilActif.Touches["L1"].Etapes)).Commande);
        Assert.True(a.Touches.First(t => t.Id == "L1").Garnie);
        Assert.Null(a.Selection);
        // La vérification reste due, mais la touche essayée est déjà vue.
        Assert.True(a.VerificationRequise);
        Assert.Equal(["L1"], a.Fiche.Releve!.Vues);
        a.CommencerVerification(refaire: false);
        Assert.Equal(1, a.Verification!.Vues);
        a.PasserLeReste();
        a.FinirVerification();
        Assert.False(a.VerificationRequise);
        Assert.False(a.AssistantAOuvrir);
    });

    [Fact]
    public void La_touche_preparee_a_l_ecran_suit_le_premier_vrai_clavier() => TestsAtelier.SurFilWpf((a, _) =>
    {
        var x = Pour(a);
        x.ExpliquerSeul();
        x.ContinuerSansClavier();
        x.ChoisirAction(Assistant.Actions[1]);
        x.Avancer();
        x.Cliquer("L2");
        a.Adopter(x);
        Assert.Equal((EtapeAssistant.Fin, false, false), (x.Etape, x.AVerifier, x.ModeEssai));
        Assert.Empty(a.Claviers);
        Assert.False(a.Reglages.ModeEssai);
        Assert.True(a.ProfilActif.Touches.ContainsKey("L2"));

        Brancher(a);
        x = Pour(a, _ => Inconnu with { Touches = a.ProfilActif.Touches });
        Parcourir(x, Z);
        Assert.Contains("a déjà une action", x.Avis);
        Appui(x, Pave, A);
        a.Adopter(x);
        Assert.Equal(["L1", "L2"], a.ProfilActif.Touches.Keys.Order());
        Assert.Single(a.Claviers);
    });

    [Fact]
    public void Un_clavier_deja_regle_garde_son_plan_sa_verification_et_ses_touches() => TestsAtelier.SurFilWpf((a, _) =>
    {
        Brancher(a, reserve: true);
        a.ChoisirClavier(Pave, Ecrire, "Pavé");
        a.ChoisirPlan(PlanClavier.Complet.Id);
        a.Fiche.Legendes = "UK";
        a.Fiche.Releve = new() { Terminee = true, Vues = ["L2"] };
        a.ProfilActif.Touches["L2"] = new() { Nom = "À moi" };
        var x = a.NouvelAssistant();
        x.GarderActuel();
        Assert.Equal(EtapeAssistant.Action, x.Etape);
        x.ChoisirAction(Assistant.Actions[0]);
        x.Avancer();
        x.Cliquer("L2");
        Assert.Contains("a déjà une action", x.Avis);
        x.Cliquer("L1");
        Assert.Contains("«\u00A0Q\u00A0»", x.Consigne); // ses lettres à lui
        a.Adopter(x);
        Assert.Equal((Ecrire, "ISO105", "UK", true), (a.Reglages.ClavierPrincipal, a.Fiche.Plan, a.Fiche.Legendes, a.Fiche.Releve!.Terminee));
        Assert.Equal("À moi", a.ProfilActif.Touches["L2"].Nom);
        Assert.False(a.Reglages.ModeEssai); // réservé : le mode essai n'a rien à y faire
        Assert.False(x.ModeEssai);
    });

    [Fact]
    public void Fermer_en_route_ne_laisse_que_le_souvenir_de_l_avoir_vu() => TestsAtelier.SurFilWpf((a, d) =>
    {
        Assert.True(a.AssistantAOuvrir);
        Brancher(a);
        var avant = Stockage.Serialiser(a.Reglages);
        Parcourir(Pour(a));
        a.RetenirAssistantVu();
        Assert.False(a.AssistantAOuvrir);
        Assert.Equal(avant.Replace("\"assistantVu\": false", "\"assistantVu\": true"), Stockage.Serialiser(a.Reglages));
        a.EnregistrerMaintenant();
        Assert.True(new Stockage(d).Lire().AssistantVu);
    });

    [Fact]
    public void Des_reglages_illisibles_ne_sont_pas_un_premier_lancement() => TestsAtelier.SurFilWpf((_, d) =>
    {
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "reglages.json"), "{abîmé");
        using var a = new Atelier(d, materiel: false);
        Assert.False(a.AssistantAOuvrir);
    });
}
