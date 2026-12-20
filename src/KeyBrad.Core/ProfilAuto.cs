using System.Text.RegularExpressions;

namespace KeyBrad.Core;

/// <summary>Le profil lié à un jeu prend la place quand ce jeu passe devant, et la rend quand on le quitte.</summary>
public static partial class ProfilAuto
{
    public const int ProgrammesMax = 20;

    /// <summary>Nom de programme sans « .exe » ni dossier. C'est ce que le site accepte aussi.</summary>
    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} ._+()&'-]{0,59}$")] private static partial Regex Programme();
    public static bool EstProgramme(string? nom) => nom is not null && !nom.Contains('\n') && Programme().IsMatch(nom);
    public static List<string> Nettoyer(IEnumerable<string>? noms) => [.. (noms ?? []).Where(EstProgramme).Distinct(StringComparer.OrdinalIgnoreCase).Take(ProgrammesMax)];

    /// <summary>Profil à mettre en service quand ce programme vient de passer devant ; null si rien ne change.</summary>
    public static string? Choisir(FicheClavier f, string programme)
    {
        if (f.Profils.Find(p => p.Suit(programme)) is { } lie)
        {
            if (f.Profils.Find(p => p.Id == f.ProfilActif)?.Suit(programme) == true) return null;
            // D'un jeu à l'autre, on garde le profil d'avant le premier.
            if (f.ProfilAvant == "") f.ProfilAvant = f.ProfilActif;
            return lie.Id;
        }
        var avant = f.ProfilAvant;
        f.ProfilAvant = "";
        return avant != "" && avant != f.ProfilActif && f.Profils.Any(p => p.Id == avant) ? avant : null;
    }
}
