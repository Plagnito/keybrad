using System.Text.RegularExpressions;

namespace KeyBrad.Core;

public enum SorteLien { Preset, Claviers }

/// <summary>
/// Adresse « keybrad:// » cliquée sur le site. N'importe quelle page peut en envoyer une : elle ne désigne qu'une fiche du
/// catalogue, et rien ne s'ajoute sans que l'utilisateur l'accepte dans KeyBrad.
/// </summary>
public sealed partial record Lien(SorteLien Sorte, string Id)
{
    public const string Protocole = "keybrad";

    [GeneratedRegex(@"^keybrad:(?://)?(?:(preset)/([a-z0-9][a-z0-9-]{1,58})|claviers)/?$", RegexOptions.CultureInvariant)] private static partial Regex Forme();

    public static Lien? Lire(string? adresse)
    {
        // « $ » accepterait un saut de ligne final.
        if (adresse is null || adresse.Length > 100 || adresse.Contains('\n') || Forme().Match(adresse) is not { Success: true } m) return null;
        return m.Groups[1].Value switch
        {
            "preset" => new(SorteLien.Preset, m.Groups[2].Value),
            _ => new(SorteLien.Claviers, ""),
        };
    }

    public override string ToString() => Protocole + "://" + (Sorte == SorteLien.Claviers ? "claviers" : "preset/" + Id);

    // ---------- D'un lancement à l'autre ----------

    private static string Fichier(string dossier) => Path.Combine(dossier, "lien.txt");

    /// <summary>Laisse la demande au KeyBrad déjà ouvert, ou à celui qui va démarrer.</summary>
    public void Deposer(string dossier)
    {
        Directory.CreateDirectory(dossier);
        File.WriteAllText(Fichier(dossier), ToString());
    }

    /// <summary>Prend la demande, une seule fois. Une vieille demande restée là est oubliée.</summary>
    public static Lien? Prendre(string dossier)
    {
        var f = Fichier(dossier);
        try
        {
            if (!File.Exists(f)) return null;
            var recente = DateTime.UtcNow - File.GetLastWriteTimeUtc(f) < TimeSpan.FromMinutes(2);
            var texte = new FileInfo(f).Length > 200 ? "" : File.ReadAllText(f);
            File.Delete(f);
            return recente ? Lire(texte) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>Touches que possède chaque clavier, écrites dans l'adresse de la page : ce qui suit « # » n'est pas envoyé au site.</summary>
public static class FormesClaviers
{
    private const int ClaviersMax = 8, LongueurMax = 1800;

    /// <param name="lettres">Lettres imprimées d'un clavier.</param>
    public static string Ecrire(IEnumerable<FicheClavier> fiches, Func<FicheClavier, string> lettres)
    {
        var r = "";
        foreach (var f in fiches.Take(ClaviersMax))
        {
            var un = $"{Uri.EscapeDataString(Presets.Couper(f.NomAffiche, 40).Replace('~', ' '))}~{lettres(f)}~{Liste(f)}";
            if (r.Length + un.Length + 1 > LongueurMax) break;
            r += (r == "" ? "" : "!") + un;
        }
        return r;
    }

    /// <summary>« T » vaut toutes les touches du plan complet, « -F5 » en retire une ; sinon elles sont nommées.</summary>
    private static string Liste(FicheClavier f)
    {
        var plan = (f.PlanNomme(f.Plan) ?? PlanClavier.Complet).Avec(f.Ajoutees, f.Codes);
        var siennes = plan.Touches.Where(t => !t.Muette && !DessinClavier.EstSansCode(t.Id)).Select(t => t.Id).ToList();
        var completes = PlanClavier.Complet.Touches.Where(t => !t.Muette).Select(t => t.Id).ToList();
        var longue = string.Join('.', siennes);
        var courte = string.Join('.', completes.Except(siennes).Select(t => "-" + t).Prepend("T").Concat(siennes.Except(completes)));
        return courte.Length < longue.Length ? courte : longue;
    }
}
