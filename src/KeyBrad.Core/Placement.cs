namespace KeyBrad.Core;

public readonly record struct Cadre(double X, double Y, double L, double H)
{
    public double Droite => X + L;
    public double Bas => Y + H;
    public bool Touche(Cadre a) => X < a.Droite && a.X < Droite && Y < a.Bas && a.Y < Bas;
}

/// <summary>Où poser la bulle de réglage : à côté de la touche, jamais dessus, jamais hors de la fenêtre.</summary>
public static class Placement
{
    public const double Ecart = 10;

    /// <param name="hauteurVoulue">Hauteur du contenu ; la bulle est réduite, et défile, si la place manque.</param>
    public static Cadre Calculer(Cadre touche, double largeur, double hauteurVoulue, Cadre zone)
    {
        var l = Math.Min(largeur, zone.L);
        var aDroite = zone.Droite - touche.Droite - Ecart;
        var aGauche = touche.X - Ecart - zone.X;
        if (aDroite >= l || aGauche >= l)
        {
            var h = Math.Min(hauteurVoulue, zone.H);
            // À hauteur de la touche, puis remontée juste ce qu'il faut.
            var y = Math.Clamp(touche.Y - 14, zone.Y, zone.Bas - h);
            return new(aDroite >= l ? touche.Droite + Ecart : touche.X - Ecart - l, y, l, h);
        }
        // Touche très large (Espace) : au-dessus ou en dessous, là où il y a le plus de place.
        var dessus = touche.Y - Ecart - zone.Y;
        var dessous = zone.Bas - touche.Bas - Ecart;
        var x = Math.Clamp(touche.X + touche.L / 2 - l / 2, zone.X, zone.Droite - l);
        if (dessus >= dessous)
        {
            var h = Math.Max(0, Math.Min(hauteurVoulue, dessus));
            return new(x, touche.Y - Ecart - h, l, h);
        }
        return new(x, touche.Bas + Ecart, l, Math.Max(0, Math.Min(hauteurVoulue, dessous)));
    }
}
