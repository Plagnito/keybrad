using System.Windows;
using System.Windows.Controls;

namespace KeyBrad.App;

/// <summary>Écrit ce que porte une touche, ou rattache une touche imprévue à celle du dessin qui n'a pas répondu.</summary>
public partial class FenetreEtiquette : Window
{
    private readonly Atelier _atelier;
    private readonly string _id;

    public static void Ouvrir(Window parent, Atelier atelier, ToucheVue touche)
    {
        new FenetreEtiquette(atelier, touche) { Owner = parent }.ShowDialog();
        atelier.Devant = parent.IsActive;
    }

    internal FenetreEtiquette(Atelier atelier, ToucheVue touche)
    {
        (_atelier, _id) = (atelier, touche.Id);
        InitializeComponent();
        Fenetres.Assombrir(this);
        var ajoutee = atelier.EstAjoutee(touche);
        var nommee = atelier.Fiche.Etiquettes.TryGetValue(_id, out var texte);
        Titre.Text = ajoutee ? Tr("Touche imprévue") : TrF($"Touche {touche.Legende}");
        Explication.Text = ajoutee ? TrF($"Votre clavier a envoyé un code que le dessin ne prévoyait pas ({touche.Physique.Usage:X2}). Si une touche du dessin ne s'allume pas, c'est sans doute elle.")
            : Tr("Change seulement le dessin. Ses actions ne bougent pas.");
        BlocAssocier.Visibility = ajoutee ? Visibility.Visible : Visibility.Collapsed;
        BoutonOrigine.Visibility = nommee && !ajoutee ? Visibility.Visible : Visibility.Collapsed;
        Liste.ItemsSource = atelier.SansReponse().Select(t => new KeyValuePair<string, string>(NomListe(t), t.Id))
            .Prepend(new(Tr("Une touche en plus, absente du dessin"), "")).ToList();
        Liste.SelectedIndex = 0;
        Champ.Text = nommee ? texte : ajoutee ? "" : touche.Legende;
        // Pendant la saisie, les touches du pavé ne doivent rien déclencher.
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Loaded += (_, _) => { Champ.Focus(); Champ.SelectAll(); };
    }

    private static string NomListe(ToucheVue t) => Core.Disposition.Legende(t.Id, "FR") == t.Legende && t.Id[0] == 'P' ? Core.Disposition.NomComplet(t.Id, "FR") : t.Legende;

    private void Choisir(object s, SelectionChangedEventArgs e) => BlocTexte.Visibility = Liste.SelectedValue is "" or null ? Visibility.Visible : Visibility.Collapsed;

    private void Valider(object s, RoutedEventArgs e)
    {
        if (Liste.SelectedValue is string { Length: > 0 } touche) _atelier.Associer(_id, touche);
        else _atelier.Etiqueter(_id, Champ.Text);
        DialogResult = true;
    }

    private void Origine(object s, RoutedEventArgs e)
    {
        _atelier.Etiqueter(_id, "");
        DialogResult = true;
    }
}
