using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using KeyBrad.App;
using KeyBrad.Core;
using KeyBrad.Relais;
using Xunit;

namespace KeyBrad.Tests;

/// <summary>Répond comme le serveur WebSocket d'OBS (protocole 5).</summary>
internal sealed class FauxObs : IDisposable
{
    private readonly HttpListener _ecoute;
    private readonly ConcurrentBag<WebSocket> _liens = [];
    public const string MotDePasse = "un mot de passe à moi";
    private const string Sel = "c2Vs", Defi = "ZMOpZmk=";
    public int Port { get; }
    public bool Protege { get; init; } = true;
    public bool Muette { get; set; }
    public ConcurrentQueue<string> Requetes { get; } = [];
    public StringBuilder Recu { get; } = new();
    public string Scene = "Jeu";
    public bool Enregistre, EnPause, Coupe;

    public static int PortLibre() { using var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); return ((IPEndPoint)l.LocalEndpoint).Port; }

    public FauxObs(int port = 0)
    {
        // Le port libre peut être pris entre-temps par un autre essai.
        for (var essai = 1; ; essai++)
        {
            Port = port == 0 ? PortLibre() : port;
            _ecoute = new();
            _ecoute.Prefixes.Add($"http://127.0.0.1:{Port}/");
            try { _ecoute.Start(); break; }
            catch (HttpListenerException) when (port == 0 && essai < 5) { }
        }
        _ = Task.Run(async () =>
        {
            try { while (true) { var c = await _ecoute.GetContextAsync(); _ = Task.Run(() => Suivre(c)); } }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        });
    }

    private async Task Suivre(HttpListenerContext c)
    {
        try
        {
            var w = (await c.AcceptWebSocketAsync("obswebsocket.json")).WebSocket;
            _liens.Add(w);
            var bonjour = new JsonObject { ["obsWebSocketVersion"] = "5.6.0", ["rpcVersion"] = 1 };
            if (Protege) bonjour["authentication"] = new JsonObject { ["challenge"] = Defi, ["salt"] = Sel };
            await Dire(w, 0, bonjour);
            var moi = (await Lire(w))!["d"]!;
            if (Protege && (string?)moi["authentication"] != Obs.Preuve(MotDePasse, Sel, Defi)) { await w.CloseAsync((WebSocketCloseStatus)4009, "Authentication failed.", default); return; }
            await Dire(w, 2, new() { ["negotiatedRpcVersion"] = 1 });
            while (await Lire(w) is { } m)
            {
                var (type, d) = ((string)m["d"]!["requestType"]!, m["d"]!["requestData"]);
                if (type != "GetVersion") Requetes.Enqueue(type);
                if (Muette) continue;
                var (code, r) = Faire(type, d);
                await Dire(w, 5, new() { ["eventType"] = "Bruit" }); // un événement peut s'intercaler
                await Dire(w, 7, new() { ["requestType"] = type, ["requestId"] = (string)m["d"]!["requestId"]!, ["requestStatus"] = new JsonObject { ["result"] = code == 100, ["code"] = code, ["comment"] = "non" }, ["responseData"] = r });
            }
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or HttpListenerException or InvalidOperationException or IOException) { }
    }

    private (int, JsonObject?) Faire(string type, JsonNode? d)
    {
        static JsonArray Liste(string champ, params string[] l) => new([.. l.Select(x => (JsonNode)new JsonObject { [champ] = x })]);
        switch (type)
        {
            case "GetVersion": return (100, new() { ["obsVersion"] = "33.0.3" });
            case "GetSceneList": return (100, new() { ["scenes"] = Liste("sceneName", "Pause", "Jeu") });
            case "GetInputList": return (100, new() { ["inputs"] = Liste("inputName", "Micro", "Image") });
            case "GetInputMute": return (string?)d!["inputName"] == "Micro" ? (100, new() { ["inputMuted"] = Coupe }) : (604, null);
            case "ToggleInputMute": return (string?)d!["inputName"] == "Micro" ? (100, new() { ["inputMuted"] = Coupe = !Coupe }) : (600, null);
            case "SetCurrentProgramScene":
                if ((string)d!["sceneName"]! is not ("Jeu" or "Pause")) return (600, null);
                Scene = (string)d["sceneName"]!;
                return (100, null);
            case "ToggleRecord": return (100, new() { ["outputActive"] = Enregistre = !Enregistre });
            case "ToggleRecordPause": if (!Enregistre) return (501, null); EnPause = !EnPause; return (100, null);
            case "GetRecordStatus": return (100, new() { ["outputPaused"] = EnPause });
            case "SaveReplayBuffer": return (501, null);
            default: return (204, null);
        }
    }

    private static Task Dire(WebSocket w, int op, JsonObject d) => w.SendAsync(Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = d }.ToJsonString()), WebSocketMessageType.Text, true, default);

    private async Task<JsonNode?> Lire(WebSocket w)
    {
        var b = new byte[65536];
        var r = await w.ReceiveAsync(b, default);
        if (r.MessageType == WebSocketMessageType.Close) return null;
        var t = Encoding.UTF8.GetString(b, 0, r.Count);
        lock (Recu) Recu.AppendLine(t);
        return JsonNode.Parse(t);
    }

    public void Dispose() { foreach (var w in _liens) w.Abort(); _ecoute.Close(); }
}

