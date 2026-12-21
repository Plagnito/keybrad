using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;
using KeyBrad.Core;

namespace KeyBrad.Tests;

public class TestsPlanche
{
    private static short[] Plat(int images, short valeur) => [.. Enumerable.Repeat(valeur, images * 2)];

    [Fact]
    public void La_voix_et_les_sons_s_additionnent()
    {
        var m = new Melangeur();
        m.Jouer("a", Plat(10, 1000), 1, ModeSon.Recommencer);
        var sortie = new short[8];
        m.Remplir(sortie, Plat(2, 300)); // micro plus court : le reste est du silence
        Assert.Equal([1300, 1300, 1300, 1300, 1000, 1000, 1000, 1000], sortie);
        m.MicroCoupe = true;
        m.Remplir(sortie, Plat(4, 300));
        Assert.All(sortie, x => Assert.Equal(1000, x));
    }

    [Fact]
    public void Un_son_fini_s_en_va_et_le_mélange_ne_déborde_pas()
    {
        var m = new Melangeur();
        m.Jouer("a", Plat(2, 30000), 1, ModeSon.Superposer);
        m.Jouer("a", Plat(2, 30000), 1, ModeSon.Superposer);
        var sortie = new short[8];
        m.Remplir(sortie, []);
        Assert.Equal(short.MaxValue, sortie[0]);
        Assert.Equal(0, sortie[4]);
        Assert.Equal(0, m.EnCours);
    }

    [Fact]
    public void Les_modes_se_comportent_comme_dans_le_casque()
    {
        var m = new Melangeur();
        m.Jouer("a", Plat(100, 1), 1, ModeSon.Recommencer);
        m.Jouer("a", Plat(100, 1), 1, ModeSon.Recommencer);
        Assert.Equal(1, m.EnCours);
        m.Jouer("b", Plat(100, 1), 1, ModeSon.MarcheArret);
        Assert.Equal(2, m.EnCours);
        m.Jouer("b", Plat(100, 1), 1, ModeSon.MarcheArret);
        Assert.Equal(1, m.EnCours);
        m.Jouer("a", Plat(100, 1), 1, ModeSon.Superposer);
        Assert.Equal(2, m.EnCours);
        m.ToutArreter();
        Assert.Equal(0, m.EnCours);
    }

    [Fact]
    public void Un_son_mono_en_24_kHz_passe_en_48_kHz_stéréo()
    {
        var s = Melangeur.VersTable(new SonDecode([0, 100, 200], 1, 24000));
        Assert.Equal(12, s.Length);
        Assert.Equal([0, 0, 50, 50, 100, 100, 150, 150, 200, 200, 200, 200], s);
        var deja = new short[] { 1, 2, 3, 4 };
        Assert.Same(deja, Melangeur.VersTable(new SonDecode(deja, 2, 48000)));
        Assert.Empty(Melangeur.VersTable(new SonDecode([], 2, 44100)));
    }

    [Fact]
    public void La_voix_garde_une_réserve_et_ne_rend_que_des_blocs_entiers()
    {
        var a = new Anneau(256);
        var d = new short[4];
        a.Ecrire([1, 2, 3, 4, 5, 6, 7, 8]);
        Assert.Equal(0, a.Lire(d, 8, 100)); // réserve pas encore faite : silence
        a.Ecrire([9, 10, 11, 12]);
        Assert.Equal(4, a.Lire(d, 8, 100));
        Assert.Equal([1, 2, 3, 4], d);
        Assert.Equal(4, a.Lire(d, 8, 100)); // amorcée : on puise dans la réserve sans attendre
        Assert.Equal(4, a.Lire(d, 8, 100));
        Assert.Equal([9, 10, 11, 12], d);
        a.Ecrire([13, 14]);
        Assert.Equal(0, a.Lire(d, 8, 100)); // un demi-bloc ne sort pas : un seul trou, puis la réserve se refait
        a.Ecrire([15, 16, 17, 18, 19, 20, 21, 22, 23, 24]);
        Assert.Equal(4, a.Lire(d, 8, 100));
        Assert.Equal([13, 14, 15, 16], d);
    }

