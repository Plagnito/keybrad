using System.Globalization;
using System.Text.Json;

// Compilé aussi dans KeyBrad.Extension, qui ne dépend volontairement pas de KeyBrad.Core.
#if RELAIS
namespace KeyBrad.Relais;
#else
namespace KeyBrad.Core;
#endif

/// <summary>
/// Français ou anglais. Le texte français du code sert de clé : « en.json » donne l'anglais, et un texte oublié
/// reste en français plutôt que vide. Choisie une fois au démarrage, avant toute liste de textes.
/// </summary>
public static class Langue
{
    private static readonly Dictionary<string, string> Aucune = [];
    private static Dictionary<string, string> _textes = Aucune;

    public static string Code { get; private set; } = "fr";

    /// <summary>« fr », « en », ou autre chose pour suivre Windows : français s'il l'est, anglais sinon.</summary>
    public static void Choisir(string? choix)
    {
        Code = Pour(choix);
        _textes = Code == "en" ? Anglais() : Aucune;
    }

    /// <summary>La langue qu'un choix donnera sur cet ordinateur.</summary>
    public static string Pour(string? choix) => choix is "fr" or "en" ? choix : CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";

    internal static Dictionary<string, string> Anglais()
    {
        using var flux = typeof(Langue).Assembly.GetManifestResourceStream("en.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(flux)!;
    }

    /// <summary>Le choix enregistré, lu seul : le reste des réglages ne se lit qu'une fois la langue connue.</summary>
    public static string? Enregistree(string dossier)
    {
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dossier, "reglages.json")));
            return d.RootElement.TryGetProperty("langue", out var l) ? l.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return null; }
    }

    public static string Tr(string texte) => _textes.GetValueOrDefault(texte, texte);

    /// <summary>Texte à trous : la clé porte {0}, {1}… à la place des valeurs.</summary>
    public static string TrF(FormattableString texte) => string.Format(CultureInfo.CurrentCulture, Tr(texte.Format), texte.GetArguments());

    /// <summary>« 3 touches », « 1 touche ». L'anglais met aussi zéro au pluriel.</summary>
    public static string Nombre(int n, string mot) => $"{n} {Tr(n > 1 || n == 0 && Code == "en" ? mot + "s" : mot)}";
}
