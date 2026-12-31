using System.Windows;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Montre ce qu'une extension peut faire avant de l'activer, puis la relie à son application.</summary>
public partial class FenetreExtensions : Window
{
    private readonly Atelier _atelier;
    private Extension _x = Extensions.Toutes[0];
    private bool _occupe;

    public static void Ouvrir(Window parent, Atelier atelier, string? extension = null)
    {
        new FenetreExtensions(atelier, extension) { Owner = parent }.ShowDialog();
        atelier.Devant = parent.IsActive;
    }

    internal FenetreExtensions(Atelier atelier, string? extension = null)
    {
        _atelier = atelier;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Fenetres.Assombrir(this);
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Choix.ItemsSource = Extensions.Toutes;
        Choix.SelectedItem = Extensions.Trouver(extension) ?? _x;
    }

    private void Changer(object s, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (Choix.SelectedItem is not Extension x) return;
        _x = x;
        (Icone.Text, Nom.Text, Description.Text, Preparer.Text) = (_x.Icone, _x.Nom, _x.Description, _x.Preparer);
        (Acces.ItemsSource, Limites.ItemsSource) = (_x.Acces, _x.Limites);
        // Sans mot de passe, le port prend sa place.
        BlocSecret.Visibility = NoteSecret.Visibility = x.MotDePasse ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Controls.Grid.SetColumn(BlocPort, x.MotDePasse ? 2 : 0);
        BlocPort.Visibility = x.Locale ? Visibility.Collapsed : Visibility.Visible;
        Secret.Clear();
        Resultat.Visibility = Visibility.Collapsed;
        Port.Text = (Reglage is { Port: > 0 } r ? r.Port : _x.Port).ToString();
        Montrer();
    }

    private ReglageExtension? Reglage => _atelier.Reglages.Extensions.GetValueOrDefault(_x.Id);
    private bool Active => _atelier.ExtensionsActives.Contains(_x.Id);

    private void Montrer()
    {
        EtatActive.Visibility = BoutonCouper.Visibility = Active ? Visibility.Visible : Visibility.Collapsed;
        BoutonActiver.Content = !Active ? Tr("Activer") : _x.Locale ? Tr("Vérifier") : Tr("Essayer la connexion");
        TitreSecret.Text = Reglage is { Secret: not "" } ? Tr("Mot de passe (déjà enregistré, à réécrire pour le changer)") : Tr("Mot de passe du serveur");
        Rafraichir(this, new());
    }

    private void Rafraichir(object s, RoutedEventArgs e)
    {
        if (BoutonActiver is null || BoutonCouper is null) return;
        BoutonActiver.IsEnabled = !_occupe && (_x.Locale || int.TryParse(Port.Text, out var p) && p is > 0 and < 65536);
        BoutonCouper.IsEnabled = Choix.IsEnabled = !_occupe;
    }

    internal void Dire(string texte, bool erreur)
    {
        (Resultat.Text, Resultat.Visibility) = (texte, Visibility.Visible);
        Resultat.Foreground = (Brush)FindResource(erreur ? "Lampe" : "Vert");
    }

    private async void Activer(object s, RoutedEventArgs e)
    {
        _occupe = true;
        await _atelier.RegleExtension(_x, true, _x.Locale ? 0 : int.Parse(Port.Text), Secret.Password == "" ? null : Secret.Password);
        Secret.Clear();
        Montrer();
        if (_x.Locale)
        {
            Dire(_atelier.EtatPlanche() + "\n" + Tr("Le bouton « Soundboard » est maintenant en haut de la fenêtre de PlagniDeck."), _atelier.CableAbsent);
            _occupe = false;
            Montrer();
            return;
        }
        Dire(Tr("Connexion…"), false);
        try { Dire(await _atelier.Pont.Etat(_x.Id) + TrF($".\nSes commandes sont maintenant dans les actions d'une touche, sous « {_x.Nom} »."), false); }
        catch (ExtensionEnEchec ex) { Dire(Tr("Activée, mais pas encore reliée : ") + ex.Message + ".", true); }
        _occupe = false;
        Montrer();
    }

    private async void Couper(object s, RoutedEventArgs e)
    {
        _occupe = true;
        // Le mot de passe s'en va avec elle : l'utilisateur vient de retirer son accord.
        await _atelier.RegleExtension(_x, false, int.TryParse(Port.Text, out var p) ? p : _x.Port, "");
        Secret.Clear();
        _occupe = false;
        Montrer();
        Dire((_x.MotDePasse ? Tr("Désactivée, et son mot de passe effacé.") : Tr("Désactivée.")) + Tr(" Les touches réglées pour elle sont gardées, sans effet."), false);
    }
}
