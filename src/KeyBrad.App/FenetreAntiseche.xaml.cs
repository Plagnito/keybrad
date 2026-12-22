using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using KeyBrad.Core;
using Forms = System.Windows.Forms;

namespace KeyBrad.App;

/// <summary>Le clavier et ses actions, par-dessus le jeu. Elle ne prend ni la souris ni le clavier.</summary>
public partial class FenetreAntiseche : Window
{
    private const int StyleEtendu = -20, Transparente = 0x20, HorsAltTab = 0x80, SansFocus = 0x08000000;
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static partial nint LireStyle(nint h, int i);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static partial nint EcrireStyle(nint h, int i, nint v);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint h, nint apres, int x, int y, int l, int t, uint f);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();

    private readonly Atelier _atelier;

    internal FenetreAntiseche(Atelier atelier)
    {
        _atelier = atelier;
        InitializeComponent();
        DataContext = atelier;
        Lister();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            EcrireStyle(h, StyleEtendu, LireStyle(h, StyleEtendu) | Transparente | HorsAltTab | SansFocus);
            Placer();
        };
        atelier.PropertyChanged += Suivre;
        Closed += (_, _) => atelier.PropertyChanged -= Suivre;
    }

    /// <summary>Le profil peut changer pendant qu'elle est là : un jeu passe devant, une touche en change.</summary>
    private void Suivre(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(Atelier.ProfilActif) or nameof(Atelier.Touches))) return;
        // Après le changement : les touches prennent leurs actions juste après le signal.
        Dispatcher.BeginInvoke(() => { if (!IsLoaded) return; Lister(); Placer(); });
    }

    private void Lister()
    {
        var l = _atelier.Touches.Where(t => t.AutresAppuis != "").ToList();
        Autres.ItemsSource = l;
        Autres.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Autres.MaxWidth = _atelier.Plan.Largeur;
    }

    /// <summary>En bas de l'écran où se trouve la fenêtre de devant, assez grande pour se lire, sans en couvrir plus de la moitié.</summary>
    private void Placer()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0) return;
        Racine.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (e, t) = (Forms.Screen.FromHandle(GetForegroundWindow()).Bounds, Racine.DesiredSize);
        var echelle = Math.Min(e.Width * .8 / t.Width, e.Height * .5 / t.Height);
        int largeur = (int)(t.Width * echelle), hauteur = (int)(t.Height * echelle);
        // Deux fois : passer sur un écran d'une autre échelle fait redimensionner la fenêtre par Windows.
        for (var i = 0; i < 2; i++) SetWindowPos(h, -1, e.X + (e.Width - largeur) / 2, e.Bottom - hauteur - e.Height / 25, largeur, hauteur, 0x0010);
    }
}

/// <summary>Montre et cache l'antisèche depuis le moteur, qui travaille hors du fil de l'interface.</summary>
public sealed class AntisecheEcran(Atelier atelier) : IAntiseche
{
    private readonly System.Windows.Threading.Dispatcher _ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private FenetreAntiseche? _fenetre;
    private volatile bool _visible;

    public bool Visible => _visible;
    public void Montrer() { _visible = true; _ui.BeginInvoke(Accorder); }
    public void Cacher() { _visible = false; _ui.BeginInvoke(Accorder); }

    private void Accorder()
    {
        if (_visible == _fenetre is not null) return;
        if (_visible) { _fenetre = new(atelier); _fenetre.Show(); }
        else { _fenetre!.Close(); _fenetre = null; }
    }
}