    [Fact]
    public void La_voix_ne_prend_pas_de_retard_et_garde_ses_canaux()
    {
        var a = new Anneau(256);
        var d = new short[4];
        a.Ecrire([.. Enumerable.Range(0, 40).Select(i => (short)i)]);
        Assert.Equal(4, a.Lire(d, 8, 20)); // 40 en attente pour 20 permis : on saute, en gardant la réserve
        Assert.Equal([28, 29, 30, 31], d);
        Assert.Equal(8, a.Disponibles);
    }

    [Fact]
    public void Réparer_une_soundboard_abîmée()
    {
        var p = new ReglagePlanche { VolumeMicro = 400, VolumeSons = -3, Micro = null!, Cable = null! };
        p.Sons.Add(new SonPlanche { Id = "a", Fichier = "a.mp3", Touche = "F5" });
        p.Sons.Add(new SonPlanche { Id = "a", Fichier = "b.mp3", Touche = "F5" });
        p.Sons.Add(new SonPlanche { Fichier = "" });
        p.Reparer();
        Assert.Equal(2, p.Sons.Count);
        Assert.Equal(["F5", ""], p.Sons.Select(s => s.Touche));
        Assert.NotEqual(p.Sons[0].Id, p.Sons[1].Id);
        Assert.Equal((100, 0, "", ""), (p.VolumeMicro, p.VolumeSons, p.Micro, p.Cable));
    }

