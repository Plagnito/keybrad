using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

public static class Dessin
{
    private static readonly ConcurrentDictionary<Color, SolidColorBrush> Pinceaux = new();

    public static Color Couleur(string hexa)
    {
        try { return (Color)ColorConverter.ConvertFromString(hexa); }
        catch (FormatException) { return Colors.Gray; }
    }

    public static Color Melange(Color a, Color b, double part) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));

    public static Brush Pinceau(Color c) => Pinceaux.GetOrAdd(c, x => { var p = new SolidColorBrush(x); p.Freeze(); return p; });

    /// <summary>Contour arrondi d'une touche ; Entrée est en équerre, comme sur le vrai clavier.</summary>
    public static Geometry Touche(TouchePhysique t)
    {
        const double r = 7;
        if (!t.EstEntree)
        {
            var rect = new RectangleGeometry(new Rect(0, 0, t.L, t.H), r, r);
            rect.Freeze();
            return rect;
        }
        double g = t.Retrait, h = t.HautH;
        Point[] p = [new(0, 0), new(t.L, 0), new(t.L, t.H), new(g, t.H), new(g, h), new(0, h)];
        var geo = new StreamGeometry();
        using (var c = geo.Open())
            for (var i = 0; i < p.Length; i++)
            {
                Point avant = p[(i + p.Length - 1) % p.Length], coin = p[i], apres = p[(i + 1) % p.Length];
                Vector v1 = coin - avant, v2 = apres - coin;
                v1.Normalize();
                v2.Normalize();
                if (i == 0) c.BeginFigure(coin - v1 * r, true, true); else c.LineTo(coin - v1 * r, true, true);
                c.ArcTo(coin + v2 * r, new Size(r, r), 0, false, Vector.CrossProduct(v1, v2) > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
            }
        geo.Freeze();
        return geo;
    }
}

public sealed record Teinte(string Nom, string Hexa)
{
    public Brush Pinceau => Dessin.Pinceau(Dessin.Couleur(Hexa == "" ? "#3A4049" : Hexa));
    public static IReadOnlyList<Teinte> Toutes { get; } =
    [
        new(Tr("Neutre"), ""), new(Tr("Ambre"), "#D99A3E"), new(Tr("Corail"), "#D7695A"), new(Tr("Rose"), "#C4668F"), new(Tr("Violet"), "#8A78CC"),
        new(Tr("Bleu"), "#4F86D1"), new(Tr("Turquoise"), "#3C9F9C"), new(Tr("Vert"), "#68A45C"), new(Tr("Ardoise"), "#7C8694"),
    ];
}

/// <summary>Une sorte d'action proposée à l'utilisateur.</summary>
public sealed record Famille(string Titre, string Icone, string Aide, Func<Etape> Creer)
{
    private static string G(int c) => ((char)c).ToString();

    /// <summary>
    /// Les commandes d'un logiciel arrivent avec un preset, sans toucher au programme. Ajouter une vraie famille : une classe <see cref="Etape"/> et son type JSON dans
    /// Modele.cs, son exécution dans Moteur.cs, son éditeur dans MainWindow.xaml, et une ligne ici.
    /// </summary>
    public static Famille Caractere { get; } = new(Tr("Caractère spécial"), G(0xE899), Tr("N'importe quel caractère, même absent de votre clavier : é, €, ñ, →, émojis…"), () => new EtapeTexte());

    /// <summary>Commandes d'un logiciel connu.</summary>
    public static Famille Pour(Logiciel x) => new(x.Nom, x.Groupes[0].Icone is { Length: 1 } i ? i : G(0xEA86), x.Description, () => new EtapeJeu { Jeu = x.Id, Commande = x.Defaut });
    public static Famille Pour(Extension x) => new(x.Nom, x.Icone, x.Description, () => new EtapeExtension { Extension = x.Id, Commande = x.Commandes[0].Id });
    private static readonly Famille Inconnue = new(Tr("Commande inconnue"), G(0xEA86), "", () => new EtapeJeu());

