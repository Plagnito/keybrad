using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace KeyBrad.Relais;

/// <summary>
/// OBS Studio, par son serveur WebSocket (protocole 5, fourni avec OBS depuis la version 28). Toujours sur cet
/// ordinateur : l'adresse n'est pas réglable. Aucun événement n'est demandé, OBS ne fait que répondre.
/// </summary>
public sealed class Obs : IApplication
{
    private const int MotDePasseRefuse = 4009, Introuvable = 600, PasLance = 501, EtatInvalide = 604, TailleMax = 8 << 20;
    private ClientWebSocket? _lien;
    private int _port = 4455, _numero;
    private string _secret = "", _version = "";

    private sealed class Refus(int code, string message) : Exception(message) { public int Code => code; }

    public void Regler(int port, string secret)
    {
        (_port, _secret) = (port is > 0 and < 65536 ? port : 4455, secret);
        Fermer();
    }

    public async Task<string> Etat(CancellationToken arret)
    {
        await Reveiller(arret);
        var v = await Demander("GetVersion", null, arret);
        return TrF($"Connecté à OBS {(string?)v["obsVersion"] ?? _version}");
    }

    public async Task<string> Executer(string commande, string valeur, CancellationToken arret)
    {
        async Task<bool> Actif(string requete) => (bool?)(await Demander(requete, null, arret))["outputActive"] ?? false;
        await Reveiller(arret);
        try
        {
            switch (commande)
            {
                case "scene":
                    await Demander("SetCurrentProgramScene", new() { ["sceneName"] = Choisi(valeur, Tr("aucune scène choisie")) }, arret);
                    return TrF($"Scène « {valeur} »");
                case "muet":
                    var m = await Demander("ToggleInputMute", new() { ["inputName"] = Choisi(valeur, Tr("aucune source audio choisie")) }, arret);
                    return TrF($"« {valeur} » {((bool?)m["inputMuted"] == true ? Tr("coupé") : Tr("rouvert"))}");
                case "enregistrer": return await Actif("ToggleRecord") ? Tr("Enregistrement démarré") : Tr("Enregistrement arrêté");
                case "pause":
                    await Demander("ToggleRecordPause", null, arret);
                    return (bool?)(await Demander("GetRecordStatus", null, arret))["outputPaused"] == true ? Tr("Enregistrement en pause") : Tr("Enregistrement repris");
                case "direct": return await Actif("ToggleStream") ? Tr("Direct démarré") : Tr("Direct arrêté");
                case "camera": return await Actif("ToggleVirtualCam") ? Tr("Caméra virtuelle démarrée") : Tr("Caméra virtuelle arrêtée");
                case "replay":
                    await Demander("SaveReplayBuffer", null, arret);
                    return Tr("Derniers instants enregistrés");
                default: throw new Echec(Tr("commande inconnue de cette extension"));
            }
        }
        catch (Refus e)
        {
            throw new Echec(e.Code switch
            {
                Introuvable => TrF($"OBS n'a pas de {(commande == "scene" ? Tr("scène") : "source")} « {valeur} »"),
                PasLance or EtatInvalide when commande == "replay" => Tr("démarrez d'abord le tampon de relecture dans OBS"),
                PasLance when commande == "pause" => Tr("aucun enregistrement en cours"),
                _ => Tr("OBS a refusé : ") + e.Message,
            });
        }
    }

    public async Task<IReadOnlyList<string>> Choix(string commande, CancellationToken arret)
    {
        await Reveiller(arret);
        try
        {
            if (commande == "scene")
                // OBS donne la dernière scène d'abord ; sa fenêtre les montre dans l'autre sens.
                return [.. Liste(await Demander("GetSceneList", null, arret), "scenes", "sceneName").Reverse()];
            if (commande != "muet") return [];
            var audio = new List<string>();
            foreach (var nom in Liste(await Demander("GetInputList", null, arret), "inputs", "inputName"))
                try { await Demander("GetInputMute", new() { ["inputName"] = nom }, arret); audio.Add(nom); }
                catch (Refus) { /* cette source n'a pas de son */ }
            return audio;
        }
        catch (Refus e) { throw new Echec(Tr("OBS a refusé : ") + e.Message); }
    }

    private static string Choisi(string valeur, string sinon) => valeur != "" ? valeur : throw new Echec(sinon);
    private static IEnumerable<string> Liste(JsonObject r, string liste, string champ) =>
        (r[liste] as JsonArray ?? []).Select(x => (string?)x?[champ] ?? "").Where(x => x != "");

    // ---------- Le protocole ----------

