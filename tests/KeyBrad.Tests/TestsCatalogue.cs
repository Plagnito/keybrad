using System.Net;
using System.Net.Http;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public class TestsCatalogue
{
    [Fact]
    public void La_page_du_catalogue_suit_la_langue_de_KeyBrad()
    {
        Assert.Equal("https://plagnito.com/marketplace?app=keybrad#publier", Catalogue.PagePour("fr", "#publier").ToString());
        Assert.Equal("https://plagnito.com/en/keybrad/presets#claviers=x", Catalogue.PagePour("en", "#claviers=x").ToString());
    }

    private sealed class Serveur(Func<string, HttpResponseMessage> repondre) : HttpMessageHandler
    {
        public List<string> Demandes { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            Demandes.Add(r.Method + " " + r.RequestUri!.PathAndQuery);
            return Task.FromResult(repondre(r.RequestUri.AbsolutePath));
        }
    }

    private static HttpResponseMessage Dire(string corps, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(corps) };
    private static (Catalogue C, Serveur S) Preparer(Func<string, HttpResponseMessage> f)
    {
        var s = new Serveur(f);
        return (new Catalogue(new HttpClient(s), new Uri("https://exemple.test/")), s);
    }

    private const string Liste = """
        {"presets":[
          {"id":"navigateur-web","nom":"Navigateur","auteur":"KeyBrad","officiel":true,"categorieNom":"Internet","touches":{"L1":"#4F86D1","P5":""},"aRegarder":0,"installs":3,"rating":4.5,"ratingCount":2,"nouveau":[1]},
          {"id":"../../secret","nom":"Piège","touches":{"L1":""}},
          {"id":"vide","nom":"Vide","touches":{}},
          {"id":"sans-nom","nom":"","touches":{"L1":""}}],"total":4}
        """;

    [Fact]
    public async Task Le_catalogue_ne_garde_que_les_fiches_utilisables()
    {
        var (c, s) = Preparer(_ => Dire(Liste));
        var f = Assert.Single(await c.Presets());
        Assert.Equal(("navigateur-web", true, 4.5, "Internet"), (f.Id, f.Officiel, f.Rating, f.CategorieNom));
        Assert.Equal(0, f.Absentes(PlanClavier.Complet));
        Assert.Equal(1, f.Absentes(PlanClavier.Compact));
        Assert.Equal(["GET /api/marketplace/keybrad/presets"], s.Demandes);
    }

    [Theory]
    [InlineData("<html>", HttpStatusCode.OK)]
    [InlineData("{}", HttpStatusCode.OK)]
    [InlineData("[]", HttpStatusCode.OK)]
    [InlineData("{\"presets\":[{\"touches\":3}]}", HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.BadGateway)]
    [InlineData("", HttpStatusCode.NotFound)]
    public async Task Une_reponse_etrange_donne_un_message(string corps, HttpStatusCode code)
    {
        var (c, _) = Preparer(_ => Dire(corps, code));
        Assert.NotEmpty((await Assert.ThrowsAsync<PresetInvalide>(() => c.Presets())).Message);
    }

    [Fact]
    public async Task Un_preset_en_ligne_perd_tout_ce_qui_execute()
    {
        const string preset = """
            {"format":"keybrad-preset","version":1,"nom":"Mixte","touches":{
              "L1":{"nom":"Bon","etapes":[{"type":"raccourci","mods":"Ctrl","vk":65},{"type":"commande","ligne":"calc"}]},
              "L2":{"nom":"Programme","etapes":[{"type":"ouvrir","cible":"C:\\x.exe"}]},
              "L3":{"nom":"Son","etapes":[{"type":"son","fichier":"\\\\serveur\\a.wav"}]},
              "L4":{"nom":"Site","etapes":[{"type":"ouvrir","cible":"https://plagnito.com"}]}}}
            """;
        var (c, s) = Preparer(p => p.EndsWith("/preset") ? Dire(preset) : Dire("{}"));
        var f = new FichePreset { Id = "mixte-a1" };
        var p = await c.Prendre(f);
        Assert.Equal(["L1", "L4"], p.Touches.Keys.Order());
        Assert.IsType<EtapeRaccourci>(Assert.Single(p.Touches["L1"].Etapes));
        await c.Compter(f);
        Assert.Equal(["GET /api/marketplace/keybrad/presets/mixte-a1/preset", "POST /api/marketplace/keybrad/presets/mixte-a1/installed"], s.Demandes);
        await Assert.ThrowsAsync<PresetInvalide>(() => c.Prendre(new FichePreset { Id = "../x" }));
    }

    [Fact]
    public async Task Un_preset_qui_n_est_que_des_commandes_est_refuse()
    {
        var (c, _) = Preparer(_ => Dire("""{"format":"keybrad-preset","version":1,"nom":"X","touches":{"L1":{"etapes":[{"type":"commande","ligne":"calc"}]}}}"""));
        await Assert.ThrowsAsync<PresetInvalide>(() => c.Prendre(new FichePreset { Id = "x1" }));
    }

    /// <summary>Les presets officiels du site, relus par KeyBrad lui-même. KEYBRAD_PRESETS dit où ils sont ; rien à lire sans cela.</summary>
    [Fact]
    public void Les_presets_officiels_du_site_se_lisent()
    {
        var chemin = Environment.GetEnvironmentVariable("KEYBRAD_PRESETS");
        if (string.IsNullOrEmpty(chemin)) return;
        foreach (var f in new DirectoryInfo(chemin).GetFiles("*.json"))
        {
            using var j = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f.FullName));
            var brut = j.RootElement.GetProperty("preset");
            var p = Presets.AnalyserEnLigne(brut.GetRawText());
            Assert.Equal(brut.GetProperty("touches").EnumerateObject().Count(), p.Touches.Count);
            Assert.All(brut.GetProperty("touches").EnumerateObject(), t => Assert.Equal(t.Value.GetProperty("etapes").GetArrayLength(), p.Touches[t.Name].Etapes.Count));
            Assert.Empty(Presets.Adapter(p, PlanClavier.Compact, false, false).SansPlace);
        }
    }
}
