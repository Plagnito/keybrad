using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

/// <summary>Toujours sur une copie fabriquée : aucun essai n'écrit dans les dossiers du jeu.</summary>
[Collection("ets2")]
public sealed class TestsEts2 : IDisposable
{
    private const string Exemple = """
        SiiNunit
        {
        input_config : _nameless.1 {
         config_lines: 12
         config_lines[0]: "device keyboard `di8.keyboard`"
         config_lines[1]: "mix horn `keyboard.h?0 | semantical.horn?0`"
         config_lines[2]: "mix navmap `keyboard.m?0 | semantical.navmap?0`"
         config_lines[3]: "mix light `keyboard.l?0 | semantical.light?0`"
         config_lines[4]: "mix rblinker `semantical.rblinker?0`"
         config_lines[5]: "mix engine `modifier(ctrl_only, keyboard.e?0) | modifier(no_modifier, keyboard.f3?0)`"
         config_lines[6]: "mix wipers `modifier(ctr_shf, keyboard.p?0) || joy.b1?0`"
         config_lines[7]: "mix lookleft `keyboard.numslash?0 | semantical.lookleft?0`"
         config_lines[8]: "mix beacon `mouse.b1?0 & keyboard.o?0`"
         config_lines[9]: "mix radio `keyboard.x64?0`"
         config_lines[10]: "mix airhorn `modifier(cstm_mod_1, keyboard.n?0)`"
         config_lines[11]: "mix activate `keyboard.inconnue?0`"
        }
        }
        """;

    private readonly string _d = Path.Combine(Path.GetTempPath(), "keybrad-ets2-" + Guid.NewGuid().ToString("N"));
    private readonly string _avant = LecteurScs.Documents;
    private readonly Logiciel _x = Depot("euro-truck-au-volant");

    public TestsEts2()
    {
        LecteurScs.Documents = _d;
        Logiciels.Charger(Path.Combine(_d, "logiciels"));
        Logiciels.Installer(_x);
    }

