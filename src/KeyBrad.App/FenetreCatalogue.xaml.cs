using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyBrad.Core;

namespace KeyBrad.App;

public sealed record LigneCatalogue(FichePreset Fiche, PlanClavier Plan)
{
    public string Origine => (Fiche.Officiel ? "PlagniDeck" : Tr("Par ") + Fiche.Auteur) + " · " + Tr(Fiche.CategorieNom);
    public string Details
    {
        get
        {
            var sans = Fiche.Absentes(Plan);
            var l = new List<string> { Nombre(Fiche.Touches.Count, "touche") };
            if (sans > 0) l.Add(Nombre(sans, "absente") + Tr(" de votre clavier"));
            if (Fiche.RatingCount > 0) l.Add(TrF($"noté {Fiche.Rating:0.#}/5"));
            if (Fiche.Installs > 0) l.Add(Nombre(Fiche.Installs, "installation"));
            return string.Join(" · ", l);
        }
    }
}

/// <summary>Catalogue de plagnito.com. Un preset n'est jamais ajouté d'ici : il passe par la fenêtre qui montre tout ce qu'il fait.</summary>
public partial class FenetreCatalogue : Window
{
    private static readonly string Toutes = Tr("Toutes les catégories");
    private readonly Atelier _atelier;
    private readonly HttpClient _http;
    private readonly Catalogue _catalogue;
    private readonly CancellationTokenSource _arret = new();
    private IReadOnlyList<FichePreset> _fiches = [];

    public static void Ouvrir(Window parent, Atelier atelier)
    {
        var f = new FenetreCatalogue(atelier, Catalogue.Client(SuiviMaj.Courante.ToString())) { Owner = parent };
        f.Loaded += async (_, _) => await f.Charger();
        f.ShowDialog();
        atelier.Devant = parent.IsActive;
    }

    internal FenetreCatalogue(Atelier atelier, HttpClient http)
    {
        (_atelier, _http, _catalogue) = (atelier, http, new Catalogue(http));
        InitializeComponent();
        Fenetres.Assombrir(this);
        Sorte.Items.Add(Toutes);
        Sorte.SelectedIndex = 0;
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Closed += (_, _) => { _arret.Cancel(); _http.Dispose(); };
    }

    internal async Task Charger()
    {
        Annoncer(Tr("Chargement…"));
        try { _fiches = await _catalogue.Presets(_arret.Token); }
        catch (PresetInvalide e) { Annoncer(e.Message, true); return; }
        catch (OperationCanceledException) { return; }
        var choisie = Sorte.SelectedItem;
        Sorte.Items.Clear();
        Sorte.Items.Add(Toutes);
        foreach (var c in _fiches.Select(f => Tr(f.CategorieNom)).Distinct().Order(StringComparer.CurrentCulture)) Sorte.Items.Add(c);
        Sorte.SelectedItem = Sorte.Items.Contains(choisie) ? choisie : Toutes;
        Trier();
    }

    private void Annoncer(string texte, bool echec = false)
    {
        Etat.Text = texte;
        BlocEtat.Visibility = texte == "" ? Visibility.Collapsed : Visibility.Visible;
        Reessayer.Visibility = echec ? Visibility.Visible : Visibility.Collapsed;
        Liste.Visibility = texte == "" ? Visibility.Visible : Visibility.Collapsed;
        if (texte != "") Bilan.Text = "";
    }

    private void Filtrer(object s, RoutedEventArgs e) { if (IsInitialized && _fiches.Count > 0) Trier(); else if (IsInitialized) Invitation.Visibility = Recherche.Text == "" ? Visibility.Visible : Visibility.Collapsed; }

    private void Trier()
    {
        Invitation.Visibility = Recherche.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        var mots = Recherche.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var texte = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        const System.Globalization.CompareOptions souple = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        var l = _fiches.Where(f => (Sorte.SelectedItem is not string sorte || sorte == Toutes || Tr(f.CategorieNom) == sorte)
            && (MonClavier.IsChecked != true || f.Absentes(_atelier.Plan) == 0)
            && mots.All(m => texte.IndexOf($"{f.Nom} {f.Description} {f.Auteur} {Tr(f.CategorieNom)} {f.Jeu}", m, souple) >= 0));
        l = Tri.SelectedIndex switch
        {
            1 => l.OrderByDescending(f => f.Rating).ThenByDescending(f => f.RatingCount),
            2 => l.OrderByDescending(f => f.MajLe, StringComparer.Ordinal),
            3 => l.OrderBy(f => f.Nom, StringComparer.CurrentCulture),
            _ => l.OrderByDescending(f => f.Installs).ThenByDescending(f => f.Rating),
        };
        var vues = l.Select(f => new LigneCatalogue(f, _atelier.Plan)).ToList();
        Liste.ItemsSource = vues;
        Annoncer(_fiches.Count == 0 ? Tr("Le catalogue est vide pour l'instant.") : vues.Count == 0 ? Tr("Aucun preset ne correspond. Enlevez un filtre, ou essayez un autre mot.") : "");
        Bilan.Text = vues.Count == 0 ? "" : Nombre(vues.Count, "preset");
    }

    private async void Recharger(object s, RoutedEventArgs e) => await Charger();
    private void Naviguer(object s, RoutedEventArgs e) => Atelier.OuvrirPage(Catalogue.Page());

    private void Regarder(object s, RoutedEventArgs e) => Montrer(((FrameworkElement)s).DataContext as LigneCatalogue);
    private void RegarderChoisi(object s, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject o && ItemsControl.ContainerFromElement(Liste, o) is ListBoxItem i) Montrer(i.DataContext as LigneCatalogue);
    }
    private void Clavier(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.OriginalSource is Button) return;
        e.Handled = true;
        Montrer(Liste.SelectedItem as LigneCatalogue);
    }

    private async void Montrer(LigneCatalogue? l)
    {
        if (l is null || !IsEnabled) return;
        IsEnabled = false;
        Preset p;
        try { p = await _catalogue.Prendre(l.Fiche, _arret.Token); }
        catch (PresetInvalide e) { IsEnabled = true; Bilan.Text = e.Message; return; }
        catch (OperationCanceledException) { return; }
        IsEnabled = true;
        if (!FenetrePreset.Proposer(this, _atelier, p)) return;
        await _catalogue.Compter(l.Fiche);
        if (IsVisible) Close();
    }
}
