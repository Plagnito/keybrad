using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Deux vrais claviers hors normes, refaits geste par geste : pour les images et les essais.</summary>
internal static class ExemplesDessin
{
    private static void Taper(EditeurDessin e, params byte[] codes) { foreach (var c in codes) e.Appuyer(c); }
    private static void Muettes(EditeurDessin e, int n) { while (n-- > 0) e.AjouterSansCode(); }

    /// <summary>Demi-clavier de jeu, avec trois touches de macro à gauche.</summary>
    public static void Demi(EditeurDessin e)
    {
        Taper(e, 0x29, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E);
        e.Choisir("Echap");
        e.Ecarter(1);
        e.RangeeSuivante();
        Taper(e, 0x35, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23);
        e.Choisir(e.Dessin.Rangees[1].Touches[0].Id);
        e.Ecarter(1);
        e.Espacer(.2);
        foreach (var codes in new byte[][] { [0x2B, 0x14, 0x1A, 0x08, 0x15, 0x17], [0x39, 0x04, 0x16, 0x07, 0x09, 0x0A], [0xE1, 0x1D, 0x1B, 0x06, 0x19, 0x05] })
        {
            e.RangeeSuivante();
            Muettes(e, 1);
            Taper(e, codes);
        }
        e.RangeeSuivante();
        Taper(e, 0xE0);
        e.Ecarter(1);
        Muettes(e, 1);
        Taper(e, 0xE2, 0x2C);
        e.Elargir(-2);
    }

    /// <summary>Clavier complet, Entrée sur une rangée, rangée multimédia au-dessus.</summary>
    public static void Grand(EditeurDessin e)
    {
        Muettes(e, 10);
        e.Choisir("Z6");
        e.Ecarter(5);
        e.RangeeSuivante();
        Taper(e, 0x29, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48);
        e.RangeeSuivante();
        Taper(e, 0x35, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2D, 0x2E, 0x2A, 0x49, 0x4A, 0x4B, 0x53, 0x54, 0x55, 0x56);
        e.Espacer(.2);
        e.RangeeSuivante();
        Taper(e, 0x2B, 0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13, 0x2F, 0x30, 0x31);
        e.Elargir(.5);
        Taper(e, 0x4C, 0x4D, 0x4E, 0x5F, 0x60, 0x61, 0x57);
        e.RangeeSuivante();
        Taper(e, 0x39, 0x04, 0x16, 0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x33, 0x34, 0x28, 0x5C, 0x5D, 0x5E);
        e.RangeeSuivante();
        Taper(e, 0xE1);
        e.Elargir(1);
        Taper(e, 0x1D, 0x1B, 0x06, 0x19, 0x05, 0x11, 0x10, 0x36, 0x37, 0x38, 0xE5, 0x52, 0x59, 0x5A, 0x5B, 0x58);
        e.RangeeSuivante();
        Taper(e, 0xE0, 0xE3, 0xE2, 0x2C, 0xE6);
        Muettes(e, 2);
        Taper(e, 0xE4, 0x50, 0x51, 0x4F, 0x62, 0x63);
    }

    public static IEnumerable<(string Id, string Texte)> Etiquettes(EditeurDessin e) =>
        e.Dessin.Rangees.Count == 6 ? [("Z1", "G1"), ("Z2", "G2"), ("Z3", "G3"), ("Z4", "Fn")] : [("Z11", "Fn"), ("Z12", "Lumière")];
}
