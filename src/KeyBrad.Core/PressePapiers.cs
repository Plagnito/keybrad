using System.Runtime.InteropServices;
using System.Text;

namespace KeyBrad.Core;

public interface IPressePapiers
{
    /// <summary>Copie ce fichier, comme Ctrl + C dans l'Explorateur.</summary>
    /// <returns>Remet ce qui était copié avant, sauf si autre chose a été copié entre-temps.</returns>
    Action Prendre(string fichier);
}

/// <summary>
/// Le presse-papiers de Windows, directement : KeyBrad en garde le contenu le temps d'un collage, dans tous ses formats.
/// Rien n'en est lu, écrit sur le disque ni montré, et l'historique de Windows (Win + V) n'en reçoit pas de copie.
/// </summary>
public sealed unsafe partial class PressePapiersWindows : IPressePapiers
{
    private const uint Fichiers = 15; // CF_HDROP

    [LibraryImport("user32.dll", SetLastError = true)] private static partial int OpenClipboard(nint fenetre);
    [LibraryImport("user32.dll")] private static partial int CloseClipboard();
    [LibraryImport("user32.dll")] private static partial int EmptyClipboard();
    [LibraryImport("user32.dll")] private static partial uint EnumClipboardFormats(uint format);
    [LibraryImport("user32.dll")] private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial nint SetClipboardData(uint format, nint donnees);
    [LibraryImport("user32.dll")] private static partial uint GetClipboardSequenceNumber();
    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterClipboardFormat(string nom);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalAlloc(uint options, nuint taille);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalFree(nint h);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalLock(nint h);
    [LibraryImport("kernel32.dll")] private static partial int GlobalUnlock(nint h);
    [LibraryImport("kernel32.dll")] private static partial nuint GlobalSize(nint h);

    public Action Prendre(string fichier)
    {
        List<(uint, byte[])> avant = [];
        Ouvert(() =>
        {
            avant = Lire();
            Ecrire([(Fichiers, Liste(fichier)), (RegisterClipboardFormat("Preferred DropEffect"), [1, 0, 0, 0])]);
        });
        var numero = GetClipboardSequenceNumber();
        return () => Ouvert(() => { if (GetClipboardSequenceNumber() == numero) Ecrire(avant); });
    }

    /// <summary>Un seul programme l'ouvre à la fois : on insiste un peu.</summary>
    internal static void Ouvert(Action faire)
    {
        for (var essai = 0; OpenClipboard(0) == 0; essai++)
        {
            if (essai == 20) throw new InvalidOperationException(Tr("le presse-papiers est occupé par un autre programme"));
            Thread.Sleep(15);
        }
        try { faire(); } finally { _ = CloseClipboard(); }
    }

    /// <summary>Tout ce qui est copié, sauf les objets graphiques, dont Windows donne aussi une version en octets.</summary>
    internal static List<(uint, byte[])> Lire()
    {
        // Des poignées d'OLE vers le programme d'origine : recopiées, elles ne mènent plus à rien.
        uint ole = RegisterClipboardFormat("DataObject"), prive = RegisterClipboardFormat("Ole Private Data");
        var l = new List<(uint, byte[])>();
        for (var f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f))
        {
            if (f is 2 or 3 or 9 or 14 or (>= 0x80 and <= 0x8E) or (>= 0x200 and <= 0x3FF) || f == ole || f == prive) continue;
            var h = GetClipboardData(f);
            if (h == 0 || GlobalSize(h) is 0 or > int.MaxValue) continue;
            var p = GlobalLock(h);
            if (p == 0) continue;
            try { l.Add((f, new ReadOnlySpan<byte>((void*)p, (int)GlobalSize(h)).ToArray())); }
            finally { _ = GlobalUnlock(h); }
        }
        return l;
    }

    internal static void Ecrire(List<(uint Format, byte[] Octets)> l)
    {
        _ = EmptyClipboard();
        if (l.Count == 0) return;
        foreach (var (f, o) in l) Poser(f, o);
        // Un passage, pas une copie de l'utilisateur : ni historique, ni envoi vers ses autres appareils.
        foreach (var nom in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
        {
            var f = RegisterClipboardFormat(nom);
            if (l.All(x => x.Format != f)) Poser(f, new byte[4]);
        }
    }

    private static void Poser(uint format, byte[] octets)
    {
        var h = GlobalAlloc(2, (nuint)octets.Length);
        var p = h == 0 ? 0 : GlobalLock(h);
        if (p == 0) throw new InvalidOperationException(Tr("Windows a refusé la copie"));
        octets.CopyTo(new Span<byte>((void*)p, octets.Length));
        _ = GlobalUnlock(h);
        if (SetClipboardData(format, h) != 0) return; // Windows en est maintenant propriétaire
        _ = GlobalFree(h);
        throw new InvalidOperationException(Tr("Windows a refusé la copie"));
    }

    /// <summary>Une liste d'un fichier (DROPFILES) : un en-tête de 20 octets, le chemin, et deux zéros.</summary>
    private static byte[] Liste(string fichier)
    {
        var chemin = Encoding.Unicode.GetBytes(Path.GetFullPath(fichier) + "\0\0");
        var r = new byte[20 + chemin.Length];
        r[0] = 20; // où commence le chemin
        r[16] = 1; // en Unicode
        chemin.CopyTo(r, 20);
        return r;
    }
}
