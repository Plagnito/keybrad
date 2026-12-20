using Xunit;
using KeyBrad.Core;

namespace KeyBrad.Tests;

public class TestsSaisie
{
    /// <summary>« +A2 » enfonce la touche A2, « -A2 » la relâche, « =A2 » : tenue dès le départ.</summary>
    private static Combinaison Jouer(string suite)
    {
        var l = suite.Split(' ').Select(x => (Signe: x[0], Vk: Convert.ToUInt16(x[1..], 16))).ToList();
        var c = new Combinaison([.. l.Where(x => x.Signe == '=').Select(x => x.Vk)]);
        foreach (var (signe, vk) in l.Where(x => x.Signe != '=')) c.Recevoir(vk, signe == '+');
        return c;
    }

    [Theory]
    [InlineData("+41 -41", "A")]
    [InlineData("+A2 +53 -53 -A2", "Ctrl + S")]
    [InlineData("+A2 +53 -A2 -53", "Ctrl + S")]
    [InlineData("+A2 +A0 +1B -1B -A0 -A2", "Ctrl + Maj + Échap")]
    [InlineData("+A4 +73 -73 -A4", "Alt + F4")]
    [InlineData("+A0 -A0", "Maj gauche")] // seule : courir
    [InlineData("+5B -5B", "Win")] // ouvre le menu Démarrer
    [InlineData("+A2 +A5 +30 -30 -A5", "Ctrl + Alt + 0")] // Alt Gr, dont le Ctrl n'est jamais relâché
    [InlineData("+A0 +44 +46 -46 -44 -A0", "Maj + D + F")] // plusieurs touches ordinaires
    [InlineData("+A2 +A0 -A2 +44 -44 -A0", "Ctrl + Maj + D")] // un doigt levé trop tôt
    [InlineData("+A2 -A2 +A0 -A0 +44 -44", "Ctrl + Maj + D")] // l'une après l'autre
    [InlineData("+44 +A0 -44 -A0", "Maj + D")] // dans le désordre
    [InlineData("=A2 +53 -53 -A2", "Ctrl + S")] // Ctrl tenu avant que la saisie commence
    [InlineData("+A2 +A2 +A2 +53 +53 -53 -A2", "Ctrl + S")] // répétition automatique
    public void Raccourci_reconnu(string suite, string attendu)
    {
        var c = Jouer(suite);
        Assert.Equal((attendu, true), (TouchesWindows.Decrire(c.Mods, c.Vk, c.Suite), c.Relachee));
    }

    [Theory]
    [InlineData("U+20AC", "€")]
    [InlineData("u+1f600", "😀")]
    [InlineData(" ñ ", "ñ")]
    [InlineData("U+", "U+")]
    [InlineData("U+D800", null)] // moitié de caractère
    [InlineData("U+000D", null)]
    [InlineData("U+ZZ", null)]
    [InlineData("  ", null)]
    public void Caractere_colle_ou_donne_par_son_code(string saisie, string? attendu) => Assert.Equal(attendu, Caracteres.Lire(saisie));

    [Fact]
    public void Caracteres_proposes_sans_doublon_ni_signe_coupe()
    {
        foreach (var g in Caracteres.Groupes)
        {
            Assert.NotEmpty(g.Signes);
            Assert.Empty(g.Signes.GroupBy(x => x.Signe).Where(x => x.Count() > 1).Select(x => g.Nom + x.Key));
            Assert.All(g.Signes, x => Assert.Single(Caracteres.Decouper(x.Signe)));
        }
        Assert.True(Caracteres.Groupes.Sum(g => g.Signes.Count) > 5000);
        Assert.Contains(Caracteres.Groupes.Single(g => g.Nom == "Drapeaux").Signes, c => c.Signe == "🇫🇷");
    }

    [Theory]
    [InlineData("€", "€")]
    [InlineData("U+20AC", "€")]
    [InlineData("chat", "🐱")]
    [InlineData("Cœur", "❤️")]
    [InlineData("coeur noir", "♥")]
    [InlineData("fusée", "🚀")]
    [InlineData("pouce", "👍")]
    [InlineData("FLECHE droite", "→")]
    [InlineData("drapeau france", "🇫🇷")]
    [InlineData("alpha", "α")]
    public void Caractere_trouve_par_son_nom(string texte, string attendu) => Assert.Contains(attendu, Caracteres.Chercher(texte).Select(c => c.Signe));

    [Fact]
    public void Recherche_vide_ou_sans_resultat()
    {
        Assert.Empty(Caracteres.Chercher("  "));
        Assert.Empty(Caracteres.Chercher("zzzzqq"));
        Assert.Equal("U+1F680", Caracteres.Codes("🚀"));
        Assert.Contains("rocket", Caracteres.Chercher("fusée").First(c => c.Signe == "🚀").Nom);
    }

    [Fact]
    public void Tant_qu_une_touche_est_tenue_ce_n_est_pas_fini()
    {
        Assert.False(Jouer("+A2 +53 -53").Relachee);
        Assert.True(Jouer("-A2").Vide); // relâchée sans avoir été vue : ignorée
    }

    [Fact]
    public void Suite_de_touches_envoyee_en_entier_et_relue()
    {
        var e = new EtapeRaccourci { Mods = Modificateurs.Maj, Vk = 0x44, Suite = [0x46] };
        Assert.Equal([0xA0, 0x44, 0x46], Moteur.Codes(e));
        var copie = (EtapeRaccourci)Stockage.Copier(new Affectation { Etapes = [e] }).Etapes[0];
        Assert.Equal("Maj + D + F", copie.Resume);
        copie.VkListe = 0x41;
        Assert.Equal("Maj + A", copie.Resume);
    }
}
