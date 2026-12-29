using System.Globalization;
using System.Text.RegularExpressions;

// Compilé aussi dans KeyBrad.Extension, qui ne dépend volontairement pas de KeyBrad.Core.
#if RELAIS
namespace KeyBrad.Relais;
#else
namespace KeyBrad.Core;
#endif

/// <summary>
/// Un saut dans un titre, « + 8 s » ou « - 1 min ». L'éditeur et l'extension le lisent avec le même code : une durée
/// acceptée à l'écriture l'est aussi à l'appui.
/// </summary>
public static partial class Saut
{
    /// <summary>Sillon ne saute pas plus loin.</summary>
    public const int Maximum = 3600;

    /// <summary>« 8 », « 8 secondes », « - 1 min », « 1 min 30 », « 1:30 » : des secondes avec leur signe ; null si ce n'est pas une durée.</summary>
    public static int? Lire(string? texte)
    {
        var m = Forme().Match(texte ?? "");
        if (!m.Success) return null;
        int N(string nom) => m.Groups[nom].Success ? int.Parse(m.Groups[nom].Value, CultureInfo.InvariantCulture) : 0;
        var n = N("min") * 60 + N("s");
        return n is 0 or > Maximum ? null : m.Groups["signe"].Value is "-" or "−" ? -n : n;
    }

    /// <summary>L'écriture gardée dans le réglage et montrée sur la touche. Les KeyBrad d'avant la 0.35 la lisent aussi.</summary>
    public static string Ecrire(int secondes) => (secondes < 0 ? "- " : "+ ") + Duree(secondes);

    /// <summary>La même, sans le signe.</summary>
    public static string Duree(int secondes)
    {
        var n = Math.Abs(secondes);
        return n % 60 == 0 ? $"{n / 60} min" : $"{n} s";
    }

    public static bool ASigne(string? texte) => (texte ?? "").TrimStart() is ['+' or '-' or '−', ..];

    [GeneratedRegex(@"^\s*(?<signe>[+\-−]?)\s*(?:(?<min>[0-9]{1,4})\s*(?:minutes?|min|mn|m|:)\s*(?:(?<s>[0-9]{1,4})\s*(?:secondes?|seconds?|sec|s)?)?|(?<s>[0-9]{1,4})\s*(?:secondes?|seconds?|sec|s)?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Forme();
}
