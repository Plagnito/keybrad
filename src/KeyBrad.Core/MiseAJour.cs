using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace KeyBrad.Core;

public sealed record Annonce(Version Version, long Taille, string Sha256);

/// <summary>La mise à jour reçue n'est pas celle attendue : rien n'est gardé.</summary>
public sealed class MiseAJourRefusee(string raison) : Exception(raison);

/// <summary>
/// Cherche et télécharge l'installeur d'une version plus récente. Il sera lancé en administrateur : il n'est
/// gardé que s'il porte la signature de KeyBrad, vérifiée ici. Le serveur n'est jamais cru sur parole.
/// </summary>
public sealed class MiseAJour(HttpClient http, Uri adresse, string dossier, Version courante, string? cle = null)
{
    public static readonly Uri Adresse = new("https://plagnito.com/downloads/keybrad/");
    public const long TailleMaximale = 300L << 20;

    /// <summary>Moitié publique de la clé ; l'autre ne quitte pas l'ordinateur qui fabrique l'installeur.</summary>
    public const string ClePublique = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEUf4gbIS3rE6gVmPQgXcfLrMrhwmcsarjt8SCVTMw+dQkJgqWK48w2hHpQu2s2/YbXCynTk7xQUmF57Cnm2LJAg==";

    private static readonly byte[] Marque = "KBSIGN01"u8.ToArray();
    private const int TailleSignature = 64;

    /// <summary>Null si rien de plus récent n'est publié.</summary>
    public async Task<Annonce?> Chercher(CancellationToken arret = default)
    {
        using var r = await http.GetAsync(new Uri(adresse, "installer.json"), arret);
        // Pas encore publié, ou publication en cours : ce n'est pas une panne.
        if (r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.ServiceUnavailable) return null;
        r.EnsureSuccessStatusCode();
        return Lire(await r.Content.ReadAsStringAsync(arret)) is { } a && a.Version > courante ? a : null;
    }

    /// <summary>Null si l'annonce est incomplète ou étrange : mieux vaut ne rien faire.</summary>
    public static Annonce? Lire(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var r = d.RootElement;
            return NumeroDe(r.GetProperty("version").GetString()) is { } v && r.GetProperty("size").TryGetInt64(out var taille) && taille is > 0 and <= TailleMaximale
                && r.GetProperty("sha256").GetString() is { Length: 64 } h && h.All(char.IsAsciiHexDigit) ? new Annonce(v, taille, h) : null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// <summary>« 0.14.0 » ou « 0.14.0+abc123 » ; toujours trois nombres, pour que les comparaisons soient justes.</summary>
    public static Version? NumeroDe(string? texte) =>
        Version.TryParse(texte?.Split('+', '-')[0], out var v) && v.Build >= 0 ? new Version(v.Major, v.Minor, v.Build) : null;

    public string Fichier(Version v) => Path.Combine(dossier, $"KeyBrad-Setup-{v}.exe");

    /// <summary>Rend le chemin de l'installeur vérifié, téléchargé maintenant ou déjà là.</summary>
    public async Task<string> Telecharger(Annonce a, CancellationToken arret = default)
    {
        Directory.CreateDirectory(dossier);
        var fichier = Fichier(a.Version);
        if (File.Exists(fichier))
            try { Ouvrir(fichier, a.Version, a.Sha256).Dispose(); return fichier; }
            catch (MiseAJourRefusee) { File.Delete(fichier); }

        var partiel = fichier + ".part";
        try
        {
            using (var r = await http.GetAsync(new Uri(adresse, "installer"), HttpCompletionOption.ResponseHeadersRead, arret))
            {
                r.EnsureSuccessStatusCode();
                await using var recu = await r.Content.ReadAsStreamAsync(arret);
                await using var ecrit = File.Create(partiel);
                var tampon = new byte[81920];
                for (int n; (n = await recu.ReadAsync(tampon, arret)) > 0;)
                {
                    if (ecrit.Length + n > a.Taille) throw new MiseAJourRefusee(Tr("Le fichier reçu est plus gros qu'annoncé."));
                    await ecrit.WriteAsync(tampon.AsMemory(0, n), arret);
                }
            }
            await Task.Run(() => Ouvrir(partiel, a.Version, a.Sha256).Dispose(), arret);
            File.Move(partiel, fichier, true);
            return fichier;
        }
        finally { try { File.Delete(partiel); } catch (IOException) { } }
    }

    /// <summary>
    /// Vérifie l'installeur et le rend ouvert : tant que ce flux vit, aucun programme ne peut remplacer le
    /// fichier entre la vérification et son lancement.
    /// </summary>
    public FileStream Ouvrir(string fichier, Version attendue, string? sha256 = null)
    {
        var f = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (sha256 is not null && !Convert.ToHexString(SHA256.HashData(f)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
                throw new MiseAJourRefusee(Tr("Le fichier reçu est incomplet ou abîmé."));
            if (!EstSigne(f, cle ?? ClePublique)) throw new MiseAJourRefusee(Tr("Le fichier reçu ne porte pas la signature de PlagniDeck."));
            // La version est lue dans le fichier signé : un ancien installeur ne peut pas être présenté comme neuf.
            var i = FileVersionInfo.GetVersionInfo(fichier);
            if (new Version(i.FileMajorPart, i.FileMinorPart, i.FileBuildPart) != attendue || attendue <= courante)
                throw new MiseAJourRefusee(Tr("Le fichier reçu n'est pas la version annoncée."));
            return f;
        }
        catch { f.Dispose(); throw; }
    }

    /// <summary>La signature est collée à la fin du fichier : elle suit l'installeur partout où on le copie.</summary>
    public static bool EstSigne(Stream f, string cle)
    {
        var corps = f.Length - TailleSignature - Marque.Length;
        if (corps <= 0) return false;
        var fin = new byte[TailleSignature + Marque.Length];
        f.Position = corps;
        f.ReadExactly(fin);
        if (!fin.AsSpan(TailleSignature).SequenceEqual(Marque)) return false;
        f.Position = 0;
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var tampon = new byte[81920];
        for (var reste = corps; reste > 0;)
        {
            var n = f.Read(tampon, 0, (int)Math.Min(tampon.Length, reste));
            if (n == 0) return false;
            h.AppendData(tampon, 0, n);
            reste -= n;
        }
        using var c = ECDsa.Create();
        c.ImportSubjectPublicKeyInfo(Convert.FromBase64String(cle), out _);
        return c.VerifyHash(h.GetHashAndReset(), fin.AsSpan(0, TailleSignature));
    }

    /// <summary>Les installeurs déjà installés ne servent plus.</summary>
    public void Nettoyer()
    {
        if (!Directory.Exists(dossier)) return;
        foreach (var f in Directory.EnumerateFiles(dossier, "KeyBrad-Setup-*"))
            if (NumeroDe(Path.GetFileNameWithoutExtension(f)["KeyBrad-Setup-".Length..]) is not { } v || v <= courante || f.EndsWith(".part"))
                try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