    public static IReadOnlyList<Famille> Toutes { get; } =
    [
        new(Tr("Raccourci clavier"), G(0xE765), Tr("Faites-le sur votre clavier habituel, PlagniDeck le retient"), () => new EtapeRaccourci()),
        new(Tr("Maintenir une touche"), G(0xE718), Tr("La touche envoyée reste enfoncée tant que vous appuyez : klaxon, parler, courir"), () => new EtapeRaccourci { Maintenir = true }),
        new(Tr("Écrire un texte"), G(0xE8D2), Tr("Écrire d'un coup un mot, une phrase ou une adresse. Pas de mot de passe : le texte est enregistré en clair"), () => new EtapeTexte()),
        Caractere,
        new(Tr("Envoyer une image"), G(0xE91B), Tr("Coller une image ou un GIF dans la conversation ouverte, sur Discord ou ailleurs, et l'envoyer"), () => new EtapeImage()),
        new(Tr("Jouer un son"), G(0xE767), Tr("mp3, wav, m4a, flac…"), () => new EtapeSon()),
        new(Tr("Programme, fichier, site"), G(0xE8A7), Tr("Ouvrir une application, un document, un dossier ou une page"), () => new EtapeOuvrir()),
        new(Tr("Commande"), G(0xE756), Tr("Exécuter une ligne de commande Windows"), () => new EtapeCommande()),
        new(Tr("Multimédia"), G(0xE768), Tr("Lecture, pause, morceau suivant, volume"), () => new EtapeMedia()),
        new(Tr("Changer de profil"), G(0xE8F1), Tr("Passer à un autre jeu de touches"), () => new EtapeProfil()),
        new(Tr("Antisèche à l'écran"), G(0xE765), Tr("Montrer le clavier et ses actions par-dessus le jeu : tenez la touche, ou un appui pour l'afficher et un autre pour l'enlever"), () => new EtapeAntiseche()),
        new(Tr("Arrêter les sons"), G(0xE71A), Tr("Couper tous les sons lancés par PlagniDeck"), () => new EtapeSilence()),
        new(Tr("Attendre"), G(0xE916), Tr("Faire une pause entre deux actions"), () => new EtapePause()),
    ];

    private static readonly Dictionary<Type, Famille> ParType = Toutes.GroupBy(f => f.Creer().GetType()).ToDictionary(g => g.Key, g => g.First());
    public static Famille? De(Etape? e) => e switch
    {
        null => null,
        EtapeJeu j => Logiciels.Trouver(j.Jeu) is { } x ? Pour(x) : Inconnue,
        EtapeExtension j => Extensions.Trouver(j.Extension) is { } x ? Pour(x) : Inconnue,
        _ => ParType.GetValueOrDefault(e.GetType()),
    };
}

/// <summary>Choix d'icônes de la police Segoe Fluent Icons, fournie avec Windows 11.</summary>
public static class Icones
{
    public static IReadOnlyList<string> Toutes { get; } = [.. new[]
    {
        0xE768, 0xE769, 0xE71A, 0xE892, 0xE893, 0xE767, 0xE74F, 0xE720, 0xEC54, 0xE8D6, 0xE7F6, 0xE7F5,
        0xE7FC, 0xE714, 0xE722, 0xE8B2, 0xE7C8, 0xE740, 0xE8BD, 0xE717, 0xE715, 0xE716, 0xE77B, 0xE76E,
        0xEB51, 0xE734, 0xE945, 0xE7BA, 0xEA8F, 0xE7C1, 0xE7E8, 0xE72E, 0xE785, 0xE713, 0xE80F, 0xE774,
        0xE8B7, 0xE8A5, 0xE8A7, 0xE765, 0xE756, 0xE943, 0xE8EF, 0xE721, 0xE70F, 0xE74E, 0xE8C8, 0xE77F,
        0xE8C6, 0xE7A7, 0xE72C, 0xE74D, 0xE706, 0xE708, 0xE916, 0xE787, 0xE790, 0xE707, 0xE8F1, 0xE99A,
    }.Select(c => ((char)c).ToString())];

    public static string Pour(Etape? e) => ((char)(e switch
    {
        EtapeOuvrir o => Ouverture.Normaliser(o.Cible).StartsWith("http", StringComparison.OrdinalIgnoreCase) ? 0xE774 : 0xE8A7,
        EtapeMedia m => m.Commande switch
        {
            CommandeMedia.LecturePause => 0xE768,
            CommandeMedia.Suivant => 0xE893,
            CommandeMedia.Precedent => 0xE892,
            CommandeMedia.Stop => 0xE71A,
            CommandeMedia.Muet => 0xE74F,
            _ => 0xE767,
        },
        EtapeRaccourci { Maintenir: true } => 0xE718,
        EtapeJeu j when Logiciels.Trouver(j.Jeu)?.Trouver(j.Commande)?.Icone is { Length: 1 } i => i[0],
        EtapeExtension j when Extensions.Trouver(j.Extension)?.Trouver(j.Commande) is { } c => c.Picto,
        _ => Famille.De(e)?.Icone[0] ?? ' ',
    })).ToString();
}

