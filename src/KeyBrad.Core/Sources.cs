using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KeyBrad.Core;

/// <summary>Touche vue sur un clavier précis, désigné par son interface USB.</summary>
public readonly record struct FrappeBrute(string Interface, byte Usage, bool Enfonce);

/// <summary>
/// Écoute Raw Input : dit QUEL clavier a frappé, sans pouvoir l'empêcher d'écrire dans Windows.
/// Sert à choisir le clavier et au mode essai, jamais à réserver.
/// </summary>
public sealed partial class SourceRaw : IDisposable
{
    private delegate nint ProcFenetre(nint h, uint m, nint w, nint l);

    [StructLayout(LayoutKind.Sequential)]
    private struct Classe
    {
        public uint Style; public nint Proc; public int ExtraClasse, ExtraFenetre;
        public nint Instance, Icone, Curseur, Fond, Menu, Nom;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public nint H; public uint M; public nint W, L; public uint Temps; public int X, Y; public uint Prive; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Inscription { public ushort Page, Usage; public uint Drapeaux; public nint Cible; }

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassW")] private static partial ushort RegisterClass(in Classe c);
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint ex, string classe, string titre, uint style, int x, int y, int l, int h, nint parent, nint menu, nint inst, nint p);
    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")] private static partial nint DefWindowProc(nint h, uint m, nint w, nint l);
    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")] private static partial int GetMessage(out Message m, nint h, uint min, uint max);
    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")] private static partial nint DispatchMessage(in Message m);
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")] private static partial int PostMessage(nint h, uint m, nint w, nint l);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial int RegisterRawInputDevices(in Inscription i, uint n, int taille);
    [LibraryImport("user32.dll")] private static partial int GetRawInputData(nint h, uint commande, [Out] byte[] donnees, ref int taille, int enTete);
    [LibraryImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] private static partial int GetRawInputDeviceInfo(nint h, uint commande, [Out] char[]? d, ref int taille);

    private const uint WM_INPUT = 0xFF, WM_FIN = 0x8001;
    private readonly ProcFenetre _proc;
    private readonly Dictionary<nint, string> _interfaces = [];
    private readonly Thread _fil;
    private nint _fenetre;

    /// <summary>Appelé sur le fil d'écoute : ne rien y faire de long.</summary>
    public event Action<FrappeBrute>? Frappe;
    /// <summary>Clavier débranché : aucun relâchement ne viendra plus de ses touches.</summary>
    public event Action<string>? Debranche;

    public SourceRaw()
    {
        _proc = Recevoir;
        using var pret = new ManualResetEventSlim();
        _fil = new Thread(() => Boucle(pret)) { IsBackground = true, Name = "KeyBrad.RawInput" };
        _fil.Start();
        pret.Wait(5000);
    }

    private void Boucle(ManualResetEventSlim pret)
    {
        var nom = "KeyBrad.Ecoute." + Guid.NewGuid().ToString("N");
        var pNom = Marshal.StringToHGlobalUni(nom);
        var c = new Classe { Proc = Marshal.GetFunctionPointerForDelegate(_proc), Nom = pNom };
        RegisterClass(in c);
        _fenetre = CreateWindowEx(0, nom, "", 0, 0, 0, 0, 0, -3 /* fenêtre de messages seulement */, 0, 0, 0);
        var i = new Inscription { Page = 1, Usage = 6, Drapeaux = 0x2100 /* même hors du premier plan, et prévenir des débranchements */, Cible = _fenetre };
        RegisterRawInputDevices(in i, 1, Marshal.SizeOf<Inscription>());
        pret.Set();
        while (GetMessage(out var m, 0, 0, 0) > 0)
        {
            if (m.M == WM_FIN) break;
            DispatchMessage(in m);
        }
        var fin = new Inscription { Page = 1, Usage = 6, Drapeaux = 1 };
        RegisterRawInputDevices(in fin, 1, Marshal.SizeOf<Inscription>());
    }

    private nint Recevoir(nint h, uint m, nint w, nint l)
    {
        if (m == WM_INPUT) Lire(l);
        // Windows annonce le départ par la même poignée ; l'appareil n'existe déjà plus, son nom vient du cache.
        if (m == 0xFE && w == 2 && _interfaces.Remove(l, out var parti) && parti != "") Debranche?.Invoke(parti);
        return DefWindowProc(h, m, w, l);
    }

