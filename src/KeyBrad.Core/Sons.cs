using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace KeyBrad.Core;

/// <summary>Son entièrement décodé en mémoire, en PCM 16 bits.</summary>
public sealed record SonDecode(short[] Echantillons, int Canaux, int Frequence)
{
    public TimeSpan Duree => TimeSpan.FromSeconds((double)Echantillons.Length / Math.Max(1, Canaux) / Math.Max(1, Frequence));
}

/// <summary>Décode mp3, wav, m4a, flac, wma… avec Media Foundation, fourni par Windows.</summary>
public static unsafe partial class Decodeur
{
    private const uint PremierFluxAudio = 0xFFFFFFFD, TousLesFlux = 0xFFFFFFFE;
    private static readonly Guid TypeMajeur = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid SousType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid Audio = new("73647561-0000-0010-8000-00aa00389b71");
    private static readonly Guid Pcm = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid NbCanaux = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    private static readonly Guid FreqEch = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    private static readonly Guid BitsEch = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

    /// <summary>Au-delà, ce n'est plus un bruitage : on refuse plutôt que de remplir la mémoire.</summary>
    public static readonly TimeSpan DureeMax = TimeSpan.FromMinutes(15);

    [LibraryImport("mfplat.dll")] private static partial int MFStartup(uint version, uint drapeaux);
    [LibraryImport("mfplat.dll")] private static partial int MFCreateMediaType(out nint type);
    [LibraryImport("mfreadwrite.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MFCreateSourceReaderFromURL(string url, nint attributs, out nint lecteur);

    private static readonly Lazy<int> Demarrage = new(() => MFStartup(0x20070, 1));

    private static nint Fn(nint objet, int rang) => (*(nint**)objet)[rang];
    private static void Liberer(nint o) { if (o != 0) Marshal.Release(o); }

    private static void Verifier(int hr)
    {
        if (hr >= 0) return;
        throw new InvalidOperationException(unchecked((uint)hr) is 0xC00D36C4 or 0xC00D3E84 or 0xC00D5212 or 0xC00D36B4
            ? Tr("format audio non pris en charge par Windows") : TrF($"lecture impossible (0x{hr:X8})"));
    }

    private static uint Entier(nint type, Guid cle)
    {
        uint v;
        Verifier(((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Fn(type, 7))(type, &cle, &v));
        return v;
    }

    private static void PoserGuid(nint type, Guid cle, Guid valeur) =>
        Verifier(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Fn(type, 24))(type, &cle, &valeur));

    public static SonDecode Lire(string fichier)
    {
        if (Ogg.Format(fichier) is { } ogg) return Ogg.Lire(fichier, ogg);
        Verifier(Demarrage.Value);
        nint lecteur = 0, voulu = 0, obtenu = 0;
        try
        {
            Verifier(MFCreateSourceReaderFromURL(fichier, 0, out lecteur));
            var choisir = (delegate* unmanaged[Stdcall]<nint, uint, int, int>)Fn(lecteur, 4);
            Verifier(choisir(lecteur, TousLesFlux, 0));
            Verifier(choisir(lecteur, PremierFluxAudio, 1));

            Verifier(MFCreateMediaType(out voulu));
            PoserGuid(voulu, TypeMajeur, Audio);
            PoserGuid(voulu, SousType, Pcm);
            var bits = BitsEch;
            Verifier(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Fn(voulu, 21))(voulu, &bits, 16));
            Verifier(((delegate* unmanaged[Stdcall]<nint, uint, uint*, nint, int>)Fn(lecteur, 7))(lecteur, PremierFluxAudio, null, voulu));
            Verifier(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Fn(lecteur, 6))(lecteur, PremierFluxAudio, &obtenu));
            int canaux = (int)Entier(obtenu, NbCanaux), freq = (int)Entier(obtenu, FreqEch);
            if (Entier(obtenu, BitsEch) != 16) throw new InvalidOperationException(Tr("format audio non pris en charge"));

            var max = (long)(DureeMax.TotalSeconds * canaux * freq);
            var tout = new List<short>();
            while (true)
            {
                uint drapeaux;
                nint echantillon = 0, tampon = 0;
                Verifier(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)Fn(lecteur, 9))
                    (lecteur, PremierFluxAudio, 0, null, &drapeaux, null, &echantillon));
                try
                {
                    if (echantillon != 0)
                    {
                        Verifier(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Fn(echantillon, 41))(echantillon, &tampon));
                        byte* p;
                        uint n;
                        Verifier(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Fn(tampon, 3))(tampon, &p, null, &n));
                        tout.AddRange(new ReadOnlySpan<short>(p, (int)n / 2));
                        _ = ((delegate* unmanaged[Stdcall]<nint, int>)Fn(tampon, 4))(tampon);
                    }
                }
                finally { Liberer(tampon); Liberer(echantillon); }
                if (tout.Count > max) throw new InvalidOperationException(Tr("son trop long (15 minutes au plus)"));
                if ((drapeaux & 2) != 0) break; // fin du flux
                if ((drapeaux & 1) != 0) throw new InvalidOperationException(Tr("fichier audio abîmé"));
            }
            if (tout.Count == 0) throw new InvalidOperationException(Tr("aucun son dans ce fichier"));
            return new SonDecode([.. tout], canaux, freq);
        }
        finally { Liberer(obtenu); Liberer(voulu); Liberer(lecteur); }
    }
}

