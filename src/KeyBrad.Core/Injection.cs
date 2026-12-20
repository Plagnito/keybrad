using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace KeyBrad.Core;

public interface ISortieClavier
{
    void Envoyer(ushort vk, bool enfoncer);
    /// <summary>Écrit un signe, quelle que soit la disposition du clavier.</summary>
    void Ecrire(char signe);
}

/// <summary>Envoi réel par SendInput, avec le code matériel que lisent la plupart des jeux.</summary>
public sealed partial class SortieWindows : ISortieClavier
{
    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput { public ushort Vk, Scan; public uint Flags, Time; public nint Extra; }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KeybdInput K; }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint SendInput(uint n, ref Input i, int taille);

    private static bool Etendue(ushort vk) => vk is (>= 0x21 and <= 0x28) or 0x2C or 0x2D or 0x2E
        or 0x5B or 0x5C or 0x6F or 0x90 or 0xA3 or 0xA5 or (>= 0xAD and <= 0xB7);

    public void Envoyer(ushort vk, bool enfoncer)
    {
        var i = new Input { Type = 1 };
        i.K.Vk = vk;
        i.K.Scan = vk switch
        {
            0x2C => 0x37, // Impr. écran et Pause : Windows ne rend pas le code que leur clavier envoie
            0x13 => 0x45,
            // Leur code dépend de la langue pour Windows, pas pour un jeu qui lit le clavier.
            _ when TouchesEnPlus.Rares.FirstOrDefault(r => r.Vk == vk).Code is > 0 and var c => c,
            _ => (ushort)(TouchesWindows.MapVirtualKey(vk, 0) & 0xFF),
        };
        i.K.Flags = (Etendue(vk) ? 1u : 0) | (enfoncer ? 0 : 2u);
        if (SendInput(1, ref i, Marshal.SizeOf<Input>()) != 1 && enfoncer)
            throw new InvalidOperationException(Tr("Windows a refusé la touche simulée"));
    }

    public void Ecrire(char signe)
    {
        // Appui et relâchement partent ensemble : rien ne reste enfoncé si KeyBrad s'arrête ici.
        Span<Input> i = stackalloc Input[2];
        i.Clear();
        (i[0].Type, i[0].K.Scan, i[0].K.Flags) = (1, signe, 4);
        (i[1].Type, i[1].K.Scan, i[1].K.Flags) = (1, signe, 4 | 2);
        if (SendInput(2, ref i[0], Marshal.SizeOf<Input>()) != 2) throw new InvalidOperationException(Tr("Windows a refusé le texte"));
    }
}

/// <summary>
/// Compte les touches simulées encore enfoncées. Le compte est aussi écrit dans une mémoire
/// partagée que lit le processus gardien : il les relâche si KeyBrad est tué brutalement.
/// </summary>
public sealed class TouchesTenues : IDisposable
{
    private readonly ISortieClavier _sortie;
    private readonly int[] _compte = new int[256];
    private readonly MemoryMappedFile? _carte;
    private readonly MemoryMappedViewAccessor? _vue;
    private readonly object _verrou = new();

    public TouchesTenues(ISortieClavier sortie, string? nomPartage = null)
    {
        _sortie = sortie;
        if (nomPartage is null) return;
        _carte = MemoryMappedFile.CreateOrOpen(nomPartage, 256);
        _vue = _carte.CreateViewAccessor(0, 256);
    }

    private void Marquer(int vk, byte v) => _vue?.Write(vk, v);

    public void Enfoncer(ushort vk)
    {
        lock (_verrou)
        {
            if (_compte[vk & 0xFF] == 0)
            {
                Marquer(vk & 0xFF, 1); // avant l'envoi : mieux vaut relâcher une touche de trop
                try { _sortie.Envoyer(vk, true); }
                catch { Marquer(vk & 0xFF, 0); throw; }
            }
            _compte[vk & 0xFF]++;
        }
    }

    public void Ecrire(char signe) { lock (_verrou) _sortie.Ecrire(signe); }

    public void Relacher(ushort vk)
    {
        lock (_verrou)
        {
            if (_compte[vk & 0xFF] == 0 || --_compte[vk & 0xFF] > 0) return;
            _sortie.Envoyer(vk, false);
            Marquer(vk & 0xFF, 0);
        }
    }

    public void ToutRelacher()
    {
        lock (_verrou)
            for (var vk = 255; vk > 0; vk--)
            {
                if (_compte[vk] == 0) continue;
                _compte[vk] = 0;
                _sortie.Envoyer((ushort)vk, false);
                Marquer(vk, 0);
            }
    }

    public int Nombre { get { lock (_verrou) return _compte.Count(c => c > 0); } }

    public void Dispose()
    {
        ToutRelacher();
        _vue?.Dispose();
        _carte?.Dispose();
    }
}

/// <summary>Second processus minuscule : attend la mort de KeyBrad et relâche ce qui restait enfoncé.</summary>
public static class Gardien
{
    public static string NomPartage(int pid) => $@"Local\KeyBrad.TouchesTenues.{pid}";

    public static void Veiller(int pid, ISortieClavier sortie)
    {
        using var carte = MemoryMappedFile.CreateOrOpen(NomPartage(pid), 256);
        using var vue = carte.CreateViewAccessor(0, 256);
        try
        {
            using var parent = Process.GetProcessById(pid);
            parent.WaitForExit();
        }
        catch (ArgumentException) { /* déjà parti */ }
        for (var vk = 255; vk > 0; vk--)
        {
            if (vue.ReadByte(vk) == 0) continue;
            sortie.Envoyer((ushort)vk, false);
            vue.Write(vk, (byte)0);
        }
    }
}
