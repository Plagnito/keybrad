using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public sealed class TestsMiseAJour : IDisposable
{
    private readonly string _dossier = Directory.CreateTempSubdirectory("keybrad-maj-").FullName;
    private readonly ECDsa _cle = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    // N'importe quel programme portant un numéro de version fait l'affaire.
    private readonly byte[] _programme = File.ReadAllBytes(typeof(MiseAJour).Assembly.Location);
    private readonly Version _neuve = MiseAJour.NumeroDe(typeof(MiseAJour).Assembly.GetName().Version!.ToString())!;
    private static readonly Version Ancienne = new(0, 1, 0);

    public void Dispose() { _cle.Dispose(); Directory.Delete(_dossier, true); }

    private byte[] Signer(byte[] corps, ECDsa? cle = null) => [.. corps, .. (cle ?? _cle).SignData(corps, HashAlgorithmName.SHA256), .. "KBSIGN01"u8];

    private sealed class Serveur(Func<string, HttpResponseMessage> repondre) : HttpMessageHandler
    {
        public int Telechargements;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            var nom = r.RequestUri!.Segments[^1];
            if (nom == "installer") Telechargements++;
            return Task.FromResult(repondre(nom));
        }
    }

    private static string Json(Version v, byte[] f, long? taille = null) =>
        $$"""{"version":"{{v}}","size":{{taille ?? f.Length}},"sha256":"{{Convert.ToHexStringLower(SHA256.HashData(f))}}"}""";

    private (MiseAJour Maj, Serveur S) Preparer(byte[] fichier, string? annonce = null, Version? courante = null)
    {
        var s = new Serveur(nom => new(HttpStatusCode.OK)
        {
            Content = nom == "installer.json" ? new StringContent(annonce ?? Json(_neuve, fichier)) : new ByteArrayContent(fichier),
        });
        return (new MiseAJour(new HttpClient(s), new Uri("https://exemple.test/keybrad/"), _dossier, courante ?? Ancienne, Convert.ToBase64String(_cle.ExportSubjectPublicKeyInfo())), s);
    }

    [Fact]
    public async Task Version_signee_telechargee_une_seule_fois()
    {
        var (maj, s) = Preparer(Signer(_programme));
        var a = await maj.Chercher();
        var f = await maj.Telecharger(a!);
        Assert.Equal(maj.Fichier(_neuve), f);
        Assert.Equal(f, await maj.Telecharger(a!));
        Assert.Equal(1, s.Telechargements);
        using var garde = maj.Ouvrir(f, _neuve);
        // Entre la vérification et le lancement, personne ne peut le remplacer.
        Assert.Throws<IOException>(() => File.WriteAllText(f, "autre chose"));
        Assert.Throws<IOException>(() => File.Delete(f));
    }

    private async Task Refuse(byte[] fichier, string? annonce = null)
    {
        var (maj, _) = Preparer(fichier, annonce);
        var a = await maj.Chercher();
        Assert.NotNull(a);
        await Assert.ThrowsAsync<MiseAJourRefusee>(() => maj.Telecharger(a));
        Assert.Empty(Directory.GetFiles(_dossier));
    }

    [Fact] public Task Sans_signature() => Refuse(_programme);

    [Fact]
    public async Task Signe_par_une_autre_cle()
    {
        using var autre = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await Refuse(Signer(_programme, autre));
    }

    [Fact]
    public Task Un_seul_octet_change_apres_signature()
    {
        var f = Signer(_programme);
        f[f.Length / 2] ^= 1;
        return Refuse(f); // l'empreinte annoncée est celle du fichier changé : seule la signature l'arrête
    }

    [Fact] public Task Ancien_installeur_presente_comme_neuf() { var f = Signer(_programme); return Refuse(f, Json(new Version(99, 0, 0), f)); }

    [Fact] public Task Plus_gros_qu_annonce() { var f = Signer(_programme); return Refuse(f, Json(_neuve, f, 1000)); }

    [Fact] public Task Empreinte_differente() { var f = Signer(_programme); return Refuse(f, Json(_neuve, _programme, f.Length)); }

    [Fact]
    public async Task Jamais_la_meme_version_ni_une_plus_ancienne()
    {
        Assert.Null(await Preparer(_programme, courante: _neuve).Maj.Chercher());
        Assert.Null(await Preparer(_programme, courante: new Version(99, 0, 0)).Maj.Chercher());
    }

    [Fact]
    public async Task Rien_de_publie_n_est_pas_une_panne()
    {
        var maj = new MiseAJour(new HttpClient(new Serveur(_ => new(HttpStatusCode.NotFound))), new Uri("https://exemple.test/"), _dossier, Ancienne);
        Assert.Null(await maj.Chercher());
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("<html>")]
    [InlineData("""{"version":"2.0.0"}""")]
    [InlineData("""{"version":"2.0","size":5,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""")]
    [InlineData("""{"version":"2.0.0","size":"5","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""")]
    [InlineData("""{"version":"2.0.0","size":99999999999,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""")]
    [InlineData("""{"version":"2.0.0","size":5,"sha256":"abc"}""")]
    [InlineData("""{"version":null,"size":5,"sha256":null}""")]
    public void Annonce_etrange_ignoree(string json) => Assert.Null(MiseAJour.Lire(json));

    [Theory]
    [InlineData("0.14.0", "0.14.0")]
    [InlineData("0.14.0.0", "0.14.0")]
    [InlineData("0.14.0+7ee32e3", "0.14.0")]
    [InlineData("x", null)]
    [InlineData(null, null)]
    public void Numero_lu(string? texte, string? attendu) => Assert.Equal(attendu, MiseAJour.NumeroDe(texte)?.ToString());

    [Fact]
    public void Menage_des_installeurs_deja_poses()
    {
        foreach (var n in new[] { "KeyBrad-Setup-0.1.0.exe", "KeyBrad-Setup-0.2.0.exe", "KeyBrad-Setup-0.2.0.exe.part", "autre.txt" }) File.WriteAllText(Path.Combine(_dossier, n), "");
        Preparer(_programme).Maj.Nettoyer();
        Assert.Equal(["KeyBrad-Setup-0.2.0.exe", "autre.txt"], Directory.GetFiles(_dossier).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }
}