/// <summary>Joue plusieurs sons à la fois par waveOut, sur la sortie choisie.</summary>
public sealed partial class MixeurWindows : IMixeur
{
    private sealed record Cache(SonDecode Son, DateTime Modifie);
    private readonly ConcurrentDictionary<string, Cache> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Voix> _voix = [];
    private readonly object _verrou = new();

    /// <summary>Nom de la sortie ; vide = sortie par défaut de Windows.</summary>
    public string Sortie { get; set; } = "";

    public static List<string> Sorties()
    {
        var l = new List<string>();
        for (uint i = 0; i < waveOutGetNumDevs(); i++) if (Nom(i) is { } n) l.Add(n);
        return l;
    }

    private static string? Nom(uint i)
    {
        var caps = new byte[84];
        return waveOutGetDevCaps(i, caps, caps.Length) == 0
            ? System.Text.Encoding.Unicode.GetString(caps, 8, 64).Split('\0')[0] : null;
    }

    private uint Numero()
    {
        if (Sortie == "") return 0xFFFFFFFF;
        for (uint i = 0; i < waveOutGetNumDevs(); i++) if (Nom(i) == Sortie) return i;
        throw new InvalidOperationException(TrF($"sortie audio « {Sortie} » absente"));
    }

    public SonDecode Charger(string fichier)
    {
        var date = File.GetLastWriteTimeUtc(fichier);
        if (_cache.TryGetValue(fichier, out var c) && c.Modifie == date) return c.Son;
        if (_cache.Values.Sum(x => (long)x.Son.Echantillons.Length * 2) > 300_000_000) _cache.Clear();
        var son = Decodeur.Lire(fichier);
        _cache[fichier] = new Cache(son, date);
        return son;
    }

    /// <summary>Décode à l'avance, pour que le premier appui parte sans attendre.</summary>
    public void Preparer(IEnumerable<string> fichiers)
    {
        foreach (var f in fichiers)
            try { if (File.Exists(f)) Charger(f); } catch (InvalidOperationException) { /* l'erreur sera dite à l'appui */ }
    }

    public void Jouer(string cle, EtapeSon s)
    {
        if (s.Mode != ModeSon.Superposer)
        {
            List<Voix> memes;
            lock (_verrou) memes = _voix.Where(v => v.Cle == cle && !v.Arretee).ToList();
            foreach (var v in memes) v.Arreter();
            if (memes.Count > 0 && s.Mode == ModeSon.MarcheArret) return;
        }
        // Volume perçu : une courbe au carré suit mieux l'oreille qu'un facteur linéaire.
        var gain = (float)Math.Pow(s.Volume / 100.0, 2);
        var voix = new Voix(cle, Charger(s.Fichier), gain, Numero());
        lock (_verrou) _voix.Add(voix);
        voix.Finie += () => { lock (_verrou) _voix.Remove(voix); };
        voix.Demarrer();
    }

