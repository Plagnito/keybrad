using KeyBrad.Core;
using Microsoft.Win32;
using Xunit;

namespace KeyBrad.Tests;

/// <summary>Dans une clé de registre jetable : le vrai démarrage de Windows n'est jamais touché.</summary>
public sealed class TestsDemarrage : IDisposable
{
    private readonly string _racine = @"Software\KeyBrad.Tests." + Guid.NewGuid().ToString("N");
    private readonly string _ici = Environment.ProcessPath!;
    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_racine, false);

    private void Choix(params byte[] b)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_racine + @"\Explorer\StartupApproved\Run");
        k.SetValue("KeyBrad", b);
    }
    private string? Ligne()
    {
        using var k = Registry.CurrentUser.OpenSubKey(_racine + @"\Run");
        return k?.GetValue("KeyBrad") as string;
    }

    [Fact]
    public void Bascule_et_choix_fait_dans_le_Gestionnaire_des_taches()
    {
        var d = new Demarrage(_ici, _racine);
        Assert.Equal(EtatDemarrage.Non, d.Lire());
        d.Regler(true);
        Assert.Equal($"\"{_ici}\" --demarrage", Ligne());
        Assert.Equal(EtatDemarrage.Oui, d.Lire());
        Choix(3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8);
        Assert.Equal(EtatDemarrage.CoupeParWindows, d.Lire());
        d.Regler(true); // on ne force pas la main de Windows
        Assert.Equal(EtatDemarrage.CoupeParWindows, d.Lire());
        Choix(2, 0, 0, 0);
        Assert.Equal(EtatDemarrage.Oui, d.Lire());
        d.Regler(false);
        Assert.Equal(EtatDemarrage.Non, d.Lire());
        d.Regler(false); // déjà absent
    }

    [Fact]
    public void Programme_deplace_le_chemin_se_corrige_mais_une_autre_copie_garde_sa_place()
    {
        var d = new Demarrage(_ici, _racine);
        Assert.False(d.Corriger()); // jamais activé : rien ne s'inscrit tout seul
        Assert.Null(Ligne());
        new Demarrage(@"C:\dossier disparu\KeyBrad.exe", _racine).Regler(true);
        Assert.True(d.Corriger());
        Assert.Equal(EtatDemarrage.Oui, d.Lire());

        var autre = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        new Demarrage(autre, _racine).Regler(true);
        Assert.False(d.Corriger());
        Assert.Equal(EtatDemarrage.AutreCopie, d.Lire());
        d.Regler(true);
        Assert.Equal(EtatDemarrage.Oui, d.Lire());
    }
}