    [Fact]
    public void La_soundboard_est_gardée_avec_les_réglages()
    {
        var dossier = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var s = new Stockage(dossier);
            var r = Reglages.Initiaux();
            r.Planche.Sons.Add(new SonPlanche { Nom = "Applaudir", Fichier = @"C:\x\applaudir.mp3", Touche = "F1", Volume = 55 });
            (r.Planche.Ouverte, r.Planche.MicroCoupe, r.Planche.Ecouter) = (true, true, false);
            s.Ecrire(r);
            var lu = new Stockage(dossier).Lire();
            var son = Assert.Single(lu.Planche.Sons);
            Assert.Equal(("Applaudir", "F1", 55), (son.Nom, son.Touche, son.Volume));
            Assert.True(lu.Planche.Ouverte && lu.Planche.MicroCoupe && !lu.Planche.Ecouter);
            Assert.DoesNotContain("\"legende\"", File.ReadAllText(s.Fichier), StringComparison.OrdinalIgnoreCase);
        }
        finally { Directory.Delete(dossier, true); }
    }

    [Fact]
    public void Un_ancien_fichier_de_réglages_a_une_soundboard_vide()
    {
        var r = JsonSerializer.Deserialize<Reglages>("""{"version":3,"planche":null}""", new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Reparer();
        Assert.Empty(r.Planche.Sons);
        Assert.True(r.Planche.Ecouter);
    }

    [Fact]
    public void VB_CABLE_est_reconnu_à_son_nom_coupé()
    {
        Assert.Equal("CABLE Input (VB-Audio Virtual C", TableMicro.TrouverCable(["Haut-parleurs (Realtek(R) Audio)", "CABLE Input (VB-Audio Virtual C"]));
        Assert.Equal("Entrée (VB-Audio Input)", TableMicro.TrouverCable(["Entrée (VB-Audio Input)"]));
        Assert.Null(TableMicro.TrouverCable(["Haut-parleurs", "Casque (USB)"]));
    }

    [Fact]
    public void Seul_VB_Audio_peut_installer_son_câble()
    {
        Assert.True(VbCable.EstVbAudio("Vincent Burel"));
        Assert.True(VbCable.EstVbAudio("VB-Audio Software"));
        Assert.False(VbCable.EstVbAudio("Microsoft Corporation"));
        Assert.Equal("https", VbCable.Telechargement.Scheme);
        Assert.Equal("download.vb-audio.com", VbCable.Telechargement.Host);
    }

    [Fact]
    public void La_signature_d_un_programme_est_lue_par_Windows()
    {
        var signe = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "coreclr.dll");
        Assert.False(string.IsNullOrEmpty(VbCable.Signataire(signe)));
        var faux = Path.GetTempFileName();
        try
        {
            File.Copy(signe, faux, true);
            using (var f = File.OpenWrite(faux)) { f.Seek(4096, SeekOrigin.Begin); f.WriteByte(0x42); }
            Assert.Null(VbCable.Signataire(faux)); // modifié après signature
            File.WriteAllText(faux, "rien");
            Assert.Null(VbCable.Signataire(faux));
        }
        finally { File.Delete(faux); }
    }

    [Fact]
    public void Seuls_les_sons_lisibles_de_Voicemod_sont_proposés()
    {
        var d = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(d, "a.ogg"), [.. "OggS"u8, 0, 2, 0]);
            File.WriteAllBytes(Path.Combine(d, "b.ogg"), [.. "}TP5"u8, 9, 9, 9]); // protégé par Voicemod
            File.WriteAllBytes(Path.Combine(d, "c.mp3"), [.. "ID3"u8, 4, 0]);
            File.WriteAllBytes(Path.Combine(d, "d.dat"), [.. "OggS"u8, 0]);
            File.WriteAllBytes(Path.Combine(d, "e.ogg"), [1]);
            var (lisibles, proteges) = Voicemod.Lister(d);
            Assert.Equal(["a.ogg", "c.mp3"], lisibles.Select(x => Path.GetFileName(x.Fichier)).Order());
            Assert.Equal(1, proteges);
            Assert.Empty(Voicemod.Lister(Path.Combine(d, "absent")).Lisibles);
        }
        finally { Directory.Delete(d, true); }
    }

    /// <summary>Sur un PC où Voicemod a joué des sons : Windows sait-il les lire ? Rien à vérifier ailleurs.</summary>
    [Fact]
    public void Les_sons_de_Voicemod_de_ce_PC_se_lisent()
    {
        // Deux de chaque sorte : Voicemod mélange Vorbis et Opus.
        foreach (var g in Voicemod.Lister().Lisibles.GroupBy(s => Ogg.Format(s.Fichier)))
            foreach (var s in g.Take(2))
                Assert.True(Decodeur.Lire(s.Fichier).Duree > TimeSpan.FromMilliseconds(50), s.Fichier);
    }

    [Fact]
    public async Task Les_commandes_de_la_soundboard_restent_dans_KeyBrad()
    {
        var x = Extensions.Trouver("soundboard")!;
        Assert.True(x.Locale);
        Assert.Equal(["jouer", "mode", "silence", "micro"], x.Commandes.Select(c => c.Id));
        Assert.Equal("Son", x.Trouver("jouer")!.Choix);
        var autres = new List<string>();
        var pont = new PontAvecLocales(new Relais(autres), "soundboard", (c, v) => Task.FromResult("ici " + c));
        Assert.Equal("ici micro", await pont.Executer("soundboard", "micro", ""));
        Assert.Equal("là-bas", await pont.Executer("obs", "scene", "Jeu"));
        Assert.Equal(["obs scene Jeu"], autres);
    }

    [Fact]
    public void Une_touche_de_profil_trouve_son_son_par_son_nom()
    {
        var p = new ReglagePlanche { Sons = { new SonPlanche { Nom = "Pouet", Fichier = "a.mp3" }, new SonPlanche { Nom = "pouet ", Fichier = "b.mp3" }, new SonPlanche { Nom = "Tambour", Fichier = "c.mp3" } } };
        Assert.Equal("a.mp3", p.Trouver(" POUET")!.Fichier);
        Assert.Null(p.Trouver("Klaxon"));
        Assert.Null(p.Trouver(""));
        Assert.Equal(["Pouet", "Tambour"], p.Noms());
        Assert.True(SonsDesProfils.Joue(new EtapeExtension { Extension = "soundboard", Commande = "jouer" }));
        Assert.False(SonsDesProfils.Joue(new EtapeExtension { Extension = "soundboard", Commande = "mode" }));
    }

    [Fact]
    public void Un_son_renommé_garde_ses_touches()
    {
        var r = Reglages.Initiaux();
        var son = new SonPlanche { Nom = "Klaxon", Fichier = "k.mp3" };
        r.Planche.Sons.Add(son);
        var nommee = new Affectation { Nom = "Klaxon", Etapes = { new EtapeExtension { Extension = "soundboard", Commande = "jouer", Valeur = "klaxon" } } };
        var etiquetee = new Affectation { Nom = "Route", Etapes = { new EtapeExtension { Extension = "soundboard", Commande = "jouer", Valeur = "Klaxon" } } };
        var autre = new Affectation { Nom = "Klaxon", Etapes = { new EtapeExtension { Extension = "obs", Commande = "scene", Valeur = "Klaxon" } } };
        r.Profils[0].Touches["A"] = nommee;
        r.Profils[0].Touches["B"] = etiquetee;
        r.Profils[0].Touches["C"] = autre;

        son.Nom = "Corne";
        Assert.Equal(2, SonsDesProfils.Renommer(r, "Klaxon", "Corne"));
        Assert.Equal("Corne", ((EtapeExtension)nommee.Etapes[0]).Valeur);
        Assert.Equal("Corne", nommee.Nom);
        Assert.Equal("Corne", ((EtapeExtension)etiquetee.Etapes[0]).Valeur);
        Assert.Equal("Route", etiquetee.Nom);
        Assert.Equal("Klaxon", ((EtapeExtension)autre.Etapes[0]).Valeur);

        // Un autre son porte encore l'ancien nom : les touches le jouent toujours, rien ne bouge.
        r.Planche.Sons.Add(new SonPlanche { Nom = "Corne", Fichier = "c2.mp3" });
        son.Nom = "Trompe";
        Assert.Equal(0, SonsDesProfils.Renommer(r, "Corne", "Trompe"));
        Assert.Equal("Corne", nommee.Nom);
    }

    private sealed class Relais(List<string> vus) : IPont
    {
        public Task<string> Executer(string extension, string commande, string valeur) { vus.Add($"{extension} {commande} {valeur}"); return Task.FromResult("là-bas"); }
    }

    /// <summary>De vrais blocs passent par une sortie audio de ce PC. Du silence : rien ne s'entend. Sans sortie (CI), rien à vérifier.</summary>
    [Fact]
    public void Une_vraie_sortie_reçoit_les_blocs()
    {
        if (TableMicro.Sorties().FirstOrDefault(s => !s.StartsWith("CABLE")) is not { } sortie) return;
        using var t = new TableMicro(null, sortie);
        for (var i = 0; i < 100 && Interlocked.Read(ref t.Blocs) < 10; i++) Thread.Sleep(10);
        Assert.True(Interlocked.Read(ref t.Blocs) >= 10, $"{t.Blocs} blocs en une seconde");
        Assert.Null(t.Panne);
    }

    /// <summary>Le vrai micro de Windows, voix coupée : rien ne s'entend ni ne se garde. Seulement avec KEYBRAD_MICRO.</summary>
    [Fact]
    public void Le_vrai_micro_arrive_dans_la_table()
    {
        // KEYBRAD_MICRO=1 : le micro de Windows ; sinon, le nom du micro.
        if (Environment.GetEnvironmentVariable("KEYBRAD_MICRO") is not { Length: > 0 } micro || TableMicro.Sorties().FirstOrDefault(s => !s.StartsWith("CABLE")) is not { } sortie) return;
        using var t = new TableMicro(micro == "1" ? "" : micro, sortie);
        t.Melangeur.MicroCoupe = true;
        for (var i = 0; i < 200 && Interlocked.Read(ref t.Recus) < 192000; i++) Thread.Sleep(10);
        Assert.True(Interlocked.Read(ref t.Pertes) <= 1, $"{t.Pertes} paquets incomplets"); // Windows marque toujours le premier
        Assert.True(Interlocked.Read(ref t.Recus) >= 192000, $"{t.Recus} échantillons en deux secondes");
        Assert.Null(t.Panne);
    }

    /// <summary>
    /// Un micro et un câble aux horloges différentes (0,3 % d'écart, blocs en retard jusqu'à 8 ms) pendant une minute simulée :
    /// la voix ne doit presque jamais manquer, et son retard rester court.
    /// </summary>
    [Fact]
    public void Deux_horloges_qui_dérivent_ne_font_pas_une_voix_de_robot()
    {
        const int bloc = 960;
        var a = new Anneau(bloc * 100);
        var hasard = new Random(7);
        var arrivees = Enumerable.Range(0, 6000).Select(k => k * 10.03 + hasard.NextDouble() * 8).ToList();
        var d = new short[bloc];
        var (trous, sortis, retardMax, i) = (0, 0, 0, 0);
        short suivant = 0;
        for (var t = 0.0; t < 60_000; t += 10)
        {
            for (; i < arrivees.Count && arrivees[i] <= t; i++)
            {
                var b = new short[bloc];
                for (var k = 0; k < bloc; k++) b[k] = (short)(i * bloc + k);
                a.Ecrire(b);
            }
            if (a.Lire(d, bloc * 3, bloc * 12) == 0) { if (sortis > 0) trous++; continue; }
            // Les échantillons sortent dans l'ordre, sans répétition.
            if (sortis > 0) Assert.True((short)(d[0] - suivant) >= 0, $"retour en arrière à {t} ms");
            suivant = (short)(d[^1] + 1);
            sortis++;
            retardMax = Math.Max(retardMax, a.Disponibles);
        }
        Assert.True(trous <= 25, $"{trous} trous en une minute");
        Assert.True(retardMax <= bloc * 12, $"retard de {retardMax / 96} ms");
    }

    /// <summary>
    /// Avec VB-CABLE installé : un son pur part dans « CABLE Input » et revient par « CABLE Output ». Aucun trou, aucun morceau
    /// interverti. Rien ne s'entend : le second mélangeur coupe ce qu'il reçoit. Sans VB-CABLE (CI), rien à vérifier.
    /// </summary>
    [Fact]
    public void Un_son_pur_traverse_VB_CABLE_sans_trou()
    {
        var sorties = TableMicro.Sorties();
        if (TableMicro.TrouverCable(sorties) is not { } cable || TableMicro.Micros().FirstOrDefault(m => m.StartsWith("CABLE Output")) is not { } retour
            || sorties.FirstOrDefault(s => s != cable && !s.StartsWith("CABLE")) is not { } ailleurs) return;
        var son = new short[Melangeur.Frequence * 2 * 3];
        for (var k = 0; k < son.Length / 2; k++) son[2 * k] = son[2 * k + 1] = (short)(8000 * Math.Sin(2 * Math.PI * 440 * k / Melangeur.Frequence));
        var recu = new List<short>();
        // KEYBRAD_CHARGE=1 : tous les cœurs occupés, comme pendant un jeu.
        using var charge = new CancellationTokenSource();
        if (Environment.GetEnvironmentVariable("KEYBRAD_CHARGE") == "1")
            for (var c = 0; c < Environment.ProcessorCount; c++) new Thread(() => { var x = 0.0; while (!charge.IsCancellationRequested) x = Math.Sqrt(x + 1); }) { IsBackground = true }.Start();
        using var envoi = new TableMicro(null, cable);
        int retards;
        using (var ecoute = new TableMicro(retour, ailleurs))
        {
            ecoute.Melangeur.MicroCoupe = true;
            ecoute.Capte = b => { lock (recu) recu.AddRange(b); };
            Thread.Sleep(1000); // le câble lui-même peut hoqueter à son ouverture : en vrai, la table reste ouverte
            envoi.Melangeur.Jouer("essai", son, 1, ModeSon.Recommencer);
            Thread.Sleep(3500);
            retards = (int)Interlocked.Read(ref ecoute.Pertes);
        }
        charge.Cancel();
        short[] l;
        lock (recu) l = [.. recu.Where((_, k) => k % 2 == 0)];
        var debut = Array.FindIndex(l, x => Math.Abs((int)x) > 2000);
        var fin = Array.FindLastIndex(l, x => Math.Abs((int)x) > 2000);
        Assert.True(debut >= 0 && fin - debut > Melangeur.Frequence * 2, $"son reçu : {(fin - debut) / 48} ms");
        // Un trou ou un morceau perdu casse la sinusoïde d'un saut franc. Le câble convertit lui-même la fréquence : ses petits
        // écarts, toujours au même endroit de l'onde, restent bien en dessous.
        var sauts = 0;
        var detail = new List<string>();
        for (var k = debut + 1; k <= fin; k++)
            if (Math.Abs(l[k] - l[k - 1]) > 2000) { sauts++; if (detail.Count < 5) detail.Add($"{(k - debut) / 48} ms : {l[k - 1]} -> {l[k]}"); }
        Assert.True(sauts == 0, $"{sauts} cassures en {(fin - debut) / 48} ms : " + string.Join(", ", detail) + $" ; câble vide {envoi.Vides} fois, écoute incomplète {retards} fois");
    }
}