    public int EnCours { get { lock (_verrou) return _voix.Count; } }

    /// <summary>Arrête ce son. Vrai s'il jouait.</summary>
    public bool Arreter(string cle)
    {
        List<Voix> siennes;
        lock (_verrou) siennes = _voix.Where(v => v.Cle == cle && !v.Arretee).ToList();
        foreach (var v in siennes) v.Arreter();
        return siennes.Count > 0;
    }

    public void ToutArreter()
    {
        lock (_verrou) foreach (var v in _voix) v.Arreter();
    }

    public void Dispose() => ToutArreter();

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format { public ushort Balise, Canaux; public uint Freq, OctetsParSec; public ushort Bloc, Bits, Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnTete { public nint Donnees; public uint Longueur, Enregistres; public nint Perso; public uint Drapeaux, Boucles; public nint Suivant, Reserve; }

    [LibraryImport("winmm.dll")] private static partial uint waveOutGetNumDevs();
    [LibraryImport("winmm.dll", EntryPoint = "waveOutGetDevCapsW")] private static partial uint waveOutGetDevCaps(nuint id, [Out] byte[] caps, int taille);
    [LibraryImport("winmm.dll")] private static partial uint waveOutOpen(out nint h, uint id, in Format f, nint rappel, nint perso, uint drapeaux);
    [LibraryImport("winmm.dll")] private static partial uint waveOutPrepareHeader(nint h, nint e, int taille);
    [LibraryImport("winmm.dll")] private static partial uint waveOutUnprepareHeader(nint h, nint e, int taille);
    [LibraryImport("winmm.dll")] private static partial uint waveOutWrite(nint h, nint e, int taille);
    [LibraryImport("winmm.dll")] private static partial uint waveOutReset(nint h);
    [LibraryImport("winmm.dll")] private static partial uint waveOutClose(nint h);

    private sealed unsafe class Voix(string cle, SonDecode son, float gain, uint sortie)
    {
        private const int Tampons = 4;
        private volatile bool _arret;
        public string Cle => cle;
        public bool Arretee => _arret;
        public event Action? Finie;

        public void Arreter() => _arret = true;

        public void Demarrer()
        {
            var f = new Format
            {
                Balise = 1, Canaux = (ushort)son.Canaux, Freq = (uint)son.Frequence, Bits = 16,
                Bloc = (ushort)(son.Canaux * 2), OctetsParSec = (uint)(son.Frequence * son.Canaux * 2),
            };
            var signal = new AutoResetEvent(false);
            if (waveOutOpen(out var h, sortie, in f, signal.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000) != 0)
            {
                signal.Dispose();
                Finie?.Invoke();
                throw new InvalidOperationException(Tr("la sortie audio a refusé le son"));
            }
            new Thread(() => Alimenter(h, signal)) { IsBackground = true, Name = "KeyBrad.Son", Priority = ThreadPriority.AboveNormal }.Start();
        }

        private void Alimenter(nint h, AutoResetEvent signal)
        {
            var taille = son.Frequence / 50 * son.Canaux; // 20 ms
            var tEnTete = sizeof(EnTete);
            var memoire = (byte*)NativeMemory.AllocZeroed((nuint)(Tampons * (tEnTete + taille * 2)));
            var pos = 0;
            var fondu = 1f;
            try
            {
                for (var i = 0; i < Tampons; i++)
                {
                    var e = (EnTete*)(memoire + i * tEnTete);
                    e->Donnees = (nint)(memoire + Tampons * tEnTete + i * taille * 2);
                    e->Longueur = (uint)taille * 2;
                    waveOutPrepareHeader(h, (nint)e, tEnTete);
                    e->Drapeaux |= 1; // « terminé » : donc libre
                }
                while (true)
                {
                    var actifs = 0;
                    for (var i = 0; i < Tampons; i++)
                    {
                        var e = (EnTete*)(memoire + i * tEnTete);
                        if ((Volatile.Read(ref e->Drapeaux) & 1) == 0) { actifs++; continue; }
                        if (pos >= son.Echantillons.Length || fondu <= 0) continue;
                        var sortieEch = new Span<short>((void*)e->Donnees, taille);
                        var n = Math.Min(taille, son.Echantillons.Length - pos);
                        for (var k = 0; k < n; k++)
                        {
                            // À l'arrêt, descente sur 20 ms : couper net ferait un claquement.
                            if (_arret && k % son.Canaux == 0) fondu = Math.Max(0, fondu - (float)son.Canaux / taille);
                            sortieEch[k] = (short)(son.Echantillons[pos + k] * gain * fondu);
                        }
                        sortieEch[n..].Clear();
                        pos += n;
                        e->Drapeaux &= ~1u;
                        if (waveOutWrite(h, (nint)e, tEnTete) != 0) { e->Drapeaux |= 1; pos = son.Echantillons.Length; }
                        else actifs++;
                    }
                    if (actifs == 0) break;
                    signal.WaitOne(500);
                }
            }
            finally
            {
                waveOutReset(h);
                for (var i = 0; i < Tampons; i++) waveOutUnprepareHeader(h, (nint)(memoire + i * tEnTete), tEnTete);
                waveOutClose(h);
                NativeMemory.Free(memoire);
                signal.Dispose();
                Finie?.Invoke();
            }
        }
    }
}

/// <summary>Ogg Vorbis et Ogg Opus, que Media Foundation ne lit pas sans une extension du Microsoft Store.</summary>
public static class Ogg
{
    public enum Codec { Vorbis, Opus }

