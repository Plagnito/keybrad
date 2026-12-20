using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using KeyBrad.Core;
using KeyBrad.Relais;
using Xunit;

namespace KeyBrad.Tests;

/// <summary>Les routes de Sillon employées par l'extension, avec sa fenêtre qui obéit et publie son état.</summary>
internal sealed class FauxSillon : IDisposable
{
    private readonly HttpListener _ecoute = new();
    public int Port { get; } = FauxObs.PortLibre();
    public string Nom = "Sillon", Titre = "a";
    public bool Fenetre = true, Joue, RadioEnCours;
    public double Volume = .1;
    public HashSet<string> Likes { get; } = ["b"];
    public ConcurrentQueue<JsonObject> Commandes { get; } = [];
    public ConcurrentQueue<string> Chemins { get; } = [];
    private static readonly string[] File = ["a", "b", "c"];

    public FauxSillon()
    {
        _ecoute.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _ecoute.Start();
        _ = Task.Run(async () =>
        {
            try { while (true) Repondre(await _ecoute.GetContextAsync()); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        });
    }

    private void Repondre(HttpListenerContext c)
    {
        var chemin = c.Request.Url!.AbsolutePath;
        Chemins.Enqueue(c.Request.HttpMethod + " " + chemin);
        var corps = c.Request.HasEntityBody ? JsonNode.Parse(new StreamReader(c.Request.InputStream).ReadToEnd())!.AsObject() : null;
        // Sans origine : Sillon refuse celles qu'il ne connaît pas.
        var r = c.Request.Headers["Origin"] is not null ? null : chemin switch
        {
            "/api/ping" => $$"""{"ok":true,"name":"{{Nom}}","version":"1.65.2"}""",
            "/api/remote/state" => new JsonObject { ["vivant"] = Fenetre, ["etat"] = Fenetre ? new JsonObject { ["trackId"] = Titre == "" ? null : Titre, ["playing"] = Joue, ["volume"] = Volume } : null }.ToJsonString(),
            "/api/remote/cmd" => Obeir(corps!),
            "/api/playlists" => """{"playlists":[{"id":"1","name":"Route","trackIds":["c","a"]},{"id":"2","name":"Vide","trackIds":[]},{"id":"3","name":"Route","trackIds":["b"]}]}""",
            "/api/likes" => new JsonObject { ["likes"] = new JsonArray([.. Likes.Select(x => (JsonNode)x)]) }.ToJsonString(),
            "/api/radios" => """{"radios":[{"id":"fip","nom":"FIP","flux":["http://exemple.test/fip"]}]}""",
            "/api/library" => """{"tracks":[{"id":"a","title":"Aube","artist":"Anna"},{"id":"b","title":"Brume","artist":""},{"id":"c","title":"Cime","artist":"Carl"}]}""",
            _ when chemin.StartsWith("/api/likes/") && c.Request.HttpMethod == "POST" => Aimer(chemin[11..]),
            _ => null,
        };
        c.Response.StatusCode = r is null ? 404 : 200;
        using (c.Response) if (r is not null) c.Response.OutputStream.Write(Encoding.UTF8.GetBytes(r));
    }

    private string Aimer(string id) { if (!Likes.Remove(id)) Likes.Add(id); return $$"""{"liked":{{(Likes.Contains(id) ? "true" : "false")}}}"""; }

    private string Obeir(JsonObject c)
    {
        Commandes.Enqueue(c);
        // La fenêtre prend la commande un peu après que le serveur l'a rangée.
        _ = Task.Delay(120).ContinueWith(_ =>
        {
            switch ((string?)c["action"])
            {
                case "toggle": if (!RadioEnCours) Joue = !Joue; break;
                case "next": Titre = File[(Array.IndexOf(File, Titre) + 1) % 3]; break;
                case "volume": Volume = (double)c["volume"]!; break;
                case "playlist": Titre = (string)c["ids"]![0]!; Joue = true; break;
            }
        });
        return """{"ok":true,"seq":1}""";
    }

    public void Dispose() => _ecoute.Close();
}

public class TestsSillon
{
    private static CancellationToken Vite => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;
    private static Sillon Relier(FauxSillon s) { var x = new Sillon(); x.Regler(s.Port, ""); return x; }
    private static async Task<string> Refus(Task<string> t) => (await Assert.ThrowsAsync<Echec>(() => t)).Message;

    [Fact]
    public async Task MusiqueEtTitres()
    {
        using var s = new FauxSillon();
        await using var x = Relier(s);
        Assert.Equal("Connecté à Sillon 1.65.2", await x.Etat(Vite));
        Assert.Equal("Lecture : Aube, Anna", await x.Executer("lecture", "", Vite));
        Assert.Equal("Titre suivant : Brume", await x.Executer("suivant", "", Vite));
        Assert.Equal("Pause", await x.Executer("lecture", "", Vite));
        Assert.Equal("Titre précédent", await x.Executer("precedent", "", Vite)); // rien n'a bougé : il ne l'invente pas
        s.RadioEnCours = true;
        Assert.Equal("Lecture ou pause", await x.Executer("lecture", "", Vite));
        // La bibliothèque entière ne se relit pas à chaque appui.
        Assert.Single(s.Chemins, c => c == "GET /api/library");
        Assert.Equal(["toggle", "next", "toggle", "prev", "toggle"], s.Commandes.Select(c => (string)c["action"]!));
    }