    private void Lire(nint l)
    {
        var d = new byte[128];
        var taille = d.Length;
        if (GetRawInputData(l, 0x10000003, d, ref taille, 24) <= 0 || BitConverter.ToUInt32(d, 0) != 1) return;
        var appareil = (nint)BitConverter.ToInt64(d, 8);
        if (appareil == 0) return; // touche simulée, la nôtre comprise : aucune boucle possible
        var code = BitConverter.ToUInt16(d, 24);
        var drapeaux = BitConverter.ToUInt16(d, 26);
        var usage = CodesMateriels.VersUsage(code, drapeaux, BitConverter.ToUInt16(d, 30));
        if (usage == 0) return;
        if (!_interfaces.TryGetValue(appareil, out var iface)) _interfaces[appareil] = iface = InterfaceUsb(appareil);
        if (iface != "") Frappe?.Invoke(new(iface, usage, (drapeaux & 1) == 0));
    }

    private static string InterfaceUsb(nint appareil)
    {
        var n = 0;
        GetRawInputDeviceInfo(appareil, 0x20000007, null, ref n);
        if (n <= 0) return "";
        var c = new char[n];
        GetRawInputDeviceInfo(appareil, 0x20000007, c, ref n);
        return PiloteClavier.InterfaceDepuisChemin(new string(c).TrimEnd('\0')) ?? "";
    }

    /// <summary>Attend la fin du fil : sa désinscription, tardive, annulerait celle d'une écoute suivante.</summary>
    public void Dispose()
    {
        if (_fenetre != 0) PostMessage(_fenetre, WM_FIN, 0, 0);
        if (Thread.CurrentThread != _fil) _fil.Join(2000);
    }
}

/// <summary>Codes matériels (jeu 1) vers codes HID, pour parler la même langue que WinUSB.</summary>
public static class CodesMateriels
{
    private static readonly Dictionary<int, byte> Table = Construire();

    private static Dictionary<int, byte> Construire()
    {
        var t = new Dictionary<int, byte>();
        byte[] lettres = [0x1E, 0x30, 0x2E, 0x20, 0x12, 0x21, 0x22, 0x23, 0x17, 0x24, 0x25, 0x26, 0x32, 0x31, 0x18, 0x19, 0x10, 0x13, 0x1F, 0x14, 0x16, 0x2F, 0x11, 0x2D, 0x15, 0x2C];
        for (var i = 0; i < 26; i++) t[lettres[i]] = (byte)(0x04 + i);
        for (var i = 0; i < 10; i++) t[0x02 + i] = (byte)(0x1E + i);
        for (var i = 0; i < 10; i++) t[0x3B + i] = (byte)(0x3A + i);
        (int, byte)[] reste = [(0x1C, 0x28), (0x01, 0x29), (0x0E, 0x2A), (0x0F, 0x2B), (0x39, 0x2C), (0x0C, 0x2D), (0x0D, 0x2E), (0x1A, 0x2F), (0x1B, 0x30),
            (0x2B, 0x32), (0x27, 0x33), (0x28, 0x34), (0x29, 0x35), (0x33, 0x36), (0x34, 0x37), (0x35, 0x38), (0x3A, 0x39), (0x57, 0x44), (0x58, 0x45),
            (0xE037, 0x46), (0x54, 0x46), (0x46, 0x47), (0xE052, 0x49), (0xE047, 0x4A), (0xE049, 0x4B), (0xE053, 0x4C), (0xE04F, 0x4D), (0xE051, 0x4E),
            (0xE04D, 0x4F), (0xE04B, 0x50), (0xE050, 0x51), (0xE048, 0x52), (0x45, 0x53), (0xE045, 0x53), (0xE035, 0x54), (0x37, 0x55), (0x4A, 0x56), (0x4E, 0x57),
            (0xE01C, 0x58), (0x4F, 0x59), (0x50, 0x5A), (0x51, 0x5B), (0x4B, 0x5C), (0x4C, 0x5D), (0x4D, 0x5E), (0x47, 0x5F), (0x48, 0x60), (0x49, 0x61),
            (0x52, 0x62), (0x53, 0x63), (0x56, 0x64), (0xE05D, 0x65), (0x1D, 0xE0), (0x2A, 0xE1), (0x38, 0xE2), (0xE05B, 0xE3), (0xE01D, 0xE4),
            (0x36, 0xE5), (0xE038, 0xE6), (0xE05C, 0xE7),
            (0xE046, 0x48), (0xE05E, 0x66), (0x59, 0x67), (0x76, 0x73)];
        for (var i = 0; i < 11; i++) t[0x64 + i] = (byte)(0x68 + i); // F13 à F23
        foreach (var (c, u) in reste) t[c] = u;
        return t;
    }