    public static Codec? Format(string fichier)
    {
        var debut = new byte[256];
        int n;
        using (var s = File.OpenRead(fichier)) n = s.ReadAtLeast(debut, debut.Length, false);
        var d = debut.AsSpan(0, n);
        if (!d.StartsWith("OggS"u8)) return null;
        return d.IndexOf("OpusHead"u8) >= 0 ? Codec.Opus : d.IndexOf("\u0001vorbis"u8) >= 0 ? Codec.Vorbis : null;
    }

    public static SonDecode Lire(string fichier, Codec codec)
    {
        var max = (long)Decodeur.DureeMax.TotalSeconds;
        var sortie = new List<short>();
        try
        {
            if (codec == Codec.Vorbis)
            {
                using var r = new NVorbis.VorbisReader(fichier);
                var tampon = new float[r.Channels * 4096];
                for (int n; (n = r.ReadSamples(tampon, 0, tampon.Length)) > 0;)
                {
                    for (var i = 0; i < n; i++) sortie.Add((short)Math.Clamp(tampon[i] * 32767f, short.MinValue, short.MaxValue));
                    if (sortie.Count > max * r.SampleRate * r.Channels) throw new InvalidOperationException(Tr("son trop long"));
                }
                return new([.. sortie], r.Channels, r.SampleRate);
            }
            using var flux = File.OpenRead(fichier);
            var lecteur = new Concentus.Oggfile.OpusOggReadStream(Concentus.OpusCodecFactory.CreateDecoder(48000, 2), flux);
            while (lecteur.HasNextPacket)
            {
                if (lecteur.DecodeNextPacket() is { } paquet) sortie.AddRange(paquet);
                if (sortie.Count > max * 48000 * 2) throw new InvalidOperationException(Tr("son trop long"));
            }
            return new([.. sortie], 2, 48000);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or NullReferenceException or EndOfStreamException)
        {
            throw new InvalidOperationException(Tr("fichier Ogg abîmé"));
        }
    }
}
