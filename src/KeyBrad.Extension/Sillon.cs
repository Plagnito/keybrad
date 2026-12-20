using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KeyBrad.Relais;

/// <summary>
/// Sillon, par la télécommande qu'il offre déjà au téléphone. Toujours sur cet ordinateur : l'adresse n'est pas réglable.
/// Son serveur range la commande dans une file, et sa fenêtre l'exécute : sans fenêtre, rien ne jouerait.
/// </summary>
public sealed class Sillon : IApplication
{
    /// <summary>La télécommande de Sillon n'en prend pas davantage.</summary>
    internal const int TitresMax = 500;
    /// <summary>Une touche réglée dans une langue doit marcher dans l'autre.</summary>
    private static bool EstAimes(string? nom) => nom is "Titres likés" or "Liked tracks";
    /// <summary>Du silence au maximum, le curseur de Sillon couvre 40 dB.</summary>
    private const double Dynamique = 40, Cran = .1;
    /// <summary>Le temps que sa fenêtre obéisse et raconte ce qu'elle joue.</summary>
    internal static TimeSpan Effet { get; set; } = TimeSpan.FromSeconds(1.5);

    // Ni relais, ni redirection : une réponse ne peut pas nous envoyer ailleurs.
    private readonly HttpClient _web = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { MaxResponseContentBufferSize = 64 << 20 };
    private Dictionary<string, string> _titres = [];
    private string _adresse = "";

    public Sillon() => Regler(8765, "");
    public void Regler(int port, string secret) => _adresse = $"http://127.0.0.1:{(port is > 0 and < 65536 ? port : 8765)}";

    private sealed record Lecteur(bool Ouvert, string Titre, bool Joue, double? Volume);

    public async Task<string> Etat(CancellationToken arret)
    {
        var p = await Demander("/api/ping", null, arret);
        if ((string?)p["name"] is not ("Sillon" or "Echo Music")) throw new Echec(Tr("un autre programme que Sillon répond sur ce port"));
        return TrF($"Connecté à Sillon {(string?)p["version"]}") + ((await Lire(arret)).Ouvert ? "" : Tr(", mais sa fenêtre est fermée : ouvrez-la pour écouter"));
    }

    public async Task<string> Executer(string commande, string valeur, CancellationToken arret)
    {
        var avant = await Lire(arret);
        if (!avant.Ouvert) throw new Echec(Tr("la fenêtre de Sillon est fermée, rien ne peut jouer. Ouvrez-la, puis réessayez"));
        switch (commande)
        {
            case "lecture":
            {
                var a = await Envoyer(new() { ["action"] = "toggle" }, x => x.Joue != avant.Joue, arret);
                // Une radio ne change pas cet état : on ne prétend pas savoir.
                return a.Joue == avant.Joue ? Tr("Lecture ou pause") : a.Joue ? Tr("Lecture") + await Nommer(a, arret) : "Pause";
            }
            case "suivant" or "precedent":
            {
                var a = await Envoyer(new() { ["action"] = commande == "suivant" ? "next" : "prev" }, x => x.Titre != avant.Titre, arret);
                return (commande == "suivant" ? Tr("Titre suivant") : Tr("Titre précédent")) + (a.Titre == avant.Titre ? "" : await Nommer(a, arret));
            }
            case "plus" or "moins":
            {
                if (avant.Volume is not { } v) throw new Echec(Tr("Sillon n'a pas dit son volume"));
                var (gain, pourcent) = Regler(v, commande == "plus" ? Cran : -Cran);
                // Au-delà du maximum (son amplifié dans Sillon), la télécommande le ramènerait en arrière.
                if (gain is { } g) await Envoyer(new() { ["action"] = "volume", ["volume"] = g }, null, arret);
                return TrF($"Volume de Sillon : {pourcent} %");
            }
            case "aimer":
            {
                if (avant.Titre == "") throw new Echec(Tr("Sillon ne joue aucun titre"));
                var oui = (bool?)(await Demander("/api/likes/" + Uri.EscapeDataString(avant.Titre), [], arret))["liked"] == true;
                return (oui ? Tr("Ajouté aux titres likés") : Tr("Retiré des titres likés")) + await Nommer(avant, arret);
            }
            case "playlist" or "melanger":
            {
                if (valeur == "") throw new Echec(Tr("aucune playlist choisie"));
                var ids = await Titres(valeur, arret);
                if (ids.Length == 0) throw new Echec(TrF($"la playlist « {valeur} » est vide"));
                if (commande == "melanger") Random.Shared.Shuffle(ids);
                await Envoyer(new() { ["action"] = "playlist", ["ids"] = new JsonArray([.. ids.Take(TitresMax).Select(i => (JsonNode)i)]), ["index"] = 0, ["source"] = valeur }, null, arret);
                return TrF($"Playlist « {valeur} »") + (commande == "melanger" ? Tr(" au hasard") : "");
            }
            case "radio":
            {
                if (valeur == "") throw new Echec(Tr("aucune radio choisie"));
                var id = (await Liste("/api/radios", "radios", arret)).FirstOrDefault(r => (string?)r["nom"] == valeur)?["id"] ?? throw new Echec(TrF($"Sillon n'a pas de radio « {valeur} »"));
                await Envoyer(new() { ["action"] = "radio", ["radioId"] = (string?)id }, null, arret);
                return TrF($"Radio « {valeur} »");
            }
            default: throw new Echec(Tr("commande inconnue de cette extension"));
        }
    }