    /// <summary>
    /// Pause arrive en deux morceaux qui ressemblent à Ctrl puis à Verr num, et Windows ajoute de faux
    /// Maj autour du pavé numérique : ces morceaux portent la touche virtuelle 255.
    /// </summary>
    public static byte VersUsage(ushort code, ushort drapeaux, ushort vk)
    {
        if ((drapeaux & 4) != 0) return vk == 0x13 ? (byte)0x48 : (byte)0;
        if (vk == 0xFF && code is (0x1D or 0x2A or 0x36 or 0x45)) return 0;
        return VersUsage(code, (drapeaux & 2) != 0);
    }

    public static byte VersUsage(ushort code, bool etendu) => Table.GetValueOrDefault(etendu ? 0xE000 | code : code);
}

/// <summary>
/// Lit le clavier réservé par WinUSB. Rien n'arrive plus à Windows par cette interface.
/// Essaie de se reconnecter tout seul après un débranchement ou une mise en veille.
/// </summary>
public sealed partial class SourceWinUsb : IDisposable
{
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW")]
    private static partial uint TailleListe(out int n, in Guid g, nint id, uint drapeaux);
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW")]
    private static partial uint Liste(in Guid g, nint id, [Out] char[] tampon, int n, uint drapeaux);
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateFile(string chemin, uint acces, uint partage, nint sec, uint creation, uint attributs, nint modele);
    [LibraryImport("winusb.dll", SetLastError = true)] private static partial int WinUsb_Initialize(SafeFileHandle f, out nint h);
    [LibraryImport("winusb.dll")] private static partial int WinUsb_Free(nint h);
    [LibraryImport("winusb.dll")] private static partial int WinUsb_QueryInterfaceSettings(nint h, byte alt, [Out] byte[] descripteur);
    [LibraryImport("winusb.dll")] private static partial int WinUsb_QueryPipe(nint h, byte alt, byte index, out Tuyau t);
    [LibraryImport("winusb.dll", SetLastError = true)] private static partial int WinUsb_ReadPipe(nint h, byte tuyau, [Out] byte[] d, int taille, out int lus, nint recouvert);
    [LibraryImport("winusb.dll")] private static partial int WinUsb_AbortPipe(nint h, byte tuyau);
    [LibraryImport("winusb.dll")] private static partial int WinUsb_ControlTransfer(nint h, ulong demande, nint d, int taille, out int n, nint recouvert);

    [StructLayout(LayoutKind.Sequential)]
    private struct Tuyau { public int Type; public byte Id; public ushort TailleMax; public byte Intervalle; }

    private readonly object _verrou = new();
    private readonly ManualResetEvent _fin = new(false);
    /// <summary>
    /// Levé par KeyBrad.Pilote pendant qu'il rend le clavier : tant qu'un programme tient l'appareil
    /// ouvert, Windows peut refuser de changer de pilote sans redémarrer.
    /// </summary>
    private readonly EventWaitHandle _lacher = new(false, EventResetMode.ManualReset, PiloteClavier.NomSignalLacher);
    private readonly Thread _fil;
    private nint _usb;
    private byte _tuyau;

    public event Action<byte, bool>? Touche;
    /// <summary>Vrai à la connexion ; faux au débranchement : les touches tenues doivent être relâchées.</summary>
    public event Action<bool>? Connexion;
    public bool Connecte { get; private set; }

    private string _cible = "";
    /// <summary>Interface du clavier à lire ; vide = aucun. En changer coupe la lecture en cours.</summary>
    public string Cible
    {
        get { lock (_verrou) return _cible; }
        set
        {
            lock (_verrou)
            {
                if (_cible.Equals(value, StringComparison.OrdinalIgnoreCase)) return;
                _cible = value;
                if (_usb != 0) WinUsb_AbortPipe(_usb, _tuyau);
            }
        }
    }

