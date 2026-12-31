using System.Windows;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Un son de Voicemod, à écouter et nommer avant de le garder.</summary>
public sealed class SonAImporter(SonVoicemod son, string nom) : Observable
{
    private bool _garder;
    private string _nom = nom;
    public SonVoicemod Son { get; } = son;
    public string Nom { get => _nom; set => Poser(ref _nom, value ?? ""); }
    public bool Garder { get => _garder; set => Poser(ref _garder, value); }
    public string Quand => Son.Date.ToString("d");
}

/// <summary>Reprend les sons que Voicemod garde sur ce PC. Ceux qu'il protège restent chez lui.</summary>
public partial class FenetreVoicemod : Window
{
    private readonly Atelier _atelier;
    private readonly List<SonAImporter> _sons;

    public static void Ouvrir(Window parent, Atelier atelier)
    {
        var (lisibles, proteges) = Voicemod.Lister();
        if (lisibles.Count == 0)
        {
            MessageBox.Show(parent, proteges > 0
                ? TrF($"Voicemod garde {proteges} sons sur ce PC, mais il les protège tous : PlagniDeck ne peut pas les reprendre. Vos propres fichiers audio s'ajoutent avec « Ajouter des sons ».")
                : Tr("Aucun son de Voicemod sur ce PC pour ce compte Windows. Voicemod est-il installé, et a-t-il déjà joué des sons ?"), "PlagniDeck");
            return;
        }
        new FenetreVoicemod(atelier, lisibles, proteges) { Owner = parent }.ShowDialog();
        atelier.Devant = parent.IsActive;
    }

    private FenetreVoicemod(Atelier atelier, List<SonVoicemod> lisibles, int proteges)
    {
        _atelier = atelier;
        InitializeComponent();
        Fenetres.Assombrir(this);
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        _sons = [.. lisibles.Select((s, i) => new SonAImporter(s, TrF($"Voicemod {i + 1}")))];
        Liste.ItemsSource = _sons;
        Explication.Text = TrF($"{lisibles.Count} sons de Voicemod peuvent être repris. Leurs noms ne sont pas gardés sur votre PC : écoutez-les, puis nommez et cochez ceux que vous voulez.")
            + (proteges > 0 ? TrF($" {proteges} autres sont protégés par Voicemod et restent chez lui.") : "");
        Compter(this, new());
        Closed += (_, _) => _atelier.Mixeur.ToutArreter();
    }

    private void Ecouter(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not SonAImporter x) return;
        Liste.SelectedItem = x;
        try { _atelier.Mixeur.Jouer("voicemod", new EtapeSon { Fichier = x.Son.Fichier, Volume = 80 }); }
        catch (InvalidOperationException ex) { MessageBox.Show(this, Tr("Ce son ne peut pas être lu : ") + ex.Message, "PlagniDeck"); }
    }

    private void ToutCocher(object s, RoutedEventArgs e)
    {
        foreach (var x in _sons) x.Garder = Tous.IsChecked == true;
        Compter(s, e);
    }

    private void Compter(object s, RoutedEventArgs e)
    {
        var n = _sons.Count(x => x.Garder);
        BoutonImporter.Content = n == 0 ? Tr("Importer") : n == 1 ? Tr("Importer 1 son") : TrF($"Importer {n} sons");
        BoutonImporter.IsEnabled = n > 0;
    }

    private void Importer(object s, RoutedEventArgs e)
    {
        _atelier.AjouterSons(_sons.Where(x => x.Garder).Select(x => (x.Son.Fichier, x.Nom)), "Voicemod");
        DialogResult = true;
    }
}