public class TestsExtensions
{
    private static CancellationToken Vite => new CancellationTokenSource(TimeSpan.FromSeconds(3)).Token;
    private static Obs Relier(FauxObs o, string secret = FauxObs.MotDePasse) { var x = new Obs(); x.Regler(o.Port, secret); return x; }

    [Fact]
    public void PreuveConformeAuProtocole() =>
        // Recalculée à part avec Python : base64(sha256(base64(sha256(secret + sel)) + défi)).
        Assert.Equal("1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=",
            Obs.Preuve("supersecretpassword", "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=", "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY="));

    [Fact]
    public async Task CommandesDObs()
    {
        using var o = new FauxObs();
        await using var x = Relier(o);
        Assert.Equal("Connecté à OBS 33.0.3", await x.Etat(Vite));
        Assert.Equal(["Jeu", "Pause"], await x.Choix("scene", Vite));
        Assert.Equal(["Micro"], await x.Choix("muet", Vite));
        Assert.Equal("Scène « Pause »", await x.Executer("scene", "Pause", Vite));
        Assert.Equal("Pause", o.Scene);
        Assert.Equal("« Micro » coupé", await x.Executer("muet", "Micro", Vite));
        Assert.Equal("« Micro » rouvert", await x.Executer("muet", "Micro", Vite));
        Assert.Contains("aucun enregistrement", (await Assert.ThrowsAsync<Echec>(() => x.Executer("pause", "", Vite))).Message);
        Assert.Equal("Enregistrement démarré", await x.Executer("enregistrer", "", Vite));
        Assert.Equal("Enregistrement en pause", await x.Executer("pause", "", Vite));
        Assert.Equal("Enregistrement arrêté", await x.Executer("enregistrer", "", Vite));
        Assert.Contains("tampon de relecture", (await Assert.ThrowsAsync<Echec>(() => x.Executer("replay", "", Vite))).Message);
        Assert.Contains("« Partie »", (await Assert.ThrowsAsync<Echec>(() => x.Executer("scene", "Partie", Vite))).Message);
        Assert.Contains("aucune scène choisie", (await Assert.ThrowsAsync<Echec>(() => x.Executer("scene", "", Vite))).Message);
        Assert.DoesNotContain(FauxObs.MotDePasse, o.Recu.ToString());
        Assert.Contains("\"eventSubscriptions\":0", o.Recu.ToString());
    }

    [Fact]
    public async Task RefusDeConnexionDitsClairement()
    {
        using var o = new FauxObs();
        await using (var x = Relier(o, "faux")) Assert.Contains("refuse ce mot de passe", (await Assert.ThrowsAsync<Echec>(() => x.Etat(Vite))).Message);
        await using (var x = Relier(o, "")) Assert.Contains("demande un mot de passe", (await Assert.ThrowsAsync<Echec>(() => x.Etat(Vite))).Message);
        using var libre = new FauxObs { Protege = false };
        await using (var x = Relier(libre, "")) Assert.StartsWith("Connecté", await x.Etat(Vite));
        await using (var x = new Obs()) { x.Regler(FauxObs.PortLibre(), ""); Assert.Contains("ne répond pas", (await Assert.ThrowsAsync<Echec>(() => x.Etat(Vite))).Message); }
    }

    /// <summary>Rejouer une bascule couperait l'enregistrement que l'on vient de lancer.</summary>
    [Fact]
    public async Task ObsRouvertUneSeuleBascule()
    {
        var o = new FauxObs();
        await using var x = Relier(o);
        await x.Etat(Vite);
        o.Dispose();
        using var neuf = new FauxObs(o.Port);
        Assert.Equal("Enregistrement démarré", await x.Executer("enregistrer", "", Vite));
        Assert.Equal(["ToggleRecord"], neuf.Requetes);
        // OBS se fige après avoir reçu la commande : on abandonne, sans la renvoyer.
        neuf.Muette = true;
        using var court = new CancellationTokenSource(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => x.Executer("enregistrer", "", court.Token));
        neuf.Muette = false;
        Assert.DoesNotContain("ToggleRecord", neuf.Requetes.Skip(2));
        Assert.StartsWith("Connecté", await x.Etat(Vite));
    }

    // ---------- Le pont, avec le vrai programme ----------

