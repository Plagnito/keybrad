using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

public partial class FenetreCaracteres : Window
{
    private const int RecentsMax = 44;
    private readonly Atelier _atelier;
    private IReadOnlyList<Caractere> _montres = [];
    private int _colonnes;
    private string? _choix;

    public static string? Demander(Window parent, Atelier atelier)
    {
        var f = new FenetreCaracteres(atelier) { Owner = parent };
        f.ShowDialog();
        atelier.Devant = parent.IsActive;
        return f._choix;
    }

    internal FenetreCaracteres(Atelier atelier)
    {
        _atelier = atelier;
        InitializeComponent();
        Fenetres.Assombrir(this);
        // Pendant le choix, les touches du pavé ne doivent rien déclencher.
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        var recents = atelier.Reglages.CaracteresRecents;
        Familles.ItemsSource = (recents.Count == 0 ? [] : new[] { new GroupeCaracteres(Tr("Derniers utilisés"), [.. recents.Select(s => new Caractere(s))]) }).Concat(Groupes.Value).ToList();
        Familles.SelectedIndex = 0;
        Loaded += (_, _) => Recherche.Focus();
        _ = Task.Run(() => Caracteres.Chercher("a")); // prépare les noms pendant que l'on regarde
    }

    // ---------- Ce que cet ordinateur sait dessiner ----------

    private static readonly Lazy<HashSet<int>> Dessinables = new(() =>
    {
        var s = new HashSet<int>();
        foreach (var police in new[] { "Segoe UI", "Segoe UI Symbol", "Segoe UI Emoji", "Segoe UI Historic", "Cambria Math", "Yu Gothic UI", "Malgun Gothic", "Ebrima", "Sylfaen" })
            if (new Typeface(police).TryGetGlyphTypeface(out var g)) s.UnionWith(g.CharacterToGlyphMap.Keys);
        return s;
    });

    // Les mêmes polices que dans la grille : WPF ne trouve pas seul les émojis récents.
    /// <summary>Un caractère sans dessin ne montrerait qu'un carré vide.</summary>
    private static bool Dessinable(Caractere c) => Dessinables.Value.Count == 0 || Rune.TryGetRuneAt(c.Signe, 0, out var r) && Dessinables.Value.Contains(r.Value);

    private static readonly Lazy<List<GroupeCaracteres>> Groupes = new(() =>
        [.. Caracteres.Groupes.Select(g => new GroupeCaracteres(g.Nom, [.. g.Signes.Where(Dessinable)])).Where(g => g.Signes.Count > 0)]);

    internal static int Nombre => Groupes.Value.SelectMany(g => g.Signes).Select(c => c.Signe).Distinct().Count();

    // ---------- Affichage ----------

    internal void Chercher(string texte) => Recherche.Text = texte;

    private void ChangerFamille(object s, SelectionChangedEventArgs e)
    {
        if (Familles.SelectedItem is not GroupeCaracteres g) return;
        if (Recherche.Text != "") { Recherche.Text = ""; return; } // la recherche vidée remontre la famille
        Montrer(g.Signes);
    }

    private void Chercher(object s, TextChangedEventArgs e)
    {
        Invitation.Visibility = Recherche.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        if (Recherche.Text.Trim() == "") Montrer((Familles.SelectedItem as GroupeCaracteres)?.Signes ?? []);
        else Montrer([.. Caracteres.Chercher(Recherche.Text).Where(Dessinable)]);
    }

    private void Montrer(IReadOnlyList<Caractere> signes)
    {
        _montres = signes;
        Rien.Visibility = signes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Ranger();
        if (Rangees.Template?.FindName("Defile", Rangees) is ScrollViewer d) d.ScrollToTop();
    }

    private void Ranger() => Rangees.ItemsSource = _colonnes > 0 ? _montres.Chunk(_colonnes).ToList() : null;

    private void Retailler(object s, SizeChangedEventArgs e)
    {
        var n = Math.Max(1, (int)((Rangees.ActualWidth - 18) / 44)); // 18 : la barre de défilement
        if (n == _colonnes) return;
        _colonnes = n;
        Ranger();
    }

    // ---------- Choix ----------

    private void Prendre(object s, RoutedEventArgs e) => Finir(((Caractere)((Button)s).DataContext).Signe);

    /// <summary>Entrée prend ce qui est écrit en bas, sinon le premier trouvé.</summary>
    private void PrendreChamp(object s, RoutedEventArgs e)
    {
        if (Champ.Text.Trim() != "")
        {
            if (Caracteres.Lire(Champ.Text) is { } c) Finir(c);
            else Erreur.Visibility = Visibility.Visible;
        }
        else if (Recherche.Text.Trim() != "" && _montres.Count > 0) Finir(_montres[0].Signe);
    }

    private void Corriger(object s, TextChangedEventArgs e) => Erreur.Visibility = Visibility.Collapsed;

    private void Finir(string choix)
    {
        var r = _atelier.Reglages.CaracteresRecents;
        r.Remove(choix);
        r.Insert(0, choix);
        if (r.Count > RecentsMax) r.RemoveRange(RecentsMax, r.Count - RecentsMax);
        _atelier.Planifier();
        _choix = choix;
        DialogResult = true;
    }
}