    /// <summary>Preset du dépôt, tel que le site le donne.</summary>
    internal static Preset PresetDuDepot(string id)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(d.FullName, "presets"))) d = d.Parent!;
        return Presets.Lire(Path.Combine(d.FullName, "presets", id + Presets.Extension));
    }
    internal static Logiciel Depot(string id) => PresetDuDepot(id).Logiciels!.Single();
    public void Dispose()
    {
        LecteurScs.Documents = _avant;
        _x.Reglages(true);
        Logiciels.Charger("");
        if (Directory.Exists(_d)) Directory.Delete(_d, true);
    }

    private string Ecrire(string dossier, string texte, DateTime quand)
    {
        var f = Path.Combine(_d, "Euro Truck Simulator 2", dossier, "controls.sii");
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, texte);
        File.SetLastWriteTimeUtc(f, quand);
        return f;
    }

    private static ushort Position(int code) => (ushort)MapVirtualKey((uint)code, 3);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint sens);

    [Fact]
    public void Le_fichier_du_jeu_est_compris()
    {
        var t = LecteurScs.Analyser(Exemple);
        Assert.Equal(new ToucheJeu(0, Position(0x23)), t["horn"]);
        Assert.Equal(new ToucheJeu(0, Position(0x32)), t["navmap"]); // la touche à droite du N, quelle que soit sa lettre ici
        Assert.Null(t["rblinker"]);
        Assert.Equal(new ToucheJeu(0, 0x72), t["engine"]); // sans modificateur de préférence
        Assert.Equal(new ToucheJeu(Modificateurs.Ctrl | Modificateurs.Maj, Position(0x19)), t["wipers"]);
        Assert.Equal(new ToucheJeu(0, 0x6F), t["lookleft"]);
        Assert.Null(t["beacon"]); // combinaison avec la souris
        Assert.Equal(new ToucheJeu(0, 0x7C), t["radio"]); // F13, que le jeu ne sait écrire que par son code
        Assert.Null(t["airhorn"]);
        Assert.Null(t["activate"]);
        Assert.Empty(LecteurScs.Analyser("autre chose"));
    }

    [Fact]
    public void Profil_recent_relu_quand_il_change_et_vieille_copie_ignoree()
    {
        Assert.Null(_x.Reglages(true));
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Ecrire(@"steam_profiles\416E6369656E", Exemple, t0);
        var f = Ecrire(@"steam_profiles\506C61676E69746F", Exemple, t0.AddDays(1));
        Ecrire(@"steam_profiles(1.62.4.2s).bak\506C61676E69746F", "SiiNunit", t0.AddDays(9));
        var a = _x.Reglages(true)!;
        Assert.Equal((f, "Plagnito"), (a.Chemin, a.Profil));
        Assert.Same(a, _x.Reglages(true)); // inchangé : pas relu
        var e = new EtapeJeu { Commande = "rblinker", ApprendreVk = 0x80 };
        Assert.Equal(new ToucheJeu(0, 0x80), _x.Resoudre(e)); // celle que le jeu doit apprendre

        Ecrire(@"steam_profiles\506C61676E69746F", Exemple.Replace("`semantical.rblinker?0`", "`keyboard.f9?0 | semantical.rblinker?0`"), t0.AddDays(2));
        _x.Reglages(true);
        Assert.Equal(new ToucheJeu(0, 0x78), _x.Resoudre(e));

        File.WriteAllText(f, ""); // le jeu est en train d'écrire
        _x.Reglages(true);
        Assert.Equal(new ToucheJeu(0, 0x78), _x.Resoudre(e));
    }

    [Fact]
    public void Le_profil_pret_tient_sur_le_clavier_et_n_emploie_que_des_commandes_connues()
    {
        Assert.Equal(_x.Commandes.Count, _x.Commandes.Select(c => c.Nom).Distinct().Count());
        foreach (var (touche, a) in PresetDuDepot("euro-truck-au-volant").Touches)
        {
            Assert.All(PlanClavier.Tous, p => Assert.False(p.Touche(touche)!.Muette));
            Assert.NotNull(_x.Trouver(((EtapeJeu)a.Etapes[0]).Commande));
        }
    }

    [Fact]
    public void Chaque_commande_a_apprendre_recoit_sa_touche_et_jamais_une_du_jeu()
    {
        Ecrire(@"profiles\41", Exemple, DateTime.UtcNow); // F13 y est déjà prise par la radio
        _x.Reglages(true);
        var l = _x.Commandes.Select(c => new EtapeJeu { Commande = c.Id }).Take(30).ToList();
        for (var i = 0; i < l.Count; i++) _x.ChoisirApprentissage(l[i], l.Take(i), false);
        var t = l.Select(e => new ToucheJeu(e.ApprendreMods, e.ApprendreVk)).ToList();
        Assert.Equal(t.Count, t.Distinct().Count());
        Assert.DoesNotContain(new ToucheJeu(0, 0x7C), t);
        Assert.Equal(new ToucheJeu(0, 0x7D), t[0]);
        _x.ChoisirApprentissage(l[0], l, true);
        Assert.Equal(Modificateurs.Ctrl | Modificateurs.Alt, l[0].ApprendreMods);
    }

    [Fact]
    public async Task Klaxon_tenu_dans_le_jeu_lache_au_changement_de_profil_et_muet_ailleurs()
    {
        Ecrire(@"profiles\41", Exemple, DateTime.UtcNow);
        _x.Reglages(true);
        var sortie = new FausseSortie();
        var devant = true;
        using var m = new Moteur(new TouchesTenues(sortie), new FauxMixeur(), new FauxLanceur()) { DureeAppuiMs = 10, JeuDevant = _ => devant };
        var traces = new List<Trace>();
        m.Trace += t => { lock (traces) traces.Add(t); };
        async Task Fin(int n) { for (var i = 0; i < 200; i++) { lock (traces) if (traces.Count >= n) return; await Task.Delay(10); } Assert.Fail("rien"); }

        var a = new Affectation { Etapes = [new EtapeJeu { Commande = "horn" }, new EtapeRaccourci { Vk = 0x7D }] };
        m.Enfoncer("Espace", a, "Espace");
        await Task.Delay(100);
        Assert.Equal([Position(0x23)], sortie.EncoreBas());
        m.LacherMaintiens(); // la vraie touche est toujours enfoncée
        await Fin(2);
        Assert.Empty(sortie.EncoreBas());
        Assert.Contains(((ushort)0x7D, true), sortie.Copie()); // la suite va à son terme
        Assert.False(m.Enfoncer("Espace", a, "Espace")); // la répétition ne reprend pas le klaxon
        m.Relacher("Espace");

        devant = false;
        var n = sortie.Copie().Length;
        m.Enfoncer("Espace", new Affectation { Etapes = [new EtapeJeu { Commande = "horn" }] }, "Espace");
        await Fin(3);
        Assert.Equal(n, sortie.Copie().Length);
        Assert.True(traces[^1].Erreur);
    }
}

/// <summary>Le vrai fichier de ce PC, en lecture : la version installée du jeu est-elle bien comprise ?</summary>
[Collection("ets2")]
public sealed class TestsEts2Reel
{
    private readonly Logiciel _x = TestsEts2.Depot("euro-truck-au-volant");

    [FaitReel]
    public void Le_vrai_fichier_est_lu_sans_etre_touche()
    {
        if (_x.Reglages(true) is not { } f) return;
        var avant = (File.GetLastWriteTimeUtc(f.Chemin), new FileInfo(f.Chemin).Length);
        Assert.All(_x.Commandes, c => Assert.True(f.Touches.ContainsKey(c.Id), c.Id));
        Assert.True(_x.Commandes.Count(c => f.Touches[c.Id] is not null) > 30);
        Assert.Equal(avant, (File.GetLastWriteTimeUtc(f.Chemin), new FileInfo(f.Chemin).Length));
    }
}
