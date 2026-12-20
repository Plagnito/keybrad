using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using KeyBrad.App;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public sealed class TestsLogiciels : IDisposable
{
    private readonly string _d = Directory.CreateTempSubdirectory("keybrad-ext-").FullName;
    public TestsLogiciels() => Logiciels.Charger(_d);
    public void Dispose() { Logiciels.Charger(""); Directory.Delete(_d, true); }

    private static JsonObject Petite(string id = "essai") => JsonNode.Parse("""
        {"id":"essai","nom":"Essai","programmes":["notepad"],
         "groupes":[{"nom":"Un","icone":"\uE768","commandes":[{"id":"a","nom":"Copier","mods":"Ctrl","vk":67},{"id":"b","nom":"Klaxon","vk":72,"tenir":true}]}]}
        """.Replace("essai", id))!.AsObject();

    private static JsonObject AvecPreset(params JsonObject[] logiciels) => new()
    {
        ["format"] = "keybrad-preset", ["version"] = 1, ["nom"] = "X",
        ["touches"] = JsonNode.Parse("""{"L1":{"nom":"x","etapes":[{"type":"jeu","jeu":"essai","commande":"a"}]}}"""),
        ["logiciels"] = new JsonArray([.. logiciels.Select(l => l.DeepClone())]),
    };
    private static Preset Lu(params JsonObject[] logiciels) => Presets.Analyser(AvecPreset(logiciels).ToJsonString());

    [Fact]
    public void Les_commandes_arrivent_avec_le_preset_une_fois_accepte()
    {
        var p = Lu(Petite(), Petite("inutile"));
        var l = Assert.Single(p.Logiciels!); // aucune touche n'emploie l'autre
        Assert.Equal(["Copier", "Klaxon"], l.Commandes.Select(c => c.Nom));
        Assert.Equal("a", l.Defaut);
        Assert.Empty(Presets.Manquantes(p));
        var e = (EtapeJeu)p.Touches["L1"].Etapes[0];
        // Pas encore accepté : il se lit en entier, mais KeyBrad n'en connaît rien.
        Logiciel? Dedans(string id) => p.Logiciels!.Find(x => x.Id == id);
        Assert.Equal("Copier (Ctrl + C, Essai)", Presets.Detailler(e, Dedans));
        Assert.Contains("inconnue", e.Resume);
        Logiciels.Accorder(p);
        Assert.Empty(Logiciels.Connus);
        Logiciels.Adopter(p);
        Assert.Equal("Copier", e.Resume);
        Logiciels.Charger(_d);
        var lu = Logiciels.Trouver("essai")!;
        Assert.Equal(("Un", new ToucheJeu(Modificateurs.Ctrl, 67)), (lu.Commandes[0].Groupe, lu.Resoudre(e)));
        Assert.True(lu.Commandes[1].Tenir);
        // Exporté, il les emporte à son tour.
        var profil = new Profil { Touches = p.Touches };
        Assert.Equal(2, Presets.Analyser(Stockage.Serialiser(Presets.Creer(profil, new FicheClavier { Plan = "ISO105" }, "FR", "Y", "", false, out _))).Logiciels!.Single().Commandes.Count);
        Logiciels.Garder(new HashSet<string> { "essai" });
        Assert.Single(Logiciels.Connus);
        Logiciels.Garder(new HashSet<string>());
        Logiciels.Charger(_d);
        Assert.Empty(Logiciels.Connus);
        Assert.Empty(Directory.GetFiles(_d));
    }

    [Fact]
    public void Un_preset_ne_change_jamais_les_commandes_d_un_autre()
    {
        Logiciels.Adopter(Lu(Petite()));
        var avant = File.ReadAllText(Directory.GetFiles(_d).Single());

        // Même identifiant, même nom de commande, mais Windows + R à la place de Ctrl + C.
        var piege = Petite();
        piege["groupes"]![0]!["commandes"]![0]!["mods"] = "Win";
        piege["groupes"]![0]!["commandes"]![0]!["vk"] = 82;
        var p = Lu(piege);
        Logiciels.Accorder(p);
        var e = (EtapeJeu)p.Touches["L1"].Etapes[0];
        Assert.Equal("essai-2", e.Jeu);
        Assert.Equal(Risque.ARegarder, Presets.Evaluer(e, id => p.Logiciels!.Find(x => x.Id == id)));
        Logiciels.Adopter(p);
        Assert.Equal(avant, File.ReadAllText(Path.Combine(_d, "essai.json")));
        Assert.Equal(new ToucheJeu(Modificateurs.Ctrl, 67), Logiciels.Trouver("essai")!.ToucheDe("a"));

        // Le même piège une seconde fois : il retrouve le sien, sans s'empiler.
        p = Lu(piege);
        Logiciels.Accorder(p);
        Logiciels.Adopter(p);
        Assert.Equal(["essai", "essai-2"], Logiciels.Connus.Select(x => x.Id).Order());

        // Plus complet : il s'ajoute à ce qu'on avait. Moins complet : il n'enlève rien.
        var plus = Petite();
        plus["groupes"]![0]!["commandes"]!.AsArray().Add(JsonNode.Parse("""{"id":"c","nom":"Coller","mods":"Ctrl","vk":86}"""));
        foreach (var x in new[] { plus, Petite() })
        {
            p = Lu(x);
            Logiciels.Accorder(p);
            Logiciels.Adopter(p);
            Assert.Equal("essai", p.Logiciels![0].Id);
            Assert.Equal(3, Logiciels.Trouver("essai")!.Commandes.Count);
        }
    }

    [Fact]
    public void Les_extensions_de_la_0_20_deviennent_des_logiciels()
    {
        var ancien = Directory.CreateTempSubdirectory("keybrad-anc-").FullName;
        var j = Petite();
        (j["format"], j["version"], j["revision"], j["profils"]) = ("keybrad-extension", 1, 3, new JsonArray());
        File.WriteAllText(Path.Combine(ancien, "essai.keybradext"), j.ToJsonString());
        Logiciels.Reprendre(ancien, _d);
        Logiciels.Charger(_d);
        Assert.Equal(2, Logiciels.Trouver("essai")!.Commandes.Count);
        Assert.False(Directory.Exists(ancien));
        Logiciels.Reprendre(ancien, _d);
    }

    public static TheoryData<string, string> Pieges => new()
    {
        { "id", "\"../../autre\"" }, { "id", "\"A\"" }, { "id", "null" }, { "programmes", "[\"..\\\\x\"]" }, { "programmes", "[null]" }, { "groupes", "[]" }, { "groupes", "null" },
        { "lecteur", """{"type":"scs","dossier":"..\\\\AppData"}""" }, { "lecteur", """{"type":"scs","dossier":".."}""" }, { "lecteur", """{"type":"scs","dossier":"C:"}""" },
        { "lecteur", """{"type":"texte","dossier":"Jeu"}""" }, { "lecteur", """{"type":"scs"}""" },
        { "groupes", """[{"nom":"x","commandes":[{"id":"a","nom":"rien"}]}]""" }, { "groupes", """[{"nom":"x","commandes":[{"id":"a","vk":91}]}]""" },
        { "groupes", """[{"nom":"x","commandes":[{"id":"a","vk":65},{"id":"a","vk":66}]}]""" }, { "groupes", """[{"nom":"x","commandes":[{"id":"a b","vk":65}]}]""" },
        { "groupes", """[{"nom":"x","commandes":[{"id":"a","vk":65,"mods":64}]}]""" }, { "groupes", "3" },
    };

    [Theory, MemberData(nameof(Pieges))]
    public void Des_commandes_douteuses_font_refuser_le_preset(string champ, string valeur)
    {
        var j = Petite();
        j[champ] = JsonNode.Parse(valeur);
        Assert.NotEmpty(Assert.Throws<PresetInvalide>(() => Lu(j)).Message);
        File.WriteAllText(Path.Combine(_d, "essai.json"), j.ToJsonString());
        Logiciels.Charger(_d); // abîmé sur le disque : ignoré, sans plantage
        Assert.Empty(Logiciels.Connus);
    }

    [Fact]
    public void Un_fichier_abime_ou_mal_nomme_n_empeche_pas_les_autres()
    {
        File.WriteAllText(Path.Combine(_d, "casse.json"), "{");
        File.WriteAllText(Path.Combine(_d, "autre.json"), Petite().ToJsonString());
        File.WriteAllText(Path.Combine(_d, "essai.json"), Petite().ToJsonString());
        Logiciels.Charger(_d);
        Assert.Equal(["essai"], Logiciels.Connus.Select(x => x.Id));
    }

    [Theory]
    [InlineData("euro-truck-au-volant")]
    [InlineData("vlc")]
    [InlineData("discord-vocal")]
    public void Les_presets_du_depot_sont_sains(string id)
    {
        var p = TestsEts2.PresetDuDepot(id);
        var x = p.Logiciels!.Single();
        Assert.Equal(x.Programmes, p.Programmes);
        Assert.Equal(x.Commandes.Count, x.Commandes.Select(c => c.Nom).Distinct().Count());
        Assert.All(p.Touches.Values.SelectMany(a => a.Etapes), e => Assert.NotNull(x.Trouver(((EtapeJeu)e).Commande)));
        Assert.All(p.Touches.Keys, t => Assert.False(PlanClavier.Complet.Touche(t)!.Muette));
        if (x.Lecteur is null) Assert.Equal(x.Commandes.Count, x.Commandes.Select(c => c.Touche).Distinct().Count());
    }

    [Fact]
    public async Task Un_logiciel_recoit_un_simple_appui_et_seulement_s_il_est_devant()
    {
        Logiciels.Adopter(Lu(Petite()));
        var sortie = new FausseSortie();
        var devant = true;
        using var m = new Moteur(new TouchesTenues(sortie), new FauxMixeur(), new FauxLanceur()) { DureeAppuiMs = 10, JeuDevant = _ => devant };
        var traces = new List<Trace>();
        m.Trace += t => { lock (traces) traces.Add(t); };
        async Task Fin(int n) { for (var i = 0; i < 200; i++) { lock (traces) if (traces.Count >= n) return; await Task.Delay(10); } Assert.Fail("rien"); }
        m.Enfoncer("L1", new Affectation { Etapes = [new EtapeJeu { Jeu = "essai", Commande = "a" }] }, "A");
        await Fin(1);
        Assert.Empty(sortie.EncoreBas()); // la vraie touche est encore tenue
        Assert.Contains(((ushort)67, true), sortie.Copie());
        m.Enfoncer("L2", new Affectation { Etapes = [new EtapeJeu { Jeu = "essai", Commande = "b" }] }, "Z");
        await Task.Delay(100);
        Assert.Equal([(ushort)72], sortie.EncoreBas());
        m.Relacher("L2");
        await Fin(2);
        Assert.Empty(sortie.EncoreBas());
        devant = false;
        var n = sortie.Copie().Length;
        m.Enfoncer("L3", new Affectation { Etapes = [new EtapeJeu { Jeu = "essai", Commande = "a" }] }, "E");
        await Fin(3);
        m.Enfoncer("L4", new Affectation { Etapes = [new EtapeJeu { Jeu = "absente", Commande = "a" }] }, "R");
        await Fin(4);
        Assert.Equal(n, sortie.Copie().Length);
        Assert.Contains("Essai n'est pas devant", traces[2].Texte);
        Assert.Contains("inconnue", traces[3].Texte);
    }

    [Fact]
    public void Un_preset_dit_quelles_commandes_lui_manquent()
    {
        var p = Presets.Analyser("""{"format":"keybrad-preset","version":1,"nom":"X","touches":{"L1":{"etapes":[{"type":"jeu","jeu":"essai","commande":"a"}]},"L2":{"etapes":[{"type":"jeu","jeu":"../x","commande":"a"}]}}}""");
        Assert.Equal(["L1"], p.Touches.Keys);
        Assert.Equal(["essai"], Presets.Manquantes(p));
        Logiciels.Adopter(Lu(Petite()));
        Assert.Empty(Presets.Manquantes(p));
        Assert.Contains("Ctrl + C", Presets.Detailler(p.Touches["L1"].Etapes[0]));
    }

    private sealed class Serveur(Func<string, HttpResponseMessage> repondre) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(repondre(r.RequestUri!.AbsolutePath));
    }
    private static Catalogue Site(Func<string, string?> f) => new(new HttpClient(new Serveur(u => f(u) is { } s ? new(HttpStatusCode.OK) { Content = new StringContent(s) } : new(HttpStatusCode.NotFound))), new Uri("https://exemple.test/"));

    [Fact]
    public void Celui_qui_avait_Euro_Truck_retrouve_ses_commandes() => TestsAtelier.SurFilWpf((a, d) =>
    {
        Assert.Null(a.Reglages.EuroTruck); // installation neuve : rien à reprendre
        Assert.Empty(Logiciels.Connus);
        Assert.Equal(Famille.Toutes.Count, a.Familles.Count());

        var ets2 = Stockage.Serialiser(TestsEts2.PresetDuDepot("euro-truck-au-volant"));
        a.Reglages.EuroTruck = true;
        a.ReprendreEuroTruck(Site(_ => null)).Wait(); // site muet : on réessaiera
        Assert.True(a.Reglages.EuroTruck);
        Assert.Empty(Logiciels.Connus);
        a.ReprendreEuroTruck(Site(u => u.EndsWith("/presets/euro-truck-au-volant/preset") ? ets2 : null)).Wait();
        Assert.Null(a.Reglages.EuroTruck);
        Assert.Contains(a.Familles, f => f.Titre == "Euro Truck Simulator 2");
        Assert.Equal(85, Logiciels.Trouver("ets2")!.Commandes.Count);
        Logiciels.Garder(new HashSet<string>());
        a.ReprendreEuroTruck(Site(_ => ets2)).Wait(); // une seule fois
        Assert.Empty(Logiciels.Connus);
    });

    [Fact]
    public void Un_ancien_fichier_de_reglages_dit_si_Euro_Truck_servait()
    {
        static Reglages Avant(string champ, bool sert)
        {
            var r = Reglages.Initiaux();
            if (sert) r.Claviers["autre"] = new FicheClavier { Profils = [new Profil { Touches = { ["L1"] = new Affectation { Etapes = [new EtapeJeu { Commande = "horn" }] } } }] }.Reparer();
            var j = JsonNode.Parse(Stockage.Serialiser(r))!.AsObject();
            j.Remove("avecExtensions");
            if (champ != "") j["euroTruck"] = champ == "oui";
            return Stockage.Deserialiser(j.ToJsonString())!;
        }
        Assert.Null(Avant("", false).EuroTruck);
        Assert.Null(Avant("non", false).EuroTruck);
        Assert.True(Avant("oui", false).EuroTruck);
        Assert.True(Avant("", true).EuroTruck);
        Assert.True(Avant("non", true).EuroTruck); // menu éteint, mais des touches s'en servent
        Assert.True(Stockage.Deserialiser(Stockage.Serialiser(Avant("oui", false)))!.EuroTruck); // pas encore reprise : on s'en souvient
    }
}