    public async Task<IReadOnlyList<string>> Choix(string commande, CancellationToken arret) => commande switch
    {
        "playlist" or "melanger" => [Tr("Titres likés"), .. (await Liste("/api/playlists", "playlists", arret)).Select(p => (string?)p["name"] ?? "").Where(n => n != "" && !EstAimes(n)).Distinct()],
        "radio" => [.. (await Liste("/api/radios", "radios", arret)).Select(r => (string?)r["nom"] ?? "").Where(n => n != "").Distinct()],
        _ => [],
    };

    /// <summary>Un cran de plus ou de moins sur le curseur, qui n'est pas le volume lui-même.</summary>
    internal static (double? Gain, int Pourcent) Regler(double gain, double cran)
    {
        if (gain >= 1 && cran > 0) return (null, 100);
        var place = gain >= 1 ? 1 : gain <= 0 ? 0 : Math.Max(0, 1 + 20 * Math.Log10(gain) / Dynamique);
        place = Math.Clamp(Math.Round((place + cran) * 20) / 20, 0, 1);
        return (place <= 0 ? 0 : Math.Pow(10, (place - 1) * Dynamique / 20), (int)Math.Round(place * 100));
    }

    private async Task<string[]> Titres(string playlist, CancellationToken arret)
    {
        var r = EstAimes(playlist) ? (await Demander("/api/likes", null, arret))["likes"]
            : (await Liste("/api/playlists", "playlists", arret)).FirstOrDefault(p => (string?)p["name"] == playlist) is { } p ? p["trackIds"]
            : throw new Echec(TrF($"Sillon n'a pas de playlist « {playlist} »"));
        return [.. (r as JsonArray ?? []).Select(x => (string?)x).OfType<string>()];
    }

    /// <summary>« : Titre, Artiste », ou rien si Sillon ne sait pas : le nom n'est qu'un confort.</summary>
    private async Task<string> Nommer(Lecteur l, CancellationToken arret)
    {
        if (l.Titre == "") return "";
        if (!_titres.ContainsKey(l.Titre))
            try { _titres = (await Liste("/api/library", "tracks", arret)).GroupBy(t => (string?)t["id"] ?? "").ToDictionary(g => g.Key, g => Nom(g.First())); }
            catch (Echec) { return ""; }
        return _titres.GetValueOrDefault(l.Titre) is { Length: > 0 } n ? Tr(" : ") + n : "";
        static string Nom(JsonObject t) => (string?)t["title"] + ((string?)t["artist"] is { Length: > 0 } a ? ", " + a : "");
    }

    // ---------- La télécommande ----------

    private async Task<Lecteur> Lire(CancellationToken arret)
    {
        var r = await Demander("/api/remote/state", null, arret);
        var e = r["etat"] as JsonObject;
        return new((bool?)r["vivant"] == true && e is not null, (string?)e?["trackId"] ?? "", (bool?)e?["playing"] == true, (double?)e?["volume"]);
    }

    /// <param name="visible">À quoi reconnaître que c'est fait ; null : ne pas attendre.</param>
    private async Task<Lecteur> Envoyer(JsonObject commande, Func<Lecteur, bool>? visible, CancellationToken arret)
    {
        await Demander("/api/remote/cmd", commande, arret);
        var l = await Lire(arret);
        if (visible is null) return l;
        for (var fin = Environment.TickCount64 + (long)Effet.TotalMilliseconds; !visible(l) && Environment.TickCount64 < fin; l = await Lire(arret)) await Task.Delay(60, arret);
        return l;
    }

    private async Task<IEnumerable<JsonObject>> Liste(string chemin, string champ, CancellationToken arret) =>
        ((await Demander(chemin, null, arret))[champ] as JsonArray ?? []).OfType<JsonObject>();

    private async Task<JsonObject> Demander(string chemin, JsonObject? corps, CancellationToken arret)
    {
        try
        {
            using var r = corps is null ? await _web.GetAsync(_adresse + chemin, arret)
                : await _web.PostAsync(_adresse + chemin, new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json"), arret);
            if (r.StatusCode == HttpStatusCode.NotFound) throw new Echec(Tr("ce Sillon ne connaît pas cette demande. Mettez-le à jour"));
            if (!r.IsSuccessStatusCode) throw new Echec(TrF($"Sillon a refusé (erreur {(int)r.StatusCode})"));
            return JsonNode.Parse(await r.Content.ReadAsStringAsync(arret)) as JsonObject ?? throw new Echec(Tr("un autre programme que Sillon répond sur ce port"));
        }
        catch (HttpRequestException) { throw new Echec(Tr("Sillon ne répond pas. Ouvrez-le, puis réessayez")); }
        catch (JsonException) { throw new Echec(Tr("un autre programme que Sillon répond sur ce port")); }
    }

    public ValueTask DisposeAsync() { _web.Dispose(); return ValueTask.CompletedTask; }
}
