using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Choisir le son d'une touche : on tape une partie de son nom, on l'écoute, on le prend.</summary>
public partial class FenetreSons : Window
{
    private readonly Atelier _atelier;
    private (string Commande, string Valeur)? _choix;

    /// <param name="actuel">Son déjà sur la touche, choisi d'avance.</param>
    /// <param name="commandes">Proposer aussi les autres actions de la soundboard.</param>
    public static (string Commande, string Valeur)? Demander(Window parent, Atelier atelier, string actuel, bool commandes)
    {
        var f = new FenetreSons(atelier, actuel, commandes) { Owner = parent };
        f.ShowDialog();
        atelier.Devant = parent.IsActive;
        return f._choix;
    }

    internal FenetreSons(Atelier atelier, string actuel, bool commandes)
    {
        _atelier = atelier;
        InitializeComponent();
        Fenetres.Assombrir(this);
        // Pendant le choix, les touches du pavé ne doivent rien déclencher.
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Autres.Visibility = commandes ? Visibility.Visible : Visibility.Collapsed;
        Commandes.ItemsSource = Extensions.Trouver(Atelier.IdPlanche)!.Commandes.Where(c => c.Id != SonsDesProfils.Commande).ToList();
        Montrer(actuel);
        Loaded += (_, _) => Recherche.Focus();
    }

    internal void Chercher(string texte) => Recherche.Text = texte;

    private void Chercher(object s, TextChangedEventArgs e) => Montrer("");

    private void Montrer(string choisi)
    {
        var cherche = Recherche.Text.Trim();
        Invitation.Visibility = Recherche.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        var sons = _atelier.Planche.Chercher(cherche);
        Liste.ItemsSource = sons;
        // Le premier trouvé est prêt à prendre : Entrée suffit.
        Liste.SelectedItem = sons.Find(x => choisi != "" && ReglagePlanche.MemeNom(x.Nom, choisi)) ?? (cherche == "" ? null : sons.FirstOrDefault());
        if (Liste.SelectedItem is { } x) Liste.ScrollIntoView(x);
        Rien.Visibility = sons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Rien.Text = cherche == "" ? Tr("Aucun son pour l'instant. Ajoutez-en avec le bouton du bas.") : TrF($"Aucun son ne s'appelle « {cherche} ».");
        BoutonPrendre.IsEnabled = Liste.SelectedItem is not null;
    }

    private void Choisir(object s, SelectionChangedEventArgs e) => BoutonPrendre.IsEnabled = Liste.SelectedItem is not null;

    /// <summary>Les flèches parcourent la liste sans quitter la recherche.</summary>
    private void Fleches(object s, KeyEventArgs e)
    {
        var pas = e.Key switch { Key.Down => 1, Key.Up => -1, _ => 0 };
        if (pas == 0 || Liste.Items.Count == 0) return;
        Liste.SelectedIndex = Math.Clamp(Liste.SelectedIndex + pas, 0, Liste.Items.Count - 1);
        Liste.ScrollIntoView(Liste.SelectedItem);
        e.Handled = true;
    }

    private void Ecouter(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not SonPlanche son) return;
        Liste.SelectedItem = son;
        _atelier.JouerSon(son);
    }

    private void Ajouter(object s, RoutedEventArgs e)
    {
        var avant = _atelier.Planche.Sons.Count;
        if (MainWindow.DemanderSons(this, _atelier) == 0) return;
        Recherche.Text = "";
        Montrer(_atelier.Planche.Sons[avant].Nom);
    }

    private void PrendreCommande(object s, RoutedEventArgs e) => Finir(((CommandeExtension)((FrameworkElement)s).DataContext).Id, "");

    private void PrendreChoisi(object s, RoutedEventArgs e) => Prendre();

    private void PrendreDoubleClic(object s, MouseButtonEventArgs e)
    {
        // Deux clics rapides sur « Écouter », ou sur la barre de défilement, ne choisissent rien.
        for (var o = e.OriginalSource as DependencyObject; o is not null and not ListBox; o = System.Windows.Media.VisualTreeHelper.GetParent(o))
        {
            if (o is Button) return;
            if (o is ListBoxItem) { Prendre(); return; }
        }
    }

    internal void Prendre() { if (Liste.SelectedItem is SonPlanche s) Finir(SonsDesProfils.Commande, s.Nom); }

    private void Finir(string commande, string valeur)
    {
        _choix = (commande, valeur);
        if (IsLoaded && System.Windows.Interop.ComponentDispatcher.IsThreadModal) DialogResult = true;
    }
}
