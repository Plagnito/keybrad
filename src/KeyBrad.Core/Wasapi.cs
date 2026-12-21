using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace KeyBrad.Core;

/// <summary>
/// WASAPI, l'audio moderne de Windows, celui de Discord, d'OBS ou de Voicemod. winmm, plus ancien, perd des blocs de 10 ms
/// dès que le processeur est occupé, par exemple par un jeu : la voix devient celle d'un robot.
/// </summary>
internal static partial class Wasapi
{
    internal enum Sens { Sortie = 0, Entree = 1 }

    private static readonly Guid Enumerateur = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), IidEnumerateur = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(in Guid classe, nint externe, uint contexte, in Guid iid, out nint objet);

    /// <summary>KeyBrad interdit le marshaling d'exécution : les objets COM passent par les enveloppes générées.</summary>
    private static readonly StrategyBasedComWrappers Enveloppes = new();
    internal static T Objet<T>(nint p)
    {
        try { return (T)Enveloppes.GetOrCreateObjectForComInstance(p, CreateObjectFlags.UniqueInstance); }
        finally { Marshal.Release(p); }
    }
    internal static void Lacher(object? o) { if (o is ComObject c) c.FinalRelease(); }

    private static IMMDeviceEnumerator NouvelEnumerateur()
    {
        var hr = CoCreateInstance(Enumerateur, 0, 1, IidEnumerateur, out var p);
        return hr >= 0 ? Objet<IMMDeviceEnumerator>(p) : throw new InvalidOperationException(TrF($"audio de Windows indisponible (0x{hr:X8})"));
    }

    [GeneratedComInterface, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    internal partial interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(Sens flux, uint etats, out IMMDeviceCollection liste);
        [PreserveSig] int GetDefaultAudioEndpoint(Sens flux, int role, out IMMDevice appareil);
    }

    [GeneratedComInterface, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    internal partial interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int Item(uint i, out IMMDevice appareil);
    }

    [GeneratedComInterface, Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    internal partial interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid iid, uint contexte, nint parametres, out nint objet);
        [PreserveSig] int OpenPropertyStore(uint acces, out IPropertyStore proprietes);
    }

    [StructLayout(LayoutKind.Sequential)] internal struct Cle { public Guid Famille; public uint Numero; }
    [StructLayout(LayoutKind.Sequential)] internal struct Variante { public ushort Type, R1, R2, R3; public nint P, Q; }

    [GeneratedComInterface, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
    internal partial interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out Cle cle);
        [PreserveSig] int GetValue(ref Cle cle, out Variante valeur);
    }

    [StructLayout(LayoutKind.Sequential)] internal struct Format { public ushort Balise, Canaux; public uint Freq, OctetsParSec; public ushort Bloc, Bits, Extra; }

    [GeneratedComInterface, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    internal partial interface IAudioClient
    {
        [PreserveSig] int Initialize(int partage, uint drapeaux, long duree, long periode, ref Format format, nint session);
        [PreserveSig] int GetBufferSize(out uint images);
        [PreserveSig] int GetStreamLatency(out long latence);
        [PreserveSig] int GetCurrentPadding(out uint images);
        [PreserveSig] int IsFormatSupported(int partage, nint format, out nint proche);
        [PreserveSig] int GetMixFormat(out nint format);
        [PreserveSig] int GetDevicePeriod(out long habituelle, out long minimale);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(nint evenement);
        [PreserveSig] int GetService(in Guid iid, out nint service);
    }

    [GeneratedComInterface, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    internal partial interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint images, out nint donnees);
        [PreserveSig] int ReleaseBuffer(uint images, uint drapeaux);
    }

    [GeneratedComInterface, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
    internal partial interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out nint donnees, out uint images, out uint drapeaux, out ulong position, out ulong horloge);
        [PreserveSig] int ReleaseBuffer(uint images);
        [PreserveSig] int GetNextPacketSize(out uint images);
    }

    [LibraryImport("ole32.dll")] private static partial int PropVariantClear(ref Variante v);

    private static readonly Cle NomAmical = new() { Famille = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Numero = 14 };

    private static string Nom(IMMDevice d)
    {
        if (d.OpenPropertyStore(0, out var p) < 0) return "";
        try
        {
            var cle = NomAmical;
            if (p.GetValue(ref cle, out var v) < 0) return "";
            try { return v.Type == 31 ? Marshal.PtrToStringUni(v.P) ?? "" : ""; }
            finally { PropVariantClear(ref v); }
        }
        finally { Lacher(p); }
    }

    /// <summary>Appareils en service, par leur nom complet. L'appareil gardé n'est pas libéré : à faire par l'appelant.</summary>
    private static List<string> Parcourir(Sens s, Func<string, IMMDevice, bool>? garder = null)
    {
        var l = new List<string>();
        var e = NouvelEnumerateur();
        try
        {
            if (e.EnumAudioEndpoints(s, 1, out var liste) < 0) return l;
            try
            {
                liste.GetCount(out var n);
                for (uint i = 0; i < n; i++)
                {
                    if (liste.Item(i, out var d) < 0) continue;
                    var nom = Nom(d);
                    l.Add(nom);
                    if (garder?.Invoke(nom, d) != true) Lacher(d);
                }
            }
            finally { Lacher(liste); }
        }
        finally { Lacher(e); }
        return l;
    }

    public static List<string> Noms(Sens s) => Parcourir(s);

    /// <summary>winmm coupait les noms à 31 caractères : un nom gardé de cette façon retrouve son appareil.</summary>
    public static bool Meme(string complet, string garde) =>
        complet == garde || garde.Length == 31 && complet.StartsWith(garde, StringComparison.Ordinal);

    /// <param name="nom">null : l'appareil de Windows pour les communications.</param>
    public static IMMDevice? Trouver(Sens s, string? nom)
    {
        if (nom is null)
        {
            var e = NouvelEnumerateur();
            try { return e.GetDefaultAudioEndpoint(s, 2, out var d) >= 0 ? d : null; }
            finally { Lacher(e); }
        }
        IMMDevice? trouve = null;
        Parcourir(s, (n, d) => trouve is null && Meme(n, nom) && (trouve = d) is not null);
        return trouve;
    }
}