    public SourceWinUsb()
    {
        _fil = new Thread(Boucle) { IsBackground = true, Name = "KeyBrad.WinUSB", Priority = ThreadPriority.AboveNormal };
        _fil.Start();
        new Thread(Surveiller) { IsBackground = true, Name = "KeyBrad.Lacher" }.Start();
    }

    private void Surveiller()
    {
        while (WaitHandle.WaitAny([_fin, _lacher]) == 1)
        {
            lock (_verrou) if (_usb != 0) WinUsb_AbortPipe(_usb, _tuyau);
            if (_fin.WaitOne(100)) return;
        }
    }

    private string? Chercher()
    {
        if (Cible is not { Length: > 0 } cible) return null;
        var g = PiloteClavier.GuidInterface;
        if (TailleListe(out var n, in g, 0, 0) != 0 || n <= 1) return null;
        var t = new char[n];
        if (Liste(in g, 0, t, n, 0) != 0) return null;
        return new string(t).Split('\0').FirstOrDefault(c => PiloteClavier.CheminAutorise(c, cible));
    }

    private void Boucle()
    {
        while (!_fin.WaitOne(0))
        {
            try { if (!_lacher.WaitOne(0) && Chercher() is { } chemin) LireJusquaPanne(chemin); }
            catch (Exception e) when (e is ExternalException or ObjectDisposedException or DllNotFoundException) { }
            if (_fin.WaitOne(1000)) return;
        }
    }

    /// <summary>Demande de classe HID sans données, adressée à l'interface 0.</summary>
    private static ulong Demande(byte code, ushort valeur) => 0x21u | ((ulong)code << 8) | ((ulong)valeur << 16);

    private void LireJusquaPanne(string chemin)
    {
        using var f = new SafeFileHandle(CreateFile(chemin, 0xC0000000, 3, 0, 3, 0x40000080, 0), true);
        if (f.IsInvalid || WinUsb_Initialize(f, out var usb) == 0) return;
        try
        {
            var desc = new byte[9];
            if (WinUsb_QueryInterfaceSettings(usb, 0, desc) == 0) return;
            byte tuyau = 0;
            ushort paquet = 0;
            for (byte i = 0; i < desc[4]; i++)
                if (WinUsb_QueryPipe(usb, 0, i, out var t) != 0 && t.Type == 3 && (t.Id & 0x80) != 0) { (tuyau, paquet) = (t.Id, t.TailleMax); break; }
            if (tuyau == 0) return;

            // Protocole de démarrage (8 octets, format fixe), et rapport seulement quand ça change.
            WinUsb_ControlTransfer(usb, Demande(0x0B, 0), 0, 0, out _, 0);
            WinUsb_ControlTransfer(usb, Demande(0x0A, 0), 0, 0, out _, 0);
            // Voyants éteints, Verr num compris : allumé, il transforme une partie des lettres en pavé numérique.
            unsafe { byte eteints = 0; WinUsb_ControlTransfer(usb, Demande(0x09, 0x0200) | 1UL << 48, (nint)(&eteints), 1, out _, 0); }

            lock (_verrou)
            {
                if (_fin.WaitOne(0)) return;
                _usb = usb;
                _tuyau = tuyau;
            }
            var decodeur = new DecodeurClavier();
            Connecte = true;
            Connexion?.Invoke(true);
            try
            {
                // Un seul paquet par lecture : avec un tampon plus grand, Windows attend de le remplir, donc
                // plusieurs touches, avant de rendre la main.
                var d = new byte[Math.Max((int)paquet, 8)];
                while (WinUsb_ReadPipe(usb, tuyau, d, d.Length, out var lus, 0) != 0)
                    foreach (var (usage, enfonce) in decodeur.Lire(d.AsSpan(0, lus)))
                        Touche?.Invoke(usage, enfonce);
            }
            finally
            {
                Connecte = false;
                Connexion?.Invoke(false);
            }
        }
        finally
        {
            lock (_verrou) _usb = 0;
            WinUsb_Free(usb);
        }
    }

    public void Dispose()
    {
        lock (_verrou)
        {
            _fin.Set();
            if (_usb != 0) WinUsb_AbortPipe(_usb, _tuyau); // débloque la lecture en attente
        }
        _fil.Join(2000);
    }
}
