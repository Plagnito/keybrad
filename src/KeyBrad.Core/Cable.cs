using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace KeyBrad.Core;

/// <summary>
/// VB-CABLE, câble audio virtuel gratuit de VB-Audio : ce qui entre dans « CABLE Input » ressort par le micro « CABLE Output ».
/// KeyBrad ne le fournit pas : il le télécharge depuis son site officiel, à la demande, et ne lance son installation que
/// si elle est signée par VB-Audio. Windows demande ensuite l'autorisation, et l'installeur de VB-Audio s'affiche.
/// </summary>
public static partial class VbCable
{
    public static readonly Uri Telechargement = new("https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip");
    public static readonly Uri Site = new("https://vb-audio.com/Cable/");
    private const long TailleMax = 30L << 20;

    /// <summary>Télécharge et vérifie. Rend le programme d'installation, prêt à être lancé.</summary>
    public static async Task<string> Preparer(string dossier, string version, CancellationToken arret = default)
    {
        var ici = Path.Combine(dossier, "vbcable", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(ici);
        var zip = Path.Combine(ici, "VBCABLE.zip");
        using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("KeyBrad/" + version);
            using var r = await http.GetAsync(Telechargement, HttpCompletionOption.ResponseHeadersRead, arret);
            r.EnsureSuccessStatusCode();
            if (r.Content.Headers.ContentLength > TailleMax) throw new InvalidOperationException(Tr("le téléchargement est bien plus gros que prévu : rien n'a été lancé"));
            await using var source = await r.Content.ReadAsStreamAsync(arret);
            await using var fichier = File.Create(zip);
            var tampon = new byte[81920];
            long total = 0;
            for (int n; (n = await source.ReadAsync(tampon, arret)) > 0;)
            {
                if ((total += n) > TailleMax) throw new InvalidOperationException(Tr("le téléchargement est bien plus gros que prévu : rien n'a été lancé"));
                await fichier.WriteAsync(tampon.AsMemory(0, n), arret);
            }
        }
        var contenu = Path.Combine(ici, "VBCABLE");
        // Refuse d'elle-même tout chemin qui sortirait du dossier.
        ZipFile.ExtractToDirectory(zip, contenu);
        var exe = Directory.EnumerateFiles(contenu, "VBCABLE_Setup_x64.exe", SearchOption.AllDirectories).FirstOrDefault()
            ?? throw new InvalidOperationException(Tr("le programme d'installation de VB-CABLE n'est pas dans le téléchargement"));
        var signe = Signataire(exe) ?? throw new InvalidOperationException(Tr("le programme d'installation n'a pas de signature valide : il n'a pas été lancé"));
        return EstVbAudio(signe) ? exe : throw new InvalidOperationException(TrF($"le programme d'installation est signé par « {signe} », pas par VB-Audio : il n'a pas été lancé"));
    }

    /// <summary>VB-Audio signe au nom de son créateur.</summary>
    public static bool EstVbAudio(string signataire) =>
        signataire.Contains("Burel", StringComparison.OrdinalIgnoreCase) || signataire.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase);

    // ---------- Signature ----------

    [StructLayout(LayoutKind.Sequential)]
    private struct InfoFichier { public uint Taille; public nint Chemin, Poignee, Sujet; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Confiance
    {
        public uint Taille;
        public nint Politique, Sip;
        public uint Interface, Revocation, Choix;
        public nint Fichier;
        public uint Action;
        public nint Etat, Url;
        public uint Options, Contexte;
        public nint Reglages;
    }

    [LibraryImport("wintrust.dll")] private static partial int WinVerifyTrust(nint fenetre, ref Guid action, ref Confiance donnees);

    /// <summary>Nom du signataire si Windows juge la signature valide ; null sinon.</summary>
    public static unsafe string? Signataire(string fichier)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
        fixed (char* chemin = fichier)
        {
            var info = new InfoFichier { Taille = (uint)sizeof(InfoFichier), Chemin = (nint)chemin };
            var d = new Confiance { Taille = (uint)sizeof(Confiance), Interface = 2, Choix = 1, Fichier = (nint)(&info), Action = 1 };
            var r = WinVerifyTrust(-1, ref action, ref d);
            d.Action = 2; // libérer
            WinVerifyTrust(-1, ref action, ref d);
            if (r != 0) return null;
        }
        try
        {
            // Seul moyen de lire le signataire d'un programme : X509CertificateLoader ne lit pas les signatures Authenticode.
#pragma warning disable SYSLIB0057
            using var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(fichier));
#pragma warning restore SYSLIB0057
            return c.GetNameInfo(X509NameType.SimpleName, false);
        }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }
}

/// <summary>Un son trouvé dans le dossier de Voicemod.</summary>
public sealed record SonVoicemod(string Fichier, long Taille, DateTime Date);

/// <summary>
/// Voicemod garde ses sons dans un cache, sous des noms en code. Ceux que l'on peut lire sont des fichiers audio ordinaires ;
/// les autres sont protégés par Voicemod et le restent : KeyBrad ne les ouvre pas.
/// </summary>
public static class Voicemod
{
    public static string Dossier => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoicemodV3", "cache");
    private static readonly string[] Extensions = [".ogg", ".mp3", ".wav", ".m4a", ".flac"];

    public static (List<SonVoicemod> Lisibles, int Proteges) Lister(string? dossier = null)
    {
        var d = dossier ?? Dossier;
        if (!Directory.Exists(d)) return ([], 0);
        var lisibles = new List<SonVoicemod>();
        var proteges = 0;
        var entete = new byte[4];
        foreach (var f in Directory.EnumerateFiles(d).Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())))
        {
            try
            {
                var i = new FileInfo(f);
                using (var s = i.OpenRead()) if (s.ReadAtLeast(entete, 4, false) < 4) continue;
                if (Audio(entete)) lisibles.Add(new(f, i.Length, i.LastWriteTime)); else proteges++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return ([.. lisibles.OrderByDescending(x => x.Date)], proteges);
    }

    /// <summary>Le début d'un fichier audio ordinaire : Ogg, WAV, MP3, FLAC ou MP4.</summary>
    public static bool Audio(ReadOnlySpan<byte> e) => e.Length >= 4 && (e.StartsWith("OggS"u8) || e.StartsWith("RIFF"u8) || e.StartsWith("ID3"u8)
        || e.StartsWith("fLaC"u8) || e[0] == 0xFF && (e[1] & 0xE0) == 0xE0);
}
