using System.IO;
using System.Windows;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

public sealed record LignePreset(string Texte, Brush Encre, TextDecorationCollection? Barre);
public sealed record TouchePreset(string Touche, string Nom, IReadOnlyList<LignePreset> Lignes);

/// <summary>Montre tout ce qu'un preset contient, avant de l'écrire dans un fichier ou de l'ajouter aux profils.</summary>
public partial class FenetrePreset : Window
{
    private static readonly string Filtre = Tr("Preset PlagniDeck") + "|*" + Presets.Extension;
    private readonly Atelier _atelier;
    private readonly Preset? _recu; // null : on exporte
    private Preset _preset = new();
    private Profil _pret = new();

    public static void Exporter(Window parent, Atelier atelier) => Ouvrir(parent, new FenetrePreset(atelier, null));

    public static void Importer(Window parent, Atelier atelier)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = Tr("Importer un preset"), Filter = Filtre };
        if (d.ShowDialog(parent) != true) return;
        try { Ouvrir(parent, new FenetrePreset(atelier, Presets.Lire(d.FileName))); }
        catch (Exception e) when (e is PresetInvalide or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(parent, e.Message, "PlagniDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Montre un preset déjà lu. Vrai s'il a été ajouté.</summary>
    public static bool Proposer(Window parent, Atelier atelier, Preset p) => Ouvrir(parent, new FenetrePreset(atelier, p));

    private static bool Ouvrir(Window parent, FenetrePreset f)
    {
        f.Owner = parent;
        var oui = f.ShowDialog() == true;
        f._atelier.Devant = parent.IsActive;
        return oui;
    }

    internal FenetrePreset(Atelier atelier, Preset? recu)
    {
        (_atelier, _recu) = (atelier, recu);
        if (recu is not null) Logiciels.Accorder(recu);
        InitializeComponent();
        Fenetres.Assombrir(this);
        // Les touches du pavé ne doivent rien déclencher pendant la lecture.
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        if (recu is null)
        {
            Title = Tr("Exporter un preset");
            Titre.Text = TrF($"Exporter le profil « {atelier.ProfilActif.Nom} »");
            Explication.Text = Tr("Voici tout ce que le fichier contiendra. Relisez les textes avant de le donner à quelqu'un.");
            ChampNom.Text = atelier.ProfilActif.Nom;
            ChampJeu.Text = atelier.ProfilActif.Jeu;
            CaseComplet.Content = Tr("Garder aussi les sons, programmes et commandes (pour ma propre sauvegarde)");
            BoutonValider.Content = Tr("Enregistrer…");
            BoutonPublier.Visibility = Visibility.Visible;
        }
        else
        {
            Title = Tr("Importer un preset");
            Titre.Text = recu.Nom;
            Explication.Text = (recu.Description == "" ? "" : recu.Description + "\n")
                + Tr("Lisez ce que feront les touches : PlagniDeck ne peut pas savoir si ce preset est digne de confiance. Il devient un profil de plus, les vôtres ne changent pas.");
            BlocExport.Visibility = Visibility.Collapsed;
            var n = recu.Touches.Values.Sum(a => a.Toutes.Count(e => Presets.Peser(a, Trouver)(e) == Risque.Execute));
            CaseComplet.Content = TrF($"Garder aussi ce qui ouvre ou exécute un fichier sur mon PC ({n}, en rouge)");
            CaseComplet.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            var absentes = recu.Touches.Keys.Count(id => atelier.Plan.Touche(id) is not { Muette: false });
            CaseDeplacer.Content = TrF($"Mettre sur des touches libres celles que ce clavier n'a pas ({absentes})");
            CaseDeplacer.Visibility = absentes > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (recu.Programmes.Count > 0)
            {
                var autre = atelier.Profils.FirstOrDefault(p => recu.Programmes.Any(p.Suit));
                CaseJeu.Content = new System.Windows.Controls.TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = TrF($"L'activer tout seul quand {(recu.Jeu == "" ? "" : recu.Jeu + " ")}({string.Join(", ", recu.Programmes.Select(p => p + ".exe"))}) passe devant") + (autre is null ? "" : TrF($", à la place de « {autre.Nom} »")),
                };
                CaseJeu.Visibility = Visibility.Visible;
            }
            BoutonValider.Content = Tr("Ajouter ce profil");
        }
        Montrer();
    }

    private int Compter(Preset p, Risque r) => p.Touches.Values.SelectMany(a => a.Toutes).Count(e => Presets.Evaluer(e, Trouver) == r);

    private void Refaire(object s, RoutedEventArgs e) => Montrer();

    /// <summary>Le preset n'est pas encore accepté : ses commandes se lisent en lui.</summary>
    private Logiciel? Trouver(string id) => _recu?.Logiciels?.Find(l => l.Id == id) ?? Logiciels.Trouver(id);

    /// <summary>Ce que le preset apporte avec ses touches, ou ce qui lui manque.</summary>
    private void MontrerLogiciels()
    {
        var l = (_recu?.Logiciels ?? []).Select(x => TrF($"Contient {Nombre(x.Commandes.Count, "commande")} de {x.Nom}")
            + (x.Programmes.Count > 0 ? TrF($", envoyées seulement si {string.Join(Tr(" ou "), x.Programmes)} est devant.") : Tr(", envoyées au programme devant, quel qu'il soit."))
            + (x.Lecteur is { } r ? TrF($" PlagniDeck lit les touches réglées dans Documents\\{r.Dossier}, sans y écrire.") : "")).ToList();
        var manque = _recu is null ? [] : Presets.Manquantes(_recu);
        if (manque.Count > 0) l.Add(TrF($"Il manque les commandes de « {manque[0]} » : ces touches ne feront rien. Reprenez ce preset en ligne, ou demandez à son auteur de l'exporter avec PlagniDeck 0.21."));
        TexteLogiciels.Text = string.Join("\n", l);
        TexteLogiciels.Foreground = (Brush)FindResource(manque.Count > 0 ? "Lampe" : "Sourd");
        TexteLogiciels.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Montrer()
    {
        MontrerLogiciels();
        var complet = CaseComplet.IsChecked == true;
        Dictionary<string, string> deplacees = [];
        List<string> sans = [];
        if (_recu is null)
        {
            _preset = Presets.Creer(_atelier.ProfilActif, _atelier.Fiche, _atelier.Variante, "", "", complet, out var ecartees);
            Bilan.Text = TrF($"{_preset.Touches.Count} touche(s).") + (_preset.Programmes.Count > 0 ? TrF($" S'active avec {string.Join(", ", _preset.Programmes.Select(p => p + ".exe"))}.") : "") + (ecartees > 0 ? TrF($" {ecartees} action(s) laissée(s) de côté : elles ne marcheraient pas ailleurs.") : "");
            BoutonValider.IsEnabled = _preset.Touches.Count > 0;
            // En ligne, ni commande, ni programme, ni son : autant ne pas préparer un fichier qui serait refusé.
            BoutonPublier.IsEnabled = BoutonValider.IsEnabled && !complet && Compter(_preset, Risque.Execute) == 0;
        }
        else
        {
            _preset = _recu;
            (_pret, deplacees, sans) = Presets.Adapter(_recu, _atelier.Plan, complet, CaseDeplacer.IsChecked == true);
            Bilan.Text = TrF($"{_pret.Touches.Count} touche(s) seront réglées.")
                + (sans.Count > 0 ? TrF($" {sans.Count} n'ont pas de place ici et sont laissées de côté.") : "")
                + (Compter(_recu, Risque.ARegarder) > 0 ? Tr(" En orange, à regarder de plus près : site, touche Windows ou Entrée.") : "");
            BoutonValider.IsEnabled = _pret.Touches.Count > 0;
        }

        Brush Encre(Risque r) => (Brush)FindResource(r switch { Risque.Execute => "Rouge", Risque.ARegarder => "Lampe", _ => "Sourd" });
        string Nommer(string id) => _recu is null && _atelier.Fiche.Etiquettes.TryGetValue(id, out var x) ? x
            : Disposition.Connue(id) ? Disposition.NomComplet(id, _atelier.Variante) : id;
        var ordre = PlanClavier.Complet.Touches.Select((t, i) => (t.Id, i)).ToDictionary(t => t.Id, t => t.i);
        Liste.ItemsSource = _preset.Touches.OrderBy(t => ordre.GetValueOrDefault(t.Key, 999)).Select(t =>
        {
            var peser = Presets.Peser(t.Value, Trouver);
            var lignes = Presets.ParAppui(t.Value).Select(x =>
            {
                var e = x.Etape;
                var r = peser(e);
                var ecartee = sans.Contains(t.Key) || _recu is not null && !complet && r == Risque.Execute;
                return new LignePreset(Presets.Prefixe(x.Geste) + Presets.Detailler(e, Trouver), Encre(r), ecartee ? TextDecorations.Strikethrough : null);
            }).ToList();
            return new TouchePreset(Nommer(t.Key) + (deplacees.TryGetValue(t.Key, out var vers) ? " → " + Nommer(vers) : ""), t.Value.Nom, lignes);
        }).ToList();
    }

    private void Valider(object s, RoutedEventArgs e)
    {
        if (_recu is not null)
        {
            // Sur ce qui serait vraiment ajouté : sans la case cochée, il n'y a plus rien à lancer.
            var commandes = Presets.Lancements(_pret.Touches, Trouver).Select(x => new LigneCommande(
                (Disposition.Connue(x.Touche) ? Disposition.NomComplet(x.Touche, _atelier.Variante) : x.Touche) + (x.Geste == Geste.Court ? "" : " · " + Presets.Prefixe(x.Geste).TrimEnd(' ', ':')), x.Ligne)).ToList();
            if (commandes.Count > 0)
            {
                var f = new FenetreCommandes(commandes) { Owner = this };
                f.ShowDialog();
                if (f.Garder is not { } garder) return;
                if (!garder)
                {
                    CaseComplet.IsChecked = false;
                    Montrer();
                    if (_pret.Touches.Count == 0) return; // il ne reste rien : le bilan le dit
                }
            }
            try { Logiciels.Adopter(_recu); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Bilan.Text = Tr("Preset non ajouté : ") + x.Message; return; }
            var auto = _recu.Programmes.Count > 0 && CaseJeu.IsChecked == true;
            if (auto) _atelier.Lier(_pret, _recu.Programmes, _recu.Jeu);
            _atelier.AjouterProfilPret(_pret);
            _atelier.Dire("", TrF($"Profil « {_pret.Nom} » ajouté.") + (auto ? TrF($" Il s'activera avec {(_recu.Jeu == "" ? _recu.Programmes[0] : _recu.Jeu)}.") : ""), false);
            DialogResult = true;
            return;
        }
        if (Enregistrer()) DialogResult = true;
    }

    /// <summary>Enregistre le fichier, puis ouvre la page où le déposer : la publication se fait avec le compte Atlas.</summary>
    private void Publier(object s, RoutedEventArgs e)
    {
        if (!Enregistrer()) return;
        Atelier.OuvrirPage(Catalogue.Page("#publier"));
        DialogResult = true;
    }

    private bool Enregistrer()
    {
        _preset.Nom = ChampNom.Text.Trim() is { Length: > 0 } n ? n : _atelier.ProfilActif.Nom;
        _preset.Description = ChampDescription.Text.Trim();
        _preset.Jeu = ChampJeu.Text.Trim();
        var fichier = string.Concat(_preset.Nom.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        var d = new Microsoft.Win32.SaveFileDialog { Title = Tr("Exporter un preset"), Filter = Filtre, DefaultExt = Presets.Extension, FileName = fichier == "" ? "preset" : fichier };
        if (d.ShowDialog(this) != true) return false;
        try { File.WriteAllText(d.FileName, Stockage.Serialiser(_preset)); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Bilan.Text = Tr("Fichier non enregistré : ") + x.Message; return false; }
        _atelier.Dire("", TrF($"Preset enregistré : {Path.GetFileName(d.FileName)}"), false);
        return true;
    }
}
