using System.Windows;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Crée un profil où chaque touche en envoie une que le clavier habituel n'a pas.</summary>
public partial class FenetreTouchesEnPlus : Window
{
    private readonly Atelier _atelier;

    public static void Ouvrir(Window parent, Atelier atelier)
    {
        new FenetreTouchesEnPlus(atelier) { Owner = parent }.ShowDialog();
        atelier.Devant = parent.IsActive;
    }

    internal FenetreTouchesEnPlus(Atelier atelier)
    {
        _atelier = atelier;
        InitializeComponent();
        Fenetres.Assombrir(this);
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Reserver.Visibility = atelier.ClavierReserve ? Visibility.Collapsed : Visibility.Visible;
        Compter(this, new());
    }

    internal void Compter(object s, RoutedEventArgs e)
    {
        var total = _atelier.Plan.Touches.Count(t => !t.Muette);
        var n = _atelier.TouchesEnPlusPossibles(CasePave.IsChecked == true).Count;
        Compte.Text = n == total ? TrF($"Les {total} touches de ce clavier en recevront une chacune.")
            : n == 0 ? Tr("Vos autres claviers les emploient déjà toutes.")
            : TrF($"{n} touches sur {total} en recevront une : Windows n'en connaît pas davantage. Les autres resteront libres pour vos raccourcis, sons et textes.");
        BoutonCreer.IsEnabled = n > 0;
    }

    private void Creer(object s, RoutedEventArgs e)
    {
        var p = new Profil { Nom = Tr("Touches en plus") };
        foreach (var (id, a) in _atelier.TouchesEnPlusPossibles(CasePave.IsChecked == true)) p.Touches[id] = a;
        _atelier.AjouterProfilPret(p);
        _atelier.Dire("", Tr("Profil créé. Dans le jeu, choisissez une commande, puis appuyez sur la touche de ce clavier."), false);
        DialogResult = true;
    }
}