/// <summary>Un flux WASAPI, dans son propre fil, réveillé par Windows chaque fois qu'il faut des données ou qu'il en arrive.</summary>
internal sealed unsafe partial class FluxWasapi : IDisposable
{
    public delegate void Remplisseur(Span<short> sortie);
    public delegate void Receveur(ReadOnlySpan<short> entree, bool perte);

    private const uint ParEvenement = 0x00040000, ConvertirFormat = 0x80000000, BonneConversion = 0x08000000, Silence = 2, Discontinuite = 1;
    private static readonly Guid _client = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), _rendu = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), _capture = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

    [LibraryImport("avrt.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial nint AvSetMmThreadCharacteristicsW(string tache, ref uint index);
    [LibraryImport("avrt.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool AvRevertMmThreadCharacteristics(nint h);

    private readonly Wasapi.Sens _sens;
    private readonly string? _nom;
    private readonly Remplisseur? _remplir;
    private readonly Receveur? _recevoir;
    private readonly long _duree;
    private readonly AutoResetEvent _reveil = new(false);
    private readonly ManualResetEventSlim _pret = new();
    private readonly Thread _fil;
    private volatile bool _fin;
    private string? _echec;

    public string? Panne { get; private set; }
    /// <summary>Sortie : fois où Windows avait tout joué avant d'être resservi.</summary>
    public long Vides;

    /// <param name="nom">null : l'appareil de Windows.</param>
    public FluxWasapi(Wasapi.Sens sens, string? nom, Remplisseur? remplir, Receveur? recevoir, TimeSpan tampon)
    {
        (_sens, _nom, _remplir, _recevoir, _duree) = (sens, nom, remplir, recevoir, tampon.Ticks);
        // Les objets audio naissent et meurent dans ce fil, hors du fil de la fenêtre.
        _fil = new Thread(Tourner) { IsBackground = true, Name = "KeyBrad " + sens, Priority = ThreadPriority.Highest };
        _fil.Start();
        if (!_pret.Wait(TimeSpan.FromSeconds(5))) _echec = TrF($"« {nom ?? Tr("micro de Windows")} » ne répond pas");
        if (_echec is { } e) { Dispose(); throw new InvalidOperationException(e); }
    }

    private static void Verifier(int hr, string quoi)
    {
        if (hr < 0) throw new InvalidOperationException(unchecked((uint)hr) switch
        {
            0x8889000A => TrF($"« {quoi} » est déjà pris par une autre application en mode exclusif"),
            0x88890004 => TrF($"« {quoi} » a été débranché ou désactivé"),
            0x80070005 => Tr("Windows ne permet pas aux applications de bureau d'utiliser le micro (Paramètres, Confidentialité, Microphone)"),
            _ => TrF($"« {quoi} » refuse de s'ouvrir (0x{hr:X8})"),
        });
    }

    private void Tourner()
    {
        uint tache = 0;
        var mmcss = AvSetMmThreadCharacteristicsW("Pro Audio", ref tache);
        var quoi = _nom ?? Tr("micro de Windows");
        Wasapi.IMMDevice? appareil = null;
        Wasapi.IAudioClient? client = null;
        object? service = null;
        try
        {
            appareil = Wasapi.Trouver(_sens, _nom) ?? throw new InvalidOperationException(TrF($"« {quoi} » est absent"));
            Verifier(appareil.Activate(_client, 23, 0, out var o), quoi);
            client = Wasapi.Objet<Wasapi.IAudioClient>(o);
            var f = new Wasapi.Format { Balise = 1, Canaux = Melangeur.Canaux, Freq = Melangeur.Frequence, Bits = 16, Bloc = Melangeur.Canaux * 2, OctetsParSec = Melangeur.Frequence * Melangeur.Canaux * 2 };
            // Windows convertit lui-même vers le format de l'appareil, en bonne qualité.
            Verifier(client.Initialize(0, ParEvenement | ConvertirFormat | BonneConversion, _duree, 0, ref f, 0), quoi);
            Verifier(client.SetEventHandle(_reveil.SafeWaitHandle.DangerousGetHandle()), quoi);
            Verifier(client.GetBufferSize(out var taille), quoi);
            Verifier(client.GetService(_sens == Wasapi.Sens.Sortie ? _rendu : _capture, out var s), quoi);
            service = _sens == Wasapi.Sens.Sortie ? Wasapi.Objet<Wasapi.IAudioRenderClient>(s) : Wasapi.Objet<Wasapi.IAudioCaptureClient>(s);
            if (service is Wasapi.IAudioRenderClient r0 && r0.GetBuffer(taille, out _) >= 0) r0.ReleaseBuffer(taille, Silence);
            Verifier(client.Start(), quoi);
            _pret.Set();
            var silence = Array.Empty<short>();
            while (!_fin)
            {
                _reveil.WaitOne(200);
                if (_fin) break;
                if (service is Wasapi.IAudioRenderClient rendu)
                {
                    Verifier(client.GetCurrentPadding(out var attente), quoi);
                    if (attente == 0) Vides++;
                    var libre = taille - attente;
                    if (libre == 0) continue;
                    Verifier(rendu.GetBuffer(libre, out var p), quoi);
                    _remplir!(new Span<short>((void*)p, (int)libre * Melangeur.Canaux));
                    Verifier(rendu.ReleaseBuffer(libre, 0), quoi);
                }
                else if (service is Wasapi.IAudioCaptureClient capture)
                    for (uint n; capture.GetNextPacketSize(out n) >= 0 && n > 0;)
                    {
                        Verifier(capture.GetBuffer(out var p, out var images, out var drapeaux, out _, out _), quoi);
                        var longueur = (int)images * Melangeur.Canaux;
                        if ((drapeaux & Silence) != 0 && silence.Length < longueur) silence = new short[longueur];
                        _recevoir!((drapeaux & Silence) != 0 ? silence.AsSpan(0, longueur) : new ReadOnlySpan<short>((void*)p, longueur), (drapeaux & Discontinuite) != 0);
                        Verifier(capture.ReleaseBuffer(images), quoi);
                    }
            }
            client.Stop();
        }
        catch (Exception e) when (e is InvalidOperationException or COMException or InvalidCastException or ArgumentException)
        {
            if (_pret.IsSet) Panne = e.Message; else _echec = e.Message;
        }
        finally
        {
            Wasapi.Lacher(service);
            Wasapi.Lacher(client);
            Wasapi.Lacher(appareil);
            if (mmcss != 0) AvRevertMmThreadCharacteristics(mmcss);
            try { _pret.Set(); } catch (ObjectDisposedException) { }
        }
    }

    public void Dispose()
    {
        _fin = true;
        _reveil.Set();
        // Un fil qui ne s'arrête pas garde ses événements : les fermer le ferait planter.
        if (_fil.IsAlive && !_fil.Join(2000)) return;
        _reveil.Dispose();
        _pret.Dispose();
    }
}
