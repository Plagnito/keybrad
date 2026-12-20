using Microsoft.Win32;

namespace KeyBrad.Core;

public enum EtatDemarrage
{
    Non,
    Oui,
    /// <summary>Inscrit, mais désactivé dans le Gestionnaire des tâches ou les Paramètres de Windows.</summary>
    CoupeParWindows,
    /// <summary>Inscrit pour une autre copie du programme, qui existe toujours.</summary>
    AutreCopie,
}

/// <summary>
/// Lancement avec Windows, pour ce compte seulement et sans droits administrateur. Rien n'est mémorisé
/// ici : l'état est relu dans Windows à chaque fois, car il peut y être changé sans KeyBrad.
/// </summary>
public sealed class Demarrage(string? programme = null, string racine = @"Software\Microsoft\Windows\CurrentVersion")
{
    public const string Argument = "--demarrage";
    private const string Nom = "KeyBrad";
    private readonly string _programme = programme ?? Environment.ProcessPath!;
    private string CleRun => racine + @"\Run";
    /// <summary>Choix fait dans le Gestionnaire des tâches. On le lit, on ne le change jamais à la place de l'utilisateur.</summary>
    private string CleChoix => racine + @"\Explorer\StartupApproved\Run";

    private string? Inscrit()
    {
        using var k = Registry.CurrentUser.OpenSubKey(CleRun);
        return k?.GetValue(Nom) as string;
    }

    /// <summary>Programme d'une ligne « "C:\…\KeyBrad.exe" --demarrage ».</summary>
    private static string Cible(string ligne) =>
        ligne.StartsWith('"') && ligne.IndexOf('"', 1) is > 0 and var fin ? ligne[1..fin] : ligne.Split(" --")[0].Trim();

    public EtatDemarrage Lire()
    {
        if (Inscrit() is not { } ligne) return EtatDemarrage.Non;
        if (!Cible(ligne).Equals(_programme, StringComparison.OrdinalIgnoreCase)) return EtatDemarrage.AutreCopie;
        using var k = Registry.CurrentUser.OpenSubKey(CleChoix);
        // Premier octet impair : désactivé. Valeur absente : jamais désactivé.
        return k?.GetValue(Nom) is byte[] { Length: > 0 } b && (b[0] & 1) == 1 ? EtatDemarrage.CoupeParWindows : EtatDemarrage.Oui;
    }

    public void Regler(bool actif)
    {
        using var k = Registry.CurrentUser.CreateSubKey(CleRun);
        if (actif) k.SetValue(Nom, $"\"{_programme}\" {Argument}");
        else k.DeleteValue(Nom, false);
    }

    /// <summary>
    /// Programme déplacé : l'inscription vise un fichier disparu, on la remet sur celui-ci. Une autre
    /// copie encore présente garde sa place. Vrai si le chemin vient d'être corrigé.
    /// </summary>
    public bool Corriger()
    {
        if (Inscrit() is not { } ligne || File.Exists(Cible(ligne))) return false;
        Regler(true);
        return true;
    }
}
