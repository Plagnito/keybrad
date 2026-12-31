using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyBrad.Core;

/// <summary>Réglages en JSON local : écriture dans un fichier temporaire, puis remplacement.</summary>
public sealed class Stockage(string dossier)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowOutOfOrderMetadataProperties = true,
        Converters = { new JsonStringEnumConverter() },
    };
    private readonly object _verrou = new();

    public string Dossier { get; } = dossier;
    public string Fichier => Path.Combine(Dossier, "reglages.json");
    private string Secours => Fichier + ".bak";

    /// <summary>Renseigné si le fichier principal était illisible, pour le dire à l'écran.</summary>
    public string? Avertissement { get; private set; }

    public static string DossierParDefaut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyBrad");
    /// <summary>Emplacement d'avant le changement de nom.</summary>
    public static string AncienDossier =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pupitre");

    /// <summary>
    /// Premier lancement sous le nouveau nom : copie les anciens réglages, sans y toucher. Ne fait rien
    /// si des réglages existent déjà. Vrai s'ils viennent d'être repris.
    /// </summary>
    public bool Reprendre(string ancien)
    {
        var source = new Stockage(ancien);
        if (File.Exists(Fichier) || File.Exists(Secours)) return false;
        if (new[] { source.Fichier, source.Secours }.FirstOrDefault(f => Essayer(f) is not null) is not { } f) return false;
        EcrireTexte(File.ReadAllText(f));
        return true;
    }

    /// <summary>Vrai une seule fois, si des réglages datent d'avant le nom PlagniDeck. Le dossier, lui, ne change pas de nom.</summary>
    public bool AnnoncerLeNom()
    {
        var temoin = Path.Combine(Dossier, "plagnideck.txt");
        if (File.Exists(temoin)) return false;
        var avant = File.Exists(Fichier) || File.Exists(Secours);
        Directory.CreateDirectory(Dossier);
        File.WriteAllText(temoin, "");
        return avant;
    }

    public Reglages Lire()
    {
        Avertissement = null;
        if (!File.Exists(Fichier) && !File.Exists(Secours)) return Reglages.Initiaux();
        if (Essayer(Fichier) is { } r) return r;

        // Jamais d'écrasement silencieux : l'original illisible est gardé à côté.
        if (File.Exists(Fichier))
            File.Copy(Fichier, Path.Combine(Dossier, $"reglages.illisible-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);
        if (Essayer(Secours) is { } s)
        {
            Avertissement = Tr("Le fichier de réglages était abîmé : la sauvegarde précédente a été reprise.");
            return s;
        }
        Avertissement = Tr("Le fichier de réglages était illisible : il a été mis de côté et PlagniDeck repart de zéro.");
        return Reglages.Initiaux();
    }

    private static Reglages? Essayer(string chemin)
    {
        try { return Deserialiser(File.ReadAllText(chemin)); }
        catch (Exception e) when (e is IOException or JsonException or NotSupportedException or UnauthorizedAccessException) { return null; }
    }

    public static string Serialiser(Reglages r) => JsonSerializer.Serialize(r, Options);
    public static Reglages? Deserialiser(string json) => JsonSerializer.Deserialize<Reglages>(json, Options)?.Reparer();
    public static Affectation Copier(Affectation a) =>
        JsonSerializer.Deserialize<Affectation>(JsonSerializer.Serialize(a, Options), Options)!;

    public static string Serialiser(DessinClavier d) => JsonSerializer.Serialize(d, Options);
    public static T Deserialiser<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
    public static DessinClavier Copier(DessinClavier d) => Deserialiser<DessinClavier>(Serialiser(d));

    public static string Serialiser(Logiciel e) => JsonSerializer.Serialize(e, Options);
    public static string Serialiser(Preset p) => JsonSerializer.Serialize(p, Options);
    internal static Preset? DeserialiserPreset(string json) => JsonSerializer.Deserialize<Preset>(json, Options);

    public void Ecrire(Reglages r) => EcrireTexte(Serialiser(r));

    public void EcrireTexte(string json)
    {
        lock (_verrou)
        {
            Directory.CreateDirectory(Dossier);
            var tmp = Fichier + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var w = new StreamWriter(f))
            {
                w.Write(json);
                w.Flush();
                f.Flush(true);
            }
            if (File.Exists(Fichier)) File.Replace(tmp, Fichier, Secours, true);
            else File.Move(tmp, Fichier);
        }
    }
}
