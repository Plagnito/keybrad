using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public sealed class TestsImage : IDisposable
{
    /// <summary>Note dans l'ordre les touches envoyées et ce qui arrive au presse-papiers.</summary>
    private sealed class Journal : ISortieClavier, IPressePapiers
    {
        public readonly List<string> Faits = [];
        public string? Refus;
        private void Noter(string s) { lock (Faits) Faits.Add(s); }
        public string[] Copie() { lock (Faits) return [.. Faits]; }
        public void Envoyer(ushort vk, bool enfoncer) { if (enfoncer) Noter(vk.ToString("X2")); }
        public void Ecrire(char signe) { }
        public Action Prendre(string fichier)
        {
            if (Refus is not null) throw new InvalidOperationException(Refus);
            Noter("copie " + Path.GetFileName(fichier));
            return () => Noter("remis");
        }
    }

    private readonly Journal _j = new();
    private readonly List<Trace> _traces = [];
    private readonly string _un = Path.Combine(Path.GetTempPath(), $"keybrad-{Guid.NewGuid():N}-un.png"), _deux = Path.Combine(Path.GetTempPath(), $"keybrad-{Guid.NewGuid():N}-deux.gif");

    public TestsImage() { File.WriteAllBytes(_un, [1]); File.WriteAllBytes(_deux, [2]); }
    public void Dispose() { File.Delete(_un); File.Delete(_deux); }

    private Moteur Creer(int collage = 30)
    {
        var m = new Moteur(new TouchesTenues(_j), new FauxMixeur(), new FauxLanceur()) { DureeAppuiMs = 5, CollageMs = collage, PressePapiers = _j };
        m.Trace += t => { lock (_traces) _traces.Add(t); };
        return m;
    }
    private static Affectation Faire(params Etape[] e) => new() { Etapes = [.. e] };
    private async Task Attendre(int traces)
    {
        for (var i = 0; i < 300; i++) { lock (_traces) if (_traces.Count >= traces) return; await Task.Delay(10); }
        Assert.Fail("pas de réponse");
    }

    [Fact]
    public async Task Copie_colle_valide_puis_remet_ce_qui_etait_copie()
    {
        using var m = Creer();
        m.Enfoncer("F1", Faire(new EtapeImage { Fichier = _un }), "F1");
        await Attendre(1);
        Assert.False(_traces[0].Erreur);
        Assert.Equal(["copie " + Path.GetFileName(_un), "A2", "56", "0D", "remis"], _j.Copie());
        m.Enfoncer("F2", Faire(new EtapeImage { Fichier = _un, Valider = false }), "F2");
        await Attendre(2);
        Assert.Equal(["A2", "56", "remis"], _j.Copie()[6..]);
    }

    /// <summary>Deux touches coup sur coup : la seconde attend, sinon elle remettrait la première image au lieu de la copie de l'utilisateur.</summary>
    [Fact]
    public async Task Deux_images_ne_se_melangent_pas()
    {
        using var m = Creer();
        m.Enfoncer("F1", Faire(new EtapeImage { Fichier = _un }), "F1");
        m.Enfoncer("F2", Faire(new EtapeImage { Fichier = _deux }), "F2");
        await Attendre(2);
        var l = _j.Copie();
        Assert.Equal(10, l.Length);
        Assert.Equal(["A2", "56", "0D", "remis"], l[1..5]);
        Assert.StartsWith("copie", l[5]);
        Assert.Equal(["A2", "56", "0D", "remis"], l[6..]);
    }

    [Fact]
    public async Task Arreter_pendant_le_collage_n_envoie_rien_et_remet_la_copie()
    {
        using var m = Creer(collage: 5000);
        m.Enfoncer("F1", Faire(new EtapeImage { Fichier = _un }), "F1");
        for (var i = 0; i < 200 && !_j.Copie().Contains("56"); i++) await Task.Delay(10);
        m.ToutRelacher();
        Assert.Equal("remis", _j.Copie()[^1]);
        Assert.DoesNotContain("0D", _j.Copie());
    }

    [Fact]
    public async Task Sans_fichier_ou_sans_presse_papiers_rien_n_est_tape()
    {
        using var m = Creer();
        m.Enfoncer("F1", Faire(new EtapeImage(), new EtapeImage { Fichier = @"Z:\absent.png" }), "F1");
        await Attendre(2);
        _j.Refus = "occupé";
        m.Enfoncer("F2", Faire(new EtapeImage { Fichier = _un }), "F2");
        await Attendre(3);
        Assert.All(_traces, t => Assert.True(t.Erreur));
        Assert.Empty(_j.Copie());
    }

    [Fact]
    public void Garde_son_reglage_et_ne_part_pas_dans_un_preset()
    {
        var a = Stockage.Copier(Faire(new EtapeImage { Fichier = _un, Valider = false }, new EtapeImage { Fichier = _deux }));
        Assert.Equal([(_un, false), (_deux, true)], a.Etapes.Cast<EtapeImage>().Select(i => (i.Fichier, i.Valider)));

        var p = new Profil { Nom = "Essai", Touches = { ["F1"] = Faire(new EtapeImage { Fichier = _un }), ["F2"] = Faire(new EtapeTexte { Texte = "a" }) } };
        var partage = Presets.Creer(p, new FicheClavier(), "FR", "Essai", "", false, out var ecartees);
        Assert.Equal(1, ecartees);
        Assert.Equal(["F2"], partage.Touches.Keys);

        // Un fichier reçu d'un inconnu : l'image se voit en entier, et le catalogue la perd.
        var recu = Stockage.Serialiser(Presets.Creer(p, new FicheClavier(), "FR", "Essai", "", true, out _));
        var image = Assert.IsType<EtapeImage>(Presets.Analyser(recu).Touches["F1"].Etapes[0]);
        Assert.Equal(Risque.Execute, Presets.Evaluer(image));
        Assert.Contains(_un, Presets.Detailler(image));
        Assert.Equal(["F2"], Presets.AnalyserEnLigne(recu).Touches.Keys);
    }

    /// <summary>Le vrai presse-papiers. Ce que l'utilisateur avait copié est remis à la fin.</summary>
    [FaitReel]
    public void Le_vrai_presse_papiers_revient_dans_tous_ses_formats()
    {
        Exception? echec = null;
        var fil = new Thread(() =>
        {
            List<(uint, byte[])> mien = [];
            PressePapiersWindows.Ouvert(() => mien = PressePapiersWindows.Lire());
            try { Verifier(); }
            catch (Exception e) { echec = e; }
            finally { PressePapiersWindows.Ouvert(() => PressePapiersWindows.Ecrire(mien)); }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        if (echec is not null) throw new Xunit.Sdk.XunitException(echec.ToString());

        void Verifier()
        {
            var p = new PressePapiersWindows();
            var d = new DataObject();
            d.SetText("Bonjour é €");
            d.SetText("<b>gras</b>", TextDataFormat.Html);
            d.SetImage(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null, new byte[] { 0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0, 0, 9, 9, 9, 0 }, 8));
            Clipboard.SetDataObject(d, true);

            var remettre = p.Prendre(_un);
            Assert.Equal([_un], Clipboard.GetFileDropList().Cast<string>());
            Assert.False(Clipboard.ContainsText());
            remettre();
            Assert.Equal("Bonjour é €", Clipboard.GetText());
            Assert.Contains("<b>gras</b>", Clipboard.GetText(TextDataFormat.Html));
            Assert.Equal(2, Clipboard.GetImage()!.PixelWidth);
            Assert.False(Clipboard.ContainsFileDropList());

            // Copié pendant l'envoi : c'est plus récent, on n'y touche pas.
            remettre = p.Prendre(_un);
            Clipboard.SetText("plus récent");
            remettre();
            Assert.Equal("plus récent", Clipboard.GetText());

            // Rien n'était copié : rien ne reste.
            Clipboard.Clear();
            remettre = p.Prendre(_un);
            remettre();
            Assert.False(Clipboard.ContainsFileDropList());
        }
    }
}
