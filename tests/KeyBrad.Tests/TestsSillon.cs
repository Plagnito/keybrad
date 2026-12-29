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
    /// <summary>Un Sillon 1.68 : il dit tout ce qui suit, et comprend les ordres ajoutés pour KeyBrad.</summary>
    public bool Recent;
    public string? Radio, Morceau, Repetition = "off", Veille;
    public bool Muet, Limiteur = true, Aleatoire, Sourd;
    public int Curseur = 50, Maximum = 100, Ouvertures;
    public bool Ecarte, Overlay, Pret = true, Retenu;
    public string Sortie = "", Egaliseur = "";
    public double Position = 60;
    public List<string> Route { get; } = ["c", "a"];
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
            "/api/remote/state" => new JsonObject { ["vivant"] = Fenetre, ["etat"] = Fenetre ? Etat() : null }.ToJsonString(),
            "/api/remote/cmd" => Obeir(corps!),
            "/api/remote/ouvrir" => Recent ? Ouvrir() : null,
            "/api/overlay" => Recouvrir(corps),
            "/api/playlists" => $$"""{"playlists":[{"id":"1","name":"Route","trackIds":{{new JsonArray([.. Route.Select(x => (JsonNode)x)]).ToJsonString()}}},{"id":"2","name":"Vide","trackIds":[]},{"id":"3","name":"Route","trackIds":["b"]}]}""",
            "/api/playlists/1/tracks" => Ranger((string)corps!["trackId"]!),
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

    private string Ranger(string id) { Route.Add(id); return "{}"; }

    private string Recouvrir(JsonObject? c) { if (c is not null) Overlay = (bool)c["actif"]!; return $$"""{"supporte":true,"actif":{{(Overlay ? "true" : "false")}}}"""; }

    /// <summary>La fenêtre paraît, puis lit sa bibliothèque : entre les deux, elle ne trouverait aucun titre.</summary>
    private string Ouvrir()
    {
        Ouvertures++;
        Pret = false;
        _ = Task.Delay(150).ContinueWith(_ => { Fenetre = true; return Task.Delay(250); }).Unwrap().ContinueWith(_ => Pret = true);
        return """{"ok":true,"deja":false}""";
    }

    private JsonObject Etat()
    {
        var e = new JsonObject { ["trackId"] = Titre == "" ? null : Titre, ["playing"] = Joue && Radio is null, ["volume"] = Volume };
        if (!Recent) return e;
        (e["titre"], e["artiste"]) = (Titre switch { "a" => "Aube", "b" => "Brume", _ => "Cime" }, Titre == "a" ? "Anna" : "");
        (e["muet"], e["limiteur"], e["aleatoire"], e["repetition"], e["curseur"], e["curseurMax"]) = (Muet, Limiteur, Aleatoire, Repetition, Curseur, Maximum);
        e["radio"] = Radio is null ? null : new JsonObject { ["id"] = "fip", ["nom"] = Radio, ["joue"] = Joue, ["titre"] = Morceau ?? "", ["artiste"] = "" };
        (e["pret"], e["ecarte"], e["sortie"], e["egaliseur"]) = (Pret, Ecarte, Sortie, Egaliseur);
        e["sorties"] = new JsonArray(new JsonObject { ["cle"] = "x1", ["nom"] = "Casque" }, new JsonObject { ["cle"] = "x2", ["nom"] = "Enceintes" });
        e["egaliseurs"] = new JsonArray(new JsonObject { ["cle"] = "Rock", ["nom"] = "Rock" }, new JsonObject { ["cle"] = "perso:Nuit", ["nom"] = "Nuit" });
        e["veille"] = Veille is null ? null : new JsonObject { ["fin"] = Veille == "fin" };
        e["ordres"] = new JsonArray("humain", "listeId", "aimer", "relire", "avancer", "aleatoire", "repeter", "muet", "veille", "volumepas", "limiteur", "sortie", "egaliseur", "ecarter");
        return e;
    }

    private string Obeir(JsonObject c)
    {
        Commandes.Enqueue(c);
        // La fenêtre prend la commande un peu après que le serveur l'a rangée.
        _ = Task.Delay(120).ContinueWith(_ =>
        {
            if (Sourd) return;
            switch ((string?)c["action"])
            {
                case "muet": Muet = !Muet; break;
                case "limiteur": Limiteur = !Limiteur; break;
                case "aleatoire": Aleatoire = !Aleatoire; break;
                case "repeter": Repetition = Repetition switch { "off" => "all", "all" => "one", _ => "off" }; break;
                case "volumepas": Curseur = Math.Clamp(Curseur + (int)c["pas"]!, 0, Maximum); Muet = false; break;
                case "avancer": Position += (int)c["pas"]!; break;
                case "veille": Veille = c["veille"]!.ToJsonString().Trim('"') is var v && v == "0" ? null : v; break;
                case "toggle": if (!RadioEnCours && !Retenu) Joue = !Joue; break;
                case "sortie": Sortie = (string?)c["cle"] == Sortie ? "" : (string)c["cle"]!; break;
                case "egaliseur": Egaliseur = (string?)c["cle"] == Egaliseur ? "" : (string)c["cle"]!; break;
                case "ecarter": Ecarte = !Ecarte; break;
                case "next": Titre = File[(Array.IndexOf(File, Titre) + 1) % 3]; break;
                case "volume": Volume = (double)c["volume"]!; break;
                case "playlist": if (c["ids"]!.AsArray().Count > 0) Titre = (string)c["ids"]![0]!; Joue = Pret; break;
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
        Assert.Equal(["Titres likés", "Toute la bibliothèque", "Route", "Vide"], await x.Choix("playlist", Vite));
        Assert.Equal(["Route", "Vide"], await x.Choix("ajouter", Vite));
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
    public async Task VolumeAuDelaDeCentPourCent()
    {
        using var s = new FauxSillon { Recent = true, Curseur = 90 };
        await using var x = Relier(s);
        Assert.Equal("Volume de Sillon : 100 %", await x.Executer("plus", "", Vite));
        // Pas autorisé dans Sillon : on le dit, et rien ne part.
        Assert.Contains("100 %, le maximum", await x.Executer("plus", "", Vite));
        Assert.Single(s.Commandes);
        s.Maximum = 250;
        Assert.Equal("Volume de Sillon : 110 %", await x.Executer("plus", "", Vite));
        Assert.Equal("Volume de Sillon : 100 %", await x.Executer("moins", "", Vite));
        s.Curseur = 250;
        Assert.Equal("Volume de Sillon : 250 %", await x.Executer("plus", "", Vite));
        // Muet et au bout : l'appui doit encore rendre le son.
        s.Muet = true;
        Assert.Equal("Volume de Sillon : 250 %", await x.Executer("plus", "", Vite));
        Assert.False(s.Muet);
        s.Curseur = 100;
        s.Radio = "FIP";
        Assert.Contains("une radio ne dépasse pas 100 %", await x.Executer("plus", "", Vite));
    }

    [Fact]
    public async Task ReglagesDeSon()
    {
        using var s = new FauxSillon { Recent = true };
        await using var x = Relier(s);
        Assert.Equal("Limiteur de Sillon désactivé", await x.Executer("limiteur", "", Vite));
        Assert.Equal("Limiteur de Sillon activé", await x.Executer("limiteur", "", Vite));
        Assert.Equal("Sillon est muet", await x.Executer("muet", "", Vite));
        Assert.Equal("Sillon n'est plus muet", await x.Executer("muet", "", Vite));
        Assert.Equal("Lecture aléatoire activée", await x.Executer("aleatoire", "", Vite));
        Assert.Equal("Répétition de la file", await x.Executer("repeter", "", Vite));
        Assert.Equal("Répétition du titre", await x.Executer("repeter", "", Vite));
        Assert.Equal("Répétition désactivée", await x.Executer("repeter", "", Vite));
        Assert.Equal("Sillon s'arrêtera dans 30 min", await x.Executer("veille", "30 min", Vite));
        Assert.Equal("30", s.Veille);
        Assert.Equal("Minuterie de Sillon annulée", await x.Executer("veille", "30 min", Vite));
        Assert.Equal("Sillon s'arrêtera à la fin du titre", await x.Executer("veille", "Fin du titre", Vite));
        s.Sourd = true;
        Assert.Contains("n'a pas réagi", await Refus(x.Executer("limiteur", "", Vite)));
    }

    [Fact]
    public async Task TitreEnCours()
    {
        using var s = new FauxSillon { Recent = true };
        await using var x = Relier(s);
        Assert.Equal("Lecture : Aube, Anna", await x.Executer("lecture", "", Vite));
        Assert.True((bool)s.Commandes.Last()["humain"]!);
        Assert.Equal("Déplacement : + 30 s : Aube, Anna", await x.Executer("deplacer", "+ 30 s", Vite));
        Assert.Equal("Déplacement : - 8 s : Aube, Anna", await x.Executer("deplacer", "- 8 s", Vite));
        Assert.Equal(-8, (int)s.Commandes.Last()["pas"]!);
        await x.Executer("deplacer", "+ 8 s", Vite); // pour la suite : revenir où l'on était
        Assert.Contains("aucun déplacement", await Refus(x.Executer("deplacer", "", Vite)));
        Assert.Equal("Déjà dans « Route » : Aube, Anna", await x.Executer("ajouter", "Route", Vite));
        s.Titre = "b";
        Assert.Equal("Ajouté à « Route » : Brume", await x.Executer("ajouter", "Route", Vite));
        Assert.Equal(["c", "a", "b"], s.Route);
        // Sans quoi Sillon montrerait encore l'ancien cœur et l'ancienne liste.
        Assert.Equal("relire", (string?)s.Commandes.Last()["action"]);
        await x.Executer("aimer", "", Vite);
        Assert.Equal("relire", (string?)s.Commandes.Last()["action"]);
        Assert.Equal("Playlist « Route »", await x.Executer("playlist", "Route", Vite));
        Assert.Equal("1", (string?)s.Commandes.Last()["listeId"]);
        Assert.Equal("Toute la bibliothèque au hasard", await x.Executer("melanger", "The whole library", Vite));
        Assert.Equal(("tout", true), ((string?)s.Commandes.Last()["listeId"], (bool)s.Commandes.Last()["hasard"]!));
        Assert.DoesNotContain("GET /api/library", s.Chemins); // Sillon dit lui-même le nom du titre
    }

    [Fact]
    public async Task SortieEgaliseurEtTitreEcarte()
    {
        using var s = new FauxSillon { Recent = true };
        await using var x = Relier(s);
        Assert.Equal(["Sortie de Windows", "Casque", "Enceintes"], await x.Choix("sortie", Vite));
        Assert.Equal(["Rock", "Nuit", "Égaliseur éteint"], await x.Choix("egaliseur", Vite));
        Assert.Equal("Sillon joue sur : Casque", await x.Executer("sortie", "Casque", Vite));
        Assert.Equal("x1", s.Sortie);
        Assert.Equal("Sillon joue sur la sortie de Windows", await x.Executer("sortie", "Casque", Vite));
        Assert.Contains("Est-elle branchée", await Refus(x.Executer("sortie", "Télé", Vite)));
        Assert.Equal("Égaliseur de Sillon : Nuit", await x.Executer("egaliseur", "Nuit", Vite));
        Assert.Equal("perso:Nuit", s.Egaliseur);
        Assert.Equal("Égaliseur de Sillon éteint", await x.Executer("egaliseur", "Nuit", Vite));
        Assert.Contains("pas de réglage d'égaliseur « Jazz »", await Refus(x.Executer("egaliseur", "Jazz", Vite)));
        Assert.Equal("Ne sera plus proposé : Aube, Anna", await x.Executer("ecarter", "", Vite));
        Assert.Equal("Pourra de nouveau être proposé : Aube, Anna", await x.Executer("ecarter", "", Vite));
        s.Fenetre = false;
        Assert.Contains("Ouvrez-la pour voir la liste", (await Assert.ThrowsAsync<Echec>(() => x.Choix("sortie", Vite))).Message);
    }

    [Fact]
    public async Task FenetreFermeeSeRouvre()
    {
        using var s = new FauxSillon { Recent = true, Fenetre = false };
        await using var x = Relier(s);
        // L'overlay vit hors de la fenêtre.
        Assert.Equal("Music Overlay affiché", await x.Executer("overlay", "", Vite));
        Assert.Equal("Music Overlay caché", await x.Executer("overlay", "", Vite));
        // Sans musique à lancer, rien ne s'ouvre.
        Assert.Contains("rien ne peut jouer", await Refus(x.Executer("suivant", "", Vite)));
        Assert.Equal(0, s.Ouvertures);
        Assert.Equal("Playlist « Route »", await x.Executer("playlist", "Route", Vite));
        Assert.True(s.Joue); // l'ordre n'est parti qu'une fois la bibliothèque lue
        Assert.Equal(1, s.Ouvertures);
        Assert.Equal("Sillon est déjà ouvert", await x.Executer("ouvrir", "", Vite));
        (s.Fenetre, s.Joue, s.Retenu) = (false, false, true);
        Assert.Contains("attend un clic", await x.Executer("lecture", "", new CancellationTokenSource(9000).Token));
        s.Fenetre = false;
        Assert.Equal("Sillon est ouvert", await x.Executer("ouvrir", "", Vite));
    }

    [Fact]
    public async Task PendantUneRadio()
    {
        using var s = new FauxSillon { Recent = true, Radio = "FIP", Joue = true };
        await using var x = Relier(s);
        Assert.Contains("n'a ni titre suivant", await Refus(x.Executer("suivant", "", Vite)));
        Assert.Contains("quel morceau passe", await Refus(x.Executer("aimer", "", Vite)));
        Assert.Contains("n'est pas dans votre bibliothèque", await Refus(x.Executer("ajouter", "Route", Vite)));
        Assert.Contains("ne peut pas s'y déplacer", await Refus(x.Executer("deplacer", "- 10 s", Vite)));
        Assert.Empty(s.Commandes);
        s.Morceau = "Nuage";
        Assert.Equal("Téléchargement demandé : Nuage", await x.Executer("aimer", "", Vite));
        Assert.Equal(["b"], s.Likes); // surtout pas le titre d'avant la radio
        Assert.Equal("Radio « FIP » arrêtée", await x.Executer("radio", "FIP", Vite));
    }

    [Fact]
    public async Task SillonAncienDemandeUneMiseAJour()
    {
        using var s = new FauxSillon();
        await using var x = Relier(s);
        foreach (var (commande, valeur) in new[] { ("limiteur", ""), ("muet", ""), ("aleatoire", ""), ("repeter", ""), ("veille", "15 min"), ("deplacer", "+ 10 s"), ("sortie", "Casque"), ("egaliseur", "Rock"), ("ecarter", "") })
            Assert.Contains("Mettez-le à jour", await Refus(x.Executer(commande, valeur, Vite)));
        Assert.Empty(s.Commandes);
        Assert.Equal("Ajouté à « Route » : Brume", await (Tourner("b")).Executer("ajouter", "Route", Vite));
        Assert.Equal("Toute la bibliothèque", await x.Executer("playlist", "Toute la bibliothèque", Vite));
        Assert.Equal(["a", "b", "c"], s.Commandes.Last()["ids"]!.AsArray().Select(i => (string)i!));
        Sillon Tourner(string titre) { s.Titre = titre; return x; }
    }

    [Fact]
    public async Task DureesEcrites()
    {
        foreach (var (texte, attendu) in new (string, int?)[] { ("+ 10 s", 10), ("- 1 min", -60), ("−30s", -30), ("45 min", 2700), ("0 s", null), ("demain", null), ("", null), ("99999 min", null) })
            Assert.Equal(attendu, Sillon.Secondes(texte));
        await using var x = new Sillon();
        foreach (var v in await x.Choix("veille", Vite)) Assert.True(v == "Fin du titre" || Sillon.Secondes(v) is not null, v);
    }

    [Fact]
    public void SautsEcritsNaturellement()
    {
        foreach (var (texte, attendu) in new (string, int?)[] { ("8", 8), ("8s", 8), ("+ 8 s", 8), ("- 5 s", -5), ("−5", -5), ("8 secondes", 8), ("1 Seconde", 1), ("8 sec", 8), ("1 min", 60), ("2 minutes", 120), ("1 min 30", 90), ("1min30s", 90), ("1m30", 90), ("1:30", 90), ("- 1 min 30 s", -90), ("60 min", 3600),
            ("0", null), ("61 min", null), ("3601", null), ("99999", null), ("2,5", null), ("8 h", null), ("huit", null), ("", null), (" ", null), ("+", null) })
            Assert.Equal((texte, attendu), (texte, KeyBrad.Core.Saut.Lire(texte)));
        // Un KeyBrad d'avant la 0.35, ou un preset partagé avec lui, doit relire ce que celui-ci écrit.
        foreach (var n in new[] { 1, 5, 8, 59, 60, 90, 300, 3599, 3600 })
            foreach (var pas in new[] { n, -n })
            {
                Assert.Equal(pas, KeyBrad.Core.Saut.Lire(KeyBrad.Core.Saut.Ecrire(pas)));
                Assert.Equal(pas, Sillon.Secondes(KeyBrad.Core.Saut.Ecrire(pas)));
            }
    }

    [Fact]
    public void EditeurDuSaut()
    {
        var e = new EtapeExtension { Extension = "sillon", Commande = "deplacer" };
        Assert.True(e.Saute && !e.ChoixEnListe && !e.Recule && !e.DureeFausse);
        // Le sens choisi avant la durée est gardé, et ce qui est écrit reste tel quel dans le champ.
        e.Recule = true;
        Assert.Equal("", e.Valeur);
        e.Duree = "8";
        Assert.Equal(("- 8 s", "8", true), (e.Valeur, e.Duree, e.Recule));
        e.Recule = false;
        Assert.Equal(("+ 8 s", "8"), (e.Valeur, e.Duree));
        // Vider le champ ou se tromper ne change pas le sens, et ne laisse pas une durée que l'écran ne montre plus.
        e.Recule = true;
        e.Duree = "";
        Assert.Equal(("", true, false), (e.Valeur, e.Recule, e.DureeFausse));
        e.Duree = "huit";
        Assert.Equal(("", "huit", true, true), (e.Valeur, e.Duree, e.Recule, e.DureeFausse));
        e.Duree = "1 min 30";
        Assert.Equal(("- 90 s", "1 min 30", false), (e.Valeur, e.Duree, e.DureeFausse));
        // Un signe écrit l'emporte, et le bouton reprend la main ensuite.
        e.Duree = "+5";
        Assert.Equal(("+ 5 s", false), (e.Valeur, e.Recule));
        e.Recule = true;
        Assert.Equal(("- 5 s", "5 s"), (e.Valeur, e.Duree));
        // Une touche d'avant s'ouvre telle quelle, sans être réécrite.
        var ancienne = new EtapeExtension { Extension = "sillon", Commande = "deplacer", Valeur = "- 1 min" };
        Assert.Equal(("- 1 min", "1 min", true), (ancienne.Valeur, ancienne.Duree, ancienne.Recule));
        // Changer de commande oublie ce qui était écrit.
        e.Duree = "huit";
        e.Commande = "veille";
        Assert.True(e.ChoixEnListe && !e.Saute && !e.DureeFausse && e.Duree == "");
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

    /// <summary>
    /// Contre un Sillon d'ESSAI (scripts/banc-essai.mjs, jamais le vrai : il change le son et les listes) dont une page est ouverte :
    /// SILLON_BANC=port. Il lui faut une playlist « Route » sans son dernier titre, et le volume permis au-delà de 100 %.
    /// </summary>
    [Fact]
    public async Task SillonDuBanc()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("SILLON_BANC"), out var port) || port == 8765) return;
        await using var x = new Sillon();
        x.Regler(port, "");
        var arret = new CancellationTokenSource(TimeSpan.FromSeconds(50)).Token;
        var dits = new List<string>();
        async Task<string> Faire(string commande, string valeur = "")
        {
            string dit;
            try { dit = await x.Executer(commande, valeur, arret); } catch (Echec e) { dit = "REFUS " + e.Message; }
            dits.Add($"{commande} {valeur} -> {dit}");
            return dit;
        }
        try
        {
            Assert.StartsWith("Playlist « Route »", await Faire("playlist", "Route"));
            await Task.Delay(1500, arret);
            Assert.StartsWith("Pause", await Faire("lecture"));
            Assert.StartsWith("Lecture : ", await Faire("lecture"));
            Assert.StartsWith("Titre suivant : ", await Faire("suivant"));
            Assert.StartsWith("Déplacement : + 1 min : ", await Faire("deplacer", "+ 1 min"));
            Assert.StartsWith("Déjà dans « Route »", await Faire("ajouter", "Route"));
            for (var i = 0; i < 25; i++) if ((await Faire("moins")).EndsWith(" 0 %")) break;
            for (var i = 0; i < 12; i++) await Faire("plus");
            Assert.Equal("Volume de Sillon : 120 %", dits[^1].Split("-> ")[1]);
            Assert.EndsWith("désactivé", await Faire("limiteur"));
            Assert.EndsWith(" activé", await Faire("limiteur"));
            Assert.Equal("Sillon est muet", await Faire("muet"));
            Assert.Equal("Volume de Sillon : 130 %", await Faire("plus"));
            Assert.Equal("Sillon est muet", await Faire("muet")); // le volume avait rendu le son
            Assert.Equal("Sillon n'est plus muet", await Faire("muet"));
            Assert.Equal("Lecture aléatoire activée", await Faire("aleatoire"));
            Assert.Equal("Lecture aléatoire désactivée", await Faire("aleatoire"));
            Assert.Equal("Répétition de la file", await Faire("repeter"));
            Assert.Equal("Répétition du titre", await Faire("repeter"));
            Assert.Equal("Répétition désactivée", await Faire("repeter"));
            Assert.Equal("Sillon s'arrêtera dans 15 min", await Faire("veille", "15 min"));
            Assert.Equal("Minuterie de Sillon annulée", await Faire("veille", "15 min"));
            Assert.StartsWith("Ajouté aux titres likés", await Faire("aimer"));
            Assert.Equal("Égaliseur de Sillon : Rock", await Faire("egaliseur", "Rock"));
            Assert.Equal("Égaliseur de Sillon éteint", await Faire("egaliseur", "Rock"));
            Assert.StartsWith("Ne sera plus proposé : ", await Faire("ecarter"));
            Assert.StartsWith("Pourra de nouveau", await Faire("ecarter"));
            // Sans l'autorisation du navigateur, la page n'en voit aucune.
            var sorties = await x.Choix("sortie", arret).ContinueWith(t => t.IsFaulted ? [t.Exception!.InnerException!.Message] : t.Result);
            dits.Add("sorties : " + string.Join(" | ", sorties));
            if (sorties.Count > 1)
            {
                Assert.StartsWith("Sillon joue sur : ", await Faire("sortie", sorties[1]));
                Assert.Equal("Sillon joue sur la sortie de Windows", await Faire("sortie", sorties[1]));
            }
            Assert.Equal("Sillon est déjà ouvert", await Faire("ouvrir"));
            Assert.Equal("Toute la bibliothèque au hasard", await Faire("melanger", "Toute la bibliothèque"));
        }
        finally { File.WriteAllLines(Path.Combine(Path.GetTempPath(), "sillon-banc.txt"), dits); }
    }

    /// <summary>Même banc, page FERMÉE au départ et rouverte à la main dans les dix secondes : SILLON_BANC_FERME=port.</summary>
    [Fact]
    public async Task SillonDuBancRouvert()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("SILLON_BANC_FERME"), out var port) || port == 8765) return;
        await using var x = new Sillon();
        x.Regler(port, "");
        var arret = new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;
        var refus = await Refus(x.Executer("suivant", "", arret));
        var debut = Environment.TickCount64;
        var dit = await x.Executer("playlist", "Route", arret);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "sillon-banc-ferme.txt"), $"{refus}\n{dit}\n{Environment.TickCount64 - debut} ms");
        Assert.Contains("fenêtre de Sillon est fermée", refus);
        Assert.StartsWith("Playlist « Route »", dit);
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
