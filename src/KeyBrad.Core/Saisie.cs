using System.Runtime.InteropServices;

namespace KeyBrad.Core;

/// <summary>
/// Réunit les touches d'un raccourci, dans l'ordre où elles sont enfoncées. Rien n'est oublié quand un doigt se lève
/// trop tôt : c'est l'appelant qui décide que c'est fini, après un court silence. Sans lien avec Windows.
/// </summary>
/// <param name="dejaTenus">Modificateurs enfoncés juste avant le début : la main va souvent plus vite que l'écran.</param>
public sealed class Combinaison(IEnumerable<ushort> dejaTenus)
{
    public const int Maximum = 8;
    private readonly HashSet<ushort> _tenus = [.. dejaTenus];
    private readonly List<ushort> _modificateurs = [.. dejaTenus], _touches = [];

    public Combinaison() : this([]) { }

    public static Modificateurs De(ushort vk) => vk switch
    {
        0xA0 or 0xA1 or 0x10 => Modificateurs.Maj,
        0xA2 or 0xA3 or 0x11 => Modificateurs.Ctrl,
        0xA4 or 0xA5 or 0x12 => Modificateurs.Alt,
        0x5B or 0x5C => Modificateurs.Win,
        _ => 0,
    };

    /// <summary>Un modificateur seul (parler, courir…) est la touche elle-même, avec son côté.</summary>
    private bool Seul => _touches.Count == 0 && _modificateurs is [>= 0xA0 and <= 0xA4];

    public bool Vide => _touches.Count == 0 && _modificateurs.Count == 0;
    public bool Relachee => _tenus.Count == 0;
    public Modificateurs Mods => Seul ? 0 : _modificateurs.Aggregate((Modificateurs)0, (x, v) => x | De(v));
    public ushort Vk => Seul ? _modificateurs[0] : _touches.FirstOrDefault();
    /// <summary>Les touches ordinaires qui suivent la première.</summary>
    public ushort[] Suite => [.. _touches.Skip(1)];

    public void Recevoir(ushort vk, bool enfonce)
    {
        if (!enfonce)
        {
            _tenus.Remove(vk);
            // Alt Gr s'annonce « Ctrl gauche + Alt droit », sans toujours relâcher ce Ctrl-là.
            if (vk == 0xA5) _tenus.Remove(0xA2);
            return;
        }
        _tenus.Add(vk);
        var l = De(vk) != 0 ? _modificateurs : _touches;
        if (!l.Contains(vk) && l.Count < Maximum) l.Add(vk);
    }
}

/// <summary>Ce qui a été fait jusqu'ici ; <paramref name="Relachee"/> : plus aucune touche n'est tenue.</summary>
public sealed record RaccourciLu(Modificateurs Mods, ushort Vk, ushort[] Suite, bool Relachee);

/// <summary>
/// Capte le clavier le temps d'un raccourci. Ce qui est tapé n'arrive nulle part ailleurs : Alt + F4, Win + E
/// ou Alt + Tab peuvent donc se saisir sans agir. Le crochet vit sur son propre fil : Windows ne l'attend pas
/// longtemps et lui cache une touche si l'interface est occupée à se dessiner.
/// </summary>
public sealed partial class SaisieClavier : IDisposable
{
    private delegate nint Proc(int code, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)]
    private struct Frappe { public uint Vk, Scan, Drapeaux, Temps; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public nint Fenetre; public uint Type; public nint W, L; public uint Temps; public int X, Y, Prive; }

    private readonly Proc _proc; // gardé en vie tant que Windows peut l'appeler
    private readonly Action<RaccourciLu> _change;
    private readonly Combinaison _c;
    private readonly HashSet<ushort> _avalees = [], _dejaTenues = [];
    private readonly Thread _fil;
    private uint _idFil;

    public bool Active { get; private set; }

    /// <param name="change">Appelé sur le fil de capture à chaque touche enfoncée ou relâchée.</param>
    public SaisieClavier(Action<RaccourciLu> change)
    {
        (_change, _proc) = (change, Recevoir);
        for (ushort v = 8; v < 0xFF; v++) if (v is not (0x10 or 0x11 or 0x12) && (GetAsyncKeyState(v) & 0x8000) != 0) _dejaTenues.Add(v);
        // Entrée ou Espace, qui ont pu cliquer sur le bouton, ne font pas partie du raccourci ; Ctrl ou Maj, si.
        _c = new(_dejaTenues.Where(v => Combinaison.De(v) != 0));
        using var pret = new ManualResetEventSlim();
        _fil = new Thread(() => Capter(pret)) { IsBackground = true, Name = "Saisie d'un raccourci", Priority = ThreadPriority.Highest };
        _fil.Start();
        pret.Wait();
    }

    private void Capter(ManualResetEventSlim pret)
    {
        _idFil = GetCurrentThreadId();
        PeekMessage(out _, 0, 0, 0, 0); // crée la file de messages, pour que l'ordre d'arrêt ne se perde pas
        var crochet = SetWindowsHookEx(13, Marshal.GetFunctionPointerForDelegate(_proc), GetModuleHandle(0), 0);
        Active = crochet != 0;
        pret.Set();
        if (crochet == 0) return;
        while (GetMessage(out _, 0, 0, 0) > 0) { }
        UnhookWindowsHookEx(crochet);
    }

    private nint Recevoir(int code, nint w, nint l)
    {
        if (code < 0) return CallNextHookEx(0, code, w, l);
        var f = Marshal.PtrToStructure<Frappe>(l);
        var vk = (ushort)f.Vk;
        var enfonce = (f.Drapeaux & 0x80) == 0;
        // Windows a vu ces touches s'enfoncer : il doit aussi les voir se relâcher.
        var connue = _dejaTenues.Contains(vk) || !enfonce && !_avalees.Contains(vk);
        if (connue && !enfonce) _dejaTenues.Remove(vk);
        if (!connue) { if (enfonce) _avalees.Add(vk); else _avalees.Remove(vk); }
        if (vk is not (0 or 0xE7 or 0xFF) && (!connue || Combinaison.De(vk) != 0))
        {
            _c.Recevoir(vk, enfonce);
            if (!_c.Vide) _change(new(_c.Mods, _c.Vk, _c.Suite, _c.Relachee));
        }
        return connue ? CallNextHookEx(0, code, w, l) : 1;
    }

    public void Dispose()
    {
        if (Active) PostThreadMessage(_idFil, 0x12, 0, 0);
        Active = false;
        if (Thread.CurrentThread != _fil) _fil.Join(1000);
    }

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)] private static partial nint SetWindowsHookEx(int type, nint proc, nint module, uint fil);
    [LibraryImport("user32.dll")] private static partial int UnhookWindowsHookEx(nint h);
    [LibraryImport("user32.dll")] private static partial nint CallNextHookEx(nint h, int code, nint w, nint l);
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int vk);
    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")] private static partial int GetMessage(out Message m, nint fenetre, uint min, uint max);
    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")] private static partial int PeekMessage(out Message m, nint fenetre, uint min, uint max, uint retirer);
    [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")] private static partial int PostThreadMessage(uint fil, uint type, nint w, nint l);
    [LibraryImport("kernel32.dll")] private static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")] private static partial nint GetModuleHandle(nint nom);
}
