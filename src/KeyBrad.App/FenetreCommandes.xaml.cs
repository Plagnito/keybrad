using System.Windows;
using KeyBrad.Core;

namespace KeyBrad.App;

public sealed record LigneCommande(string Touche, string Ligne);

/// <summary>Dernier arrêt avant d'accepter ce qu'un preset peut lancer sur l'ordinateur. Entrée choisit la réponse sans risque.</summary>
public partial class FenetreCommandes : Window
{
    internal FenetreCommandes(IReadOnlyList<LigneCommande> commandes)
    {
        InitializeComponent();
        Fenetres.Assombrir(this);
        Titre.Text = TrF($"Ce preset peut lancer {Nombre(commandes.Count, "commande")} sur votre ordinateur");
        Liste.ItemsSource = commandes;
        Loaded += (_, _) => BoutonSans.Focus();
    }

    /// <summary>Vrai : tout garder. Faux : sans les commandes. Null : ne rien importer.</summary>
    public bool? Garder { get; private set; }

    private void Tout(object s, RoutedEventArgs e) => (Garder, DialogResult) = (true, true);
    private void Sans(object s, RoutedEventArgs e) => (Garder, DialogResult) = (false, true);
}
