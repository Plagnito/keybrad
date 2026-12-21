using System.Text.Json;
using System.Text.RegularExpressions;

namespace KeyBrad.Core;

/// <summary>Un preset tel que le catalogue en ligne le présente, avant de l'avoir téléchargé.</summary>
public sealed class FichePreset
{
    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Description { get; set; } = "";
    public string Auteur { get; set; } = "";
    public bool Officiel { get; set; }
    /// <summary>Jeu pour lequel il est fait, s'il y en a un.</summary>
    public string Jeu { get; set; } = "";
    public string CategorieNom { get; set; } = "";
    public string TailleNom { get; set; } = "";
    public string LettresNom { get; set; } = "";
    public string MajLe { get; set; } = "";
    /// <summary>Touches réglées, avec leur couleur.</summary>
    public Dictionary<string, string> Touches { get; set; } = [];
    public int ARegarder { get; set; }
    public int Installs { get; set; }
    public double Rating { get; set; }
    public int RatingCount { get; set; }

    /// <summary>Touches que ce clavier n'a pas.</summary>
    public int Absentes(PlanClavier plan) => Touches.Keys.Count(id => plan.Touche(id) is not { Muette: false });
}

/// <summary>
/// Presets partagés sur plagnito.com. Rien n'est envoyé, hormis la demande elle-même : recherche et filtres se
/// font ici. Ce qui arrive est traité comme un fichier venu d'un inconnu.
/// </summary>
public sealed partial class Catalogue(HttpClient http, Uri? adresse = null)
{
    public static Uri Adresse { get; set; } = new("https://plagnito.com/");
    private readonly Uri _racine = adresse ?? Adresse;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,58}$")] private static partial Regex Identifiant();

    public static HttpClient Client(string version)
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8L << 20 };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("KeyBrad/" + version);
        return h;
    }

    /// <summary>Page du catalogue, dans le navigateur, dans la langue de KeyBrad.</summary>
    public static Uri Page(string ancre = "") => PagePour(Langue.Code, ancre);

    public static Uri PagePour(string langue, string ancre = "") => new(Adresse, (langue == "en" ? "en/keybrad/presets" : "marketplace?app=keybrad") + ancre);

    private Uri Api(string fin) => new(_racine, "api/marketplace/keybrad/" + fin);

    private async Task<string> Lire(string fin, CancellationToken arret)
    {
        try
        {
            using var r = await http.GetAsync(Api(fin + (Langue.Code == "en" ? "?lang=en" : "")), arret);
            if (r.StatusCode == System.Net.HttpStatusCode.NotFound) throw new PresetInvalide(Tr("Il n'est plus dans le catalogue."));
            r.EnsureSuccessStatusCode();
            return await r.Content.ReadAsStringAsync(arret);
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !arret.IsCancellationRequested)
        {
            throw new PresetInvalide(Tr("Le catalogue ne répond pas. Vérifiez la connexion à Internet, puis réessayez."));
        }
    }

    public async Task<IReadOnlyList<FichePreset>> Presets(CancellationToken arret = default) =>
        await Liste<FichePreset>("presets", f => Identifiant().IsMatch(f.Id) && f.Nom != "" && f.Touches is { Count: > 0 }, arret);

    private async Task<IReadOnlyList<T>> Liste<T>(string quoi, Func<T, bool> bonne, CancellationToken arret)
    {
        var json = await Lire(quoi, arret);
        try
        {
            using var d = JsonDocument.Parse(json);
            return [.. d.RootElement.GetProperty(quoi).EnumerateArray().Select(e => Stockage.Deserialiser<T>(e.GetRawText())).Where(bonne)];
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PresetInvalide(Tr("Le catalogue a répondu quelque chose d'inattendu. Réessayez plus tard."));
        }
    }

    public async Task<Preset> Prendre(FichePreset f, CancellationToken arret = default)
    {
        if (!Identifiant().IsMatch(f.Id)) throw new PresetInvalide(Tr("Ce preset est introuvable."));
        return KeyBrad.Core.Presets.AnalyserEnLigne(await Lire($"presets/{f.Id}/preset", arret));
    }

    /// <summary>Par son seul identifiant, pour un lien du site.</summary>
    public Task<Preset> PrendrePreset(string id, CancellationToken arret = default) => Prendre(new FichePreset { Id = id }, arret);

    /// <summary>Compte une installation, pour le tri par popularité. Sans importance si cela échoue.</summary>
    public Task Compter(FichePreset f) => Compter($"presets/{f.Id}/installed");
    private async Task Compter(string fin)
    {
        try { using var _ = await http.PostAsync(Api(fin), null); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
    }
}