/// <summary>Vrai → visible ; avec le paramètre « non », l'inverse. Accepte aussi null et les textes vides.</summary>
public sealed class Visible : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        var oui = v switch { null => false, bool b => b, string s => s != "", int n => n > 0, _ => true };
        return oui ^ (p as string == "non") ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Ce que KeyBrad enverra au jeu, ou comment lui apprendre la touche.</summary>
public sealed class EtatJeu : IMultiValueConverter
{
    public object Convert(object?[] v, Type t, object? p, CultureInfo c)
    {
        if (v[0] is not string commande || v[3] is not string id) return "";
        if (Logiciels.Trouver(id) is not { } x) return Tr("PlagniDeck n'a pas cette commande : elle ne fait rien pour l'instant. Reprenez son preset par le bouton « + » des profils, puis « Trouver un preset en ligne… ».");
        var devant = x.Programmes.Count > 0 ? TrF($" quand {x.Nom} est devant") : "";
        var f = x.Reglages();
        if (f?.Touches.GetValueOrDefault(commande) is null && x.Trouver(commande)?.Touche is { } fixe) return TrF($"Envoie « {TouchesWindows.Decrire(fixe.Mods, fixe.Vk)} »{devant}.");
        if (f is null) return TrF($"Réglages du jeu introuvables. Lancez {x.Nom} une fois, puis revenez ici.");
        if (f.Touches.GetValueOrDefault(commande) is { } k) return TrF($"Envoie « {TouchesWindows.Decrire(k.Mods, k.Vk)} », la touche réglée dans le jeu (profil {f.Profil}).");
        var libre = TouchesWindows.Decrire(v[2] is Modificateurs m ? m : 0, v[1] is ushort u ? u : (ushort)0);
        return TrF($"Aucune touche dans le jeu pour l'instant. Dans ses options, rubrique des touches, choisissez cette commande puis appuyez sur la touche de votre pavé : elle envoie {libre}. Le clavier doit être réservé, sinon le jeu retient la lettre de la touche.");
    }
    public object[] ConvertBack(object v, Type[] t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Vrai (visible) si le jeu n'a encore aucune touche pour cette commande.</summary>
public sealed class SansToucheJeu : IMultiValueConverter
{
    public object Convert(object?[] v, Type t, object? p, CultureInfo c) =>
        v[0] is string s && v[2] is string id && Logiciels.Trouver(id) is { } x && x.Reglages() is not null && x.ToucheDe(s) is null ? Visibility.Visible : Visibility.Collapsed;
    public object[] ConvertBack(object v, Type[] t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Commandes du logiciel d'une action, par groupes. Une commande inconnue y figure : sinon la liste l'effacerait.</summary>
public sealed class CommandesDe : IValueConverter
{
    public object? Convert(object? v, Type t, object? p, CultureInfo c)
    {
        if (v is not EtapeJeu j) return null;
        var l = Logiciels.Trouver(j.Jeu)?.Commandes.ToList() ?? [];
        if (l.All(x => x.Id != j.Commande)) l.Insert(0, new CommandeLogiciel { Id = j.Commande, Nom = j.Resume });
        var vue = new ListCollectionView(l);
        vue.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CommandeLogiciel.Groupe)));
        return vue;
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Commandes d'une extension, dans l'ordre de son auteur.</summary>
public sealed class CommandesExtension : IValueConverter
{
    public object? Convert(object? v, Type t, object? p, CultureInfo c) => Extensions.Trouver(v as string)?.Commandes;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Visible si l'extension de cette action n'est pas dans la liste des actives.</summary>
public sealed class ExtensionCoupee : IMultiValueConverter
{
    public object Convert(object?[] v, Type t, object? p, CultureInfo c) =>
        v[0] is string id && v[1] is IReadOnlyCollection<string> actives && !actives.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
    public object[] ConvertBack(object v, Type[] t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class VersionPrete : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => TrF($"La version {v} est prête");
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class NomFichier : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => v is string { Length: > 0 } s ? System.IO.Path.GetFileName(s) : p as string ?? Tr("Choisir un fichier audio…");
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class TitreEtape : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => Famille.De(v as Etape)?.Titre ?? "";
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class IconeEtape : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => Icones.Pour(v as Etape);
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