    [Fact]
    public async Task PlaylistsRadiosEtLikes()
    {
        using var s = new FauxSillon();
        await using var x = Relier(s);
        Assert.Equal(["Titres likés", "Route", "Vide"], await x.Choix("playlist", Vite));
        Assert.Equal(["FIP"], await x.Choix("radio", Vite));
        Assert.Empty(await x.Choix("suivant", Vite));
        Assert.Equal("Playlist « Route »", await x.Executer("playlist", "Route", Vite));
        Assert.Equal(["c", "a"], s.Commandes.Last()["ids"]!.AsArray().Select(i => (string)i!));
        Assert.Equal("Playlist « Titres likés » au hasard", await x.Executer("melanger", "Titres likés", Vite));
        Assert.Equal(["b"], s.Commandes.Last()["ids"]!.AsArray().Select(i => (string)i!));
        Assert.Equal("Radio « FIP »", await x.Executer("radio", "FIP", Vite));
        Assert.Equal("fip", (string?)s.Commandes.Last()["radioId"]);
        var n = s.Commandes.Count;
        Assert.Contains("est vide", await Refus(x.Executer("playlist", "Vide", Vite)));
        Assert.Contains("pas de playlist « Partie »", await Refus(x.Executer("playlist", "Partie", Vite)));
        Assert.Contains("pas de radio « Partie »", await Refus(x.Executer("radio", "Partie", Vite)));
        Assert.Contains("aucune playlist choisie", await Refus(x.Executer("playlist", "", Vite)));
        Assert.Equal(n, s.Commandes.Count);
        s.Titre = "a";
        Assert.Equal("Ajouté aux titres likés : Aube, Anna", await x.Executer("aimer", "", Vite));
        Assert.Equal("Retiré des titres likés : Aube, Anna", await x.Executer("aimer", "", Vite));
        s.Titre = "";
        Assert.Contains("ne joue aucun titre", await Refus(x.Executer("aimer", "", Vite)));
        Assert.Equal(["b"], s.Likes);
    }

    [Fact]
    public async Task VolumeParCransDuCurseur()
    {
        using var s = new FauxSillon { Volume = .1 }; // la moitié du curseur
        await using var x = Relier(s);
        Assert.Equal("Volume de Sillon : 60 %", await x.Executer("plus", "", Vite));
        await Task.Delay(250);
        Assert.Equal(.158, s.Volume, 3);
        Assert.Equal("Volume de Sillon : 50 %", await x.Executer("moins", "", Vite));
        // Amplifié dans Sillon : monter ne doit pas le baisser.
        Assert.Equal((null, 100), Sillon.Regler(1.8, .1));
        Assert.Equal(90, Sillon.Regler(1.8, -.1).Pourcent);
        Assert.Equal((0d, 0), Sillon.Regler(0, -.1));
        Assert.Equal(10, Sillon.Regler(0, .1).Pourcent);
        Assert.Equal(100, Sillon.Regler(.95, .1).Pourcent);
    }

    [Fact]
    public async Task FermeOuAbsentDitClairement()
    {
        using var s = new FauxSillon { Fenetre = false };
        await using var x = Relier(s);
        Assert.Contains("sa fenêtre est fermée", await x.Etat(Vite));
        // La commande ne doit pas attendre dans la file et partir plus tard, à l'ouverture.
        Assert.Contains("rien ne peut jouer", await Refus(x.Executer("lecture", "", Vite)));
        Assert.Empty(s.Commandes);
        s.Nom = "Autre";
        Assert.Contains("un autre programme", await Refus(x.Etat(Vite)));
        x.Regler(FauxObs.PortLibre(), "");
        Assert.Contains("Sillon ne répond pas", await Refus(x.Etat(Vite)));
    }

    [Fact]
    public async Task VraiProgrammeAvecLePont()
    {
        using var s = new FauxSillon();
        using var pont = new PontExtensions(id => id == "sillon" ? (s.Port, "") : null);
        Assert.StartsWith("Connecté à Sillon", await pont.Etat("sillon"));
        Assert.Equal("Playlist « Route »", await pont.Executer("sillon", "playlist", "Route"));
        await Assert.ThrowsAsync<ExtensionEnEchec>(() => pont.Etat("obs")); // accepter l'une n'accepte pas l'autre
    }

    /// <summary>Contre le vrai Sillon de cet ordinateur, en lecture seule : SILLON_REEL=1.</summary>
    [Fact]
    public async Task VraiSillonEnLecture()
    {
        if (Environment.GetEnvironmentVariable("SILLON_REEL") != "1") return;
        await using var x = new Sillon();
        Assert.StartsWith("Connecté à Sillon", await x.Etat(Vite));
        Assert.True((await x.Choix("playlist", Vite)).Count > 1);
        Assert.True((await x.Choix("radio", Vite)).Count > 5);
        Assert.Contains("pas de playlist", await Refus(x.Executer("playlist", "Une playlist qui n'existe pas", Vite)));
    }
}