    private async Task<JsonObject> Demander(string requete, JsonObject? donnees, CancellationToken arret)
    {
        try { return await Envoyer(requete, donnees, arret); }
        catch (WebSocketException) { Fermer(); throw new Echec(Tr("OBS a coupé la connexion")); }
        // Une réponse en retard ne doit pas être prise pour celle de la demande suivante.
        catch (Exception e) when (e is not Refus) { Fermer(); throw; }
    }

    /// <summary>OBS a pu être fermé puis rouvert : on le découvre par une question sans effet, car rejouer une commande pourrait couper ce qu'elle vient de lancer.</summary>
    private async Task Reveiller(CancellationToken arret)
    {
        if (_lien is null) return;
        try { await Envoyer("GetVersion", null, arret); }
        catch (WebSocketException) { Fermer(); }
        catch { Fermer(); throw; }
    }

    private async Task<JsonObject> Envoyer(string requete, JsonObject? donnees, CancellationToken arret)
    {
        var lien = _lien ?? await Connecter(arret);
        var id = (++_numero).ToString();
        var d = new JsonObject { ["requestType"] = requete, ["requestId"] = id };
        if (donnees is not null) d["requestData"] = donnees.DeepClone();
        await Ecrire(lien, 6, d, arret);
        while (true)
        {
            var (op, r) = await Lire(lien, arret);
            if (op != 7 || (string?)r["requestId"] != id) continue;
            var etat = r["requestStatus"];
            if ((bool?)etat?["result"] != true) throw new Refus((int?)etat?["code"] ?? 0, (string?)etat?["comment"] ?? Tr("raison inconnue"));
            return r["responseData"] as JsonObject ?? [];
        }
    }

    private async Task<ClientWebSocket> Connecter(CancellationToken arret)
    {
        var lien = new ClientWebSocket();
        lien.Options.AddSubProtocol("obswebsocket.json");
        lien.Options.Proxy = null;
        try
        {
            try { await lien.ConnectAsync(new Uri($"ws://127.0.0.1:{_port}"), arret); }
            catch (WebSocketException) { throw new Echec(Tr("OBS ne répond pas. Ouvrez-le, puis vérifiez son serveur WebSocket (menu Outils d'OBS)")); }
            try
            {
                var (op, bonjour) = await Lire(lien, arret);
                if (op != 0) throw new Echec(Tr("ce programme ne répond pas comme OBS"));
                var moi = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
                if (bonjour["authentication"] is JsonObject a)
                {
                    if (_secret == "") throw new Echec(Tr("OBS demande un mot de passe. Écrivez-le dans la fenêtre des extensions"));
                    moi["authentication"] = Preuve(_secret, (string?)a["salt"] ?? "", (string?)a["challenge"] ?? "");
                }
                await Ecrire(lien, 1, moi, arret);
                (op, _) = await Lire(lien, arret);
                if (op != 2) throw new Echec(Tr("ce programme ne répond pas comme OBS"));
                _version = (string?)bonjour["obsWebSocketVersion"] ?? "";
            }
            catch (WebSocketException) { throw new Echec((int?)lien.CloseStatus == MotDePasseRefuse ? Tr("OBS refuse ce mot de passe") : Tr("OBS a refusé la connexion")); }
            return _lien = lien;
        }
        catch { lien.Dispose(); throw; }
    }

    /// <summary>Le mot de passe ne part jamais : seulement la preuve qu'on le connaît, valable pour cette connexion.</summary>
    internal static string Preuve(string secret, string sel, string defi)
    {
        static string H(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
        return H(H(secret + sel) + defi);
    }

    private static Task Ecrire(ClientWebSocket lien, int op, JsonObject d, CancellationToken arret) =>
        lien.SendAsync(Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = d }.ToJsonString()), WebSocketMessageType.Text, true, arret);

    private static async Task<(int Op, JsonObject D)> Lire(ClientWebSocket lien, CancellationToken arret)
    {
        using var recu = new MemoryStream();
        var tampon = new byte[16384];
        while (true)
        {
            var r = await lien.ReceiveAsync(tampon, arret);
            if (r.MessageType == WebSocketMessageType.Close) throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely);
            recu.Write(tampon, 0, r.Count);
            if (recu.Length > TailleMax) throw new Echec(Tr("OBS répond trop de choses"));
            if (r.EndOfMessage) break;
        }
        var m = JsonNode.Parse(recu.ToArray())!.AsObject();
        return ((int?)m["op"] ?? -1, m["d"] as JsonObject ?? []);
    }

    private void Fermer() { _lien?.Dispose(); _lien = null; }
    public ValueTask DisposeAsync() { Fermer(); return ValueTask.CompletedTask; }
}