    private static int[] Programmes() => [.. Process.GetProcessesByName("KeyBrad.Extension").Where(p => { try { return p.MainModule?.FileName == PontExtensions.Programme; } catch { return false; } }).Select(p => p.Id)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // comme le ferait un KeyBrad administrateur : par le Bureau de Windows
    public async Task VraiProgrammeRelieEtArrete(bool parLeBureau)
    {
        using var o = new FauxObs();
        var lanceur = new LanceurWindows { ParLeBureau = parLeBureau };
        var pid = 0;
        using (var pont = new PontExtensions(id => (o.Port, FauxObs.MotDePasse), (id, tube) => lanceur.Ouvrir(PontExtensions.Programme, $"{id} {tube}"),
            p => { pid = p; return PontExtensions.EstLaNotre(p); }))
        {
            Assert.Equal("Connecté à OBS 33.0.3", await pont.Etat("obs"));
            Assert.Equal("Scène « Pause »", await pont.Executer("obs", "scene", "Pause"));
            Assert.Equal(["Jeu", "Pause"], await pont.Choix("obs", "scene"));
            Assert.Contains("« Absente »", (await Assert.ThrowsAsync<ExtensionEnEchec>(() => pont.Executer("obs", "scene", "Absente"))).Message);
            // Son programme disparaît : le prochain appui le relance.
            var avant = pid;
            using (var p = Process.GetProcessById(avant)) { p.Kill(); p.WaitForExit(); }
            Assert.Equal("« Micro » coupé", await pont.Executer("obs", "muet", "Micro"));
            Assert.NotEqual(avant, pid);
        }
        // Sans ouvrir le processus : il peut s'arrêter entre le moment où on le voit et celui où on l'ouvre.
        for (var i = 0; i < 50 && Programmes().Contains(pid); i++) await Task.Delay(100);
        Assert.DoesNotContain(pid, Programmes());
    }

    /// <summary>Deux touches frappées ensemble, en administrateur : une fois sur vingt, l'une échouait.</summary>
    [Fact]
    public async Task LancementsSimultanesParLeBureau()
    {
        var l = new LanceurWindows { ParLeBureau = true };
        for (var i = 0; i < 12; i++)
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(() => l.Ouvrir(PontExtensions.Programme, "aucune x"), TaskCreationOptions.LongRunning)));
    }

    [Fact]
    public async Task RienSansAccordNiPourUnAutreProgramme()
    {
        var lances = 0;
        using (var pont = new PontExtensions(_ => null, (_, _) => lances++))
        {
            Assert.Contains("n'est pas activée", (await Assert.ThrowsAsync<ExtensionEnEchec>(() => pont.Executer("obs", "direct", ""))).Message);
            Assert.Contains("n'a pas cette extension", (await Assert.ThrowsAsync<ExtensionEnEchec>(() => pont.Executer("autre", "x", ""))).Message);
        }
        Assert.Equal(0, lances);
        // Un autre programme de la session prend le tube : il ne reçoit rien, surtout pas le mot de passe.
        var lu = new TaskCompletionSource<string?>();
        using var vole = new PontExtensions(_ => (1, "secret"), (_, tube) => Task.Run(async () =>
        {
            await using var c = new System.IO.Pipes.NamedPipeClientStream(".", tube, System.IO.Pipes.PipeDirection.InOut);
            await c.ConnectAsync(2000);
            try { using var l = new StreamReader(c); lu.SetResult(await l.ReadLineAsync()); } catch (IOException) { lu.SetResult(null); }
        }));
        Assert.Contains("ne répond pas", (await Assert.ThrowsAsync<ExtensionEnEchec>(() => vole.Etat("obs"))).Message);
        Assert.Null(await lu.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    /// <summary>L'extension ne doit rien contenir qui lise un clavier ou appuie sur des touches.</summary>
    [Fact]
    public void ExtensionSansAccesAuClavier() =>
        Assert.DoesNotContain(typeof(Obs).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("KeyBrad") || a.Name.Contains("Presentation") || a.Name.Contains("Forms"));

    [Fact]
    public void ToutesLesCommandesAnnonceesExistent()
    {
        Assert.All(Extensions.Toutes, x =>
        {
            // Une extension locale vit dans KeyBrad : aucun programme à part ne la connaît.
            Assert.Equal(!x.Locale, Program.Creer(x.Id) is not null);
            Assert.NotEmpty(x.Acces);
            Assert.Equal(x.Commandes.Count, x.Commandes.Select(c => c.Id).Distinct().Count());
        });
        Assert.Null(Program.Creer("autre"));
    }

    // ---------- Moteur, réglages, presets ----------

    private sealed class FauxPont : IPont
    {
        public List<string> Vus { get; } = [];
        public Func<Task<string>> Repond = () => Task.FromResult("Enregistrement démarré");
        public Task<string> Executer(string x, string c, string v) { Vus.Add($"{x}/{c}/{v}"); return Repond(); }
    }

    [Fact]
    public async Task LeMoteurTransmetEtRaconte()
    {
        var pont = new FauxPont();
        using var m = new Moteur(new TouchesTenues(new FausseSortie()), new FauxMixeur(), new FauxLanceur()) { DureeAppuiMs = 5, Extensions = pont };
        var traces = new ConcurrentQueue<Core.Trace>();
        m.Trace += traces.Enqueue;
        async Task Appuyer(string t) { var n = traces.Count; await m.Essayer(t, new Affectation { Etapes = [new EtapeExtension { Extension = "obs", Commande = "enregistrer" }] }, t); for (var i = 0; i < 200 && traces.Count == n; i++) await Task.Delay(10); }
        await Appuyer("A");
        Assert.Equal(["obs/enregistrer/"], pont.Vus);
        Assert.Equal(("Enregistrement démarré", false), (traces.Last().Texte, traces.Last().Erreur));
        pont.Repond = () => throw new ExtensionEnEchec("OBS ne répond pas");
        await Appuyer("Z");
        Assert.True(traces.Last().Erreur);
        Assert.EndsWith("OBS ne répond pas", traces.Last().Texte);
        // Une application figée ne retient pas la fermeture de KeyBrad.
        pont.Repond = () => new TaskCompletionSource<string>().Task;
        m.Enfoncer("E", new Affectation { Etapes = [new EtapeExtension { Extension = "obs", Commande = "direct" }] }, "E");
        await Task.Delay(50);
        var t = Stopwatch.StartNew();
        m.ToutRelacher();
        Assert.True(t.ElapsedMilliseconds < 400);
    }

    [Fact]
    public void ReglagesGardesMotDePasseChiffre()
    {
        var d = Directory.CreateTempSubdirectory("keybrad-ext").FullName;
        try
        {
            var s = new Stockage(d);
            var r = s.Lire();
            r.Extensions["obs"] = new() { Active = true, Port = 4456, Secret = Secrets.Fermer("motdepasse-clair") };
            r.Profils[0].Touches["L1"] = new Affectation { Etapes = [new EtapeExtension { Extension = "obs", Commande = "scene", Valeur = "Jeu" }] };
            s.Ecrire(r);
            Assert.DoesNotContain("motdepasse-clair", string.Concat(Directory.GetFiles(d).Select(File.ReadAllText)));
            var lu = new Stockage(d).Lire();
            Assert.Equal((true, 4456, "motdepasse-clair"), (lu.Extensions["obs"].Active, lu.Extensions["obs"].Port, Secrets.Ouvrir(lu.Extensions["obs"].Secret)));
            Assert.Equal("Scène « Jeu »", lu.Profils[0].Touches["L1"].Etapes[0].Resume);
        }
        finally { Directory.Delete(d, true); }
        Assert.Equal("", Secrets.Ouvrir("n'importe quoi"));
        Assert.Equal("", Secrets.Ouvrir(Convert.ToBase64String(new byte[40])));
    }

    [Fact]
    public void UnPresetNeDecideRienPourUneExtension()
    {
        var p = new Profil { Nom = "Direct", Touches = { ["L1"] = new() { Etapes = [new EtapeExtension { Extension = "obs", Commande = "direct" }, new EtapeTexte { Texte = "ok" }] }, ["L2"] = new() { Etapes = [new EtapeExtension { Extension = "obs", Commande = "scene", Valeur = "Chez moi" }] } } };
        var fiche = new FicheClavier { Plan = PlanClavier.Compact.Id };
        var partage = Presets.Creer(p, fiche, "FR", "Direct", "", false, out var ecartees);
        Assert.Equal(2, ecartees);
        Assert.DoesNotContain(partage.Touches.Values.SelectMany(a => a.Etapes), e => e is EtapeExtension);
        // Pour soi : gardées, mais en rouge et à accepter une à une à l'import.
        var pourMoi = Presets.Analyser(Stockage.Serialiser(Presets.Creer(p, fiche, "FR", "Direct", "", true, out _)));
        Assert.Equal(2, pourMoi.Touches.Values.SelectMany(a => a.Etapes).Count(e => e is EtapeExtension && Presets.Evaluer(e) == Risque.Execute));
        Assert.DoesNotContain(Presets.AnalyserEnLigne(Stockage.Serialiser(pourMoi)).Touches.Values.SelectMany(a => a.Etapes), e => e is EtapeExtension);
        pourMoi.Touches["L1"].Etapes[0] = new EtapeExtension { Extension = "inconnue", Commande = "x" };
        Assert.Single(Presets.Analyser(Stockage.Serialiser(pourMoi)).Touches["L1"].Etapes);
    }
}
