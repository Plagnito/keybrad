using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using KeyBrad.Core;

namespace KeyBrad.App;

public sealed class Inverse : IValueConverter
{
    public static Inverse Seul { get; } = new();
    public object Convert(object v, Type t, object p, CultureInfo c) => v is false;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => v is false;
}

public partial class MainWindow : Window
{
    private readonly Atelier _atelier;
    private (Button Bouton, SaisieClavier Capture, System.Windows.Threading.DispatcherTimer Delai)? _saisie;

    public MainWindow(Atelier atelier)
    {
        _atelier = atelier;
        InitializeComponent();
        DataContext = atelier;
        Fenetres.Assombrir(this);
        // Au retour du jeu, ses touches ont pu changer.
        Activated += (_, _) => { atelier.Devant = true; atelier.ActualiserJeu(); };
        Deactivated += (_, _) => { atelier.Devant = false; FinirSaisie(); };
        atelier.PropertyChanged += Suivre;
        Elargir();
        Closed += (_, _) => { FinirSaisie(); atelier.PropertyChanged -= Suivre; }; // la fenêtre meurt, l'atelier reste
        Racine.SizeChanged += (_, _) => Dispatcher.BeginInvoke(Placer, System.Windows.Threading.DispatcherPriority.Loaded);
        Loaded += (_, _) => Placer();
    }

    private void Suivre(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Atelier.Plan)) Elargir();
        if (e.PropertyName != nameof(Atelier.Selection)) return;
        FinirSaisie();
        PopupIcones.IsOpen = false;
        Dispatcher.BeginInvoke(Placer, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Un clavier complet est plus large : sans élargir, ses noms deviendraient trop petits à lire.</summary>
    private void Elargir()
    {
        var voulue = Math.Min(1500, SystemParameters.WorkArea.Width - 60);
        if (_atelier.Plan.Largeur > 1250 && WindowState == WindowState.Normal && Width < voulue) Width = voulue;
    }

    private static T Donnee<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    private void ChoisirTouche(object s, RoutedEventArgs e)
    {
        var t = Donnee<ToucheVue>(s);
        if (_atelier.SonAPoser is not null) { _atelier.PoserSon(t); return; }
        if (_atelier.Verification is not null && _atelier.EstAjoutee(t)) FenetreEtiquette.Ouvrir(this, _atelier, t);
        else if (_atelier.Verification is not null) _atelier.PasserTouche(t.Id); else _atelier.Selection = t;
    }

    private void ChangerEtiquette(object s, RoutedEventArgs e) { if (_atelier.Selection is { } t) FenetreEtiquette.Ouvrir(this, _atelier, t); }
    private void NommerAjoutee(object s, RoutedEventArgs e) { if (_atelier.ANommer is { } t) FenetreEtiquette.Ouvrir(this, _atelier, t); }

    // ---------- La bulle à côté de la touche ----------

    private void Placer()
    {
        if (_atelier.Selection is not { } t || !IsLoaded || Clavier.ItemContainerGenerator.ContainerFromItem(t) is not FrameworkElement e || Racine.ActualWidth < 1) return;
        var r = e.TransformToAncestor(Racine).TransformBounds(new Rect(0, 0, t.L, t.H));
        var touche = new Cadre(r.X, r.Y, r.Width, r.Height);
        // La ligne d'état, en bas, reste lisible : « Essayer » y écrit son résultat.
        var zone = new Cadre(10, 10, Racine.ActualWidth - 20, Racine.ActualHeight - 36 - 20);
        Bulle.MaxHeight = Placement.Calculer(touche, Bulle.Width, 1e6, zone).H;
        Bulle.Measure(new Size(Bulle.Width, Bulle.MaxHeight));
        var c = Placement.Calculer(touche, Bulle.Width, Bulle.DesiredSize.Height, zone);
        Canvas.SetLeft(Bulle, Math.Round(c.X));
        Canvas.SetTop(Bulle, Math.Round(c.Y));
    }

    private void BulleChange(object s, SizeChangedEventArgs e) => Placer();
    private void CliquerDansLaBulle(object s, MouseButtonEventArgs e) => e.Handled = true;
    private void CliquerAuDehors(object s, MouseButtonEventArgs e) => _atelier.Selection = null;
    private void FermerBulle(object s, RoutedEventArgs e) => _atelier.Selection = null;

    // ---------- Actions ----------

    private void AjouterEtape(object s, RoutedEventArgs e) => Ajouter(Donnee<Famille>(s));

    private void Ajouter(Famille f)
    {
        if (_atelier.Edition is not { } a || _atelier.Etapes is not { } etapes) return;
        var court = etapes == a.Etapes;
        var etape = f.Creer();
        if (etape is EtapeExtension { Extension: Atelier.IdPlanche } planche)
        {
            if (FenetreSons.Demander(this, _atelier, "", commandes: true) is not { } c) return;
            (planche.Commande, planche.Valeur) = c;
            if (c.Valeur != "" && a.Nom == "" && court) a.Nom = c.Valeur; // visible sur la touche
        }
        if (etape is EtapeSon son && !DemanderSon(son)) return;
        if (etape is EtapeImage image && !DemanderImage(image)) return;
        if (etape is EtapeProfil p) p.Profil = _atelier.Profils.FirstOrDefault(x => x != _atelier.ProfilActif)?.Id ?? "";
        if (etape is EtapeJeu j) _atelier.Apprendre(j, false);
        if (f == Famille.Caractere && etape is EtapeTexte x)
        {
            if (FenetreCaracteres.Demander(this, _atelier) is not { } c) return;
            x.Texte = c;
            if (a.Nom == "" && court) a.Nom = c; // visible sur la touche
        }
        etapes.Add(etape);
        if (etape is EtapeRaccourci r) SaisirDesQueVisible(r);
    }

    private void ChoisirCommandeJeu(object s, SelectionChangedEventArgs e)
    {
        // Seulement sur un vrai choix : le remplissage initial de la liste passe aussi par ici.
        if (s is ComboBox { DataContext: EtapeJeu j } && e.RemovedItems.Count > 0) _atelier.Apprendre(j, j.ApprendreMods != 0);
    }

    private void AutreTouche(object s, RoutedEventArgs e)
    {
        var j = Donnee<EtapeJeu>(s);
        _atelier.Apprendre(j, avecLettre: j.ApprendreMods == 0);
    }

    private void AutreToucheEnPlus(object s, RoutedEventArgs e) => _atelier.ChangerToucheEnPlus(Donnee<EtapeRaccourci>(s));

    private void OuvrirCatalogue(object s, RoutedEventArgs e) => FenetreCatalogue.Ouvrir(this, _atelier);
    private void OuvrirExtensions(object s, RoutedEventArgs e) =>
        FenetreExtensions.Ouvrir(this, _atelier, (s as FrameworkElement)?.DataContext is EtapeExtension x ? x.Extension : null);

    private void ChangerCommandeExtension(object s, SelectionChangedEventArgs e)
    {
        // Une scène n'est pas une source : changer de commande remet le choix à faire.
        if (s is ComboBox { DataContext: EtapeExtension x } && e is { RemovedItems.Count: > 0, AddedItems.Count: > 0 }) x.Valeur = "";
    }

    private void PrendreDuree(object s, RoutedEventArgs e) => Donnee<EtapeExtension>(s).Duree = (string)((Button)s).Content;

    /// <summary>Demande à l'application ce qu'elle propose en ce moment.</summary>
    private async void OuvrirChoixExtension(object? s, EventArgs e)
    {
        if (s is not ComboBox { DataContext: EtapeExtension x } liste) return;
        // Remplacer la liste efface le texte écrit : on le remet.
        void Remplir(IReadOnlyList<string> l) { var v = x.Valeur; liste.ItemsSource = l; liste.Text = v; }
        Remplir(_atelier.ChoixConnus(x));
        var pour = x.Commande;
        try
        {
            var l = await _atelier.Choix(x);
            if (x.Commande != pour || !liste.IsLoaded) return;
            Remplir(l);
            if (l.Count == 0) _atelier.Dire("", TrF($"{Extensions.Trouver(x.Extension)?.Nom} n'a rien à proposer ici."), true);
        }
        catch (ExtensionEnEchec ex) { liste.IsDropDownOpen = false; _atelier.Dire("", Tr("Liste impossible à lire : ") + ex.Message + ".", true); }
    }

    private void MenuAjouter(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)s, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var f in _atelier.Familles)
        {
            var i = new MenuItem { Header = f.Titre, ToolTip = f.Aide };
            i.Click += (_, _) => Ajouter(f);
            m.Items.Add(i);
        }
        var plus = new MenuItem { Header = Tr("Commandes d'un logiciel ou d'un jeu…"), ToolTip = Tr("Le preset d'un logiciel ajoute ici toutes ses commandes") };
        plus.Click += OuvrirCatalogue;
        var relier = new MenuItem { Header = Tr("Relier une application : OBS, Sillon…"), ToolTip = Tr("Agir dans une application même quand elle n'est pas devant") };
        relier.Click += OuvrirExtensions;
        m.Items.Add(new Separator());
        m.Items.Add(plus);
        m.Items.Add(relier);
        m.IsOpen = true;
    }

    private void Deplacer(object s, int pas)
    {
        if (_atelier.Etapes is not { } l) return;
        var i = l.IndexOf(Donnee<Etape>(s));
        if (i >= 0 && i + pas >= 0 && i + pas < l.Count) l.Move(i, i + pas);
    }

    private void MonterEtape(object s, RoutedEventArgs e) => Deplacer(s, -1);
    private void DescendreEtape(object s, RoutedEventArgs e) => Deplacer(s, 1);
    private void RetirerEtape(object s, RoutedEventArgs e) => _atelier.Etapes?.Remove(Donnee<Etape>(s));

    private bool DemanderSon(EtapeSon son)
    {
        var d = new OpenFileDialog { Title = Tr("Choisir un son"), Filter = Tr("Sons|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.wma;*.ogg;*.opus|Tous les fichiers|*.*") };
        if (son.Fichier != "") d.InitialDirectory = System.IO.Path.GetDirectoryName(son.Fichier);
        if (d.ShowDialog(this) != true) return false;
        son.Fichier = d.FileName;
        _ = Task.Run(() => _atelier.Mixeur.Preparer([d.FileName]));
        return true;
    }

    private void ChoisirSon(object s, RoutedEventArgs e) => DemanderSon(Donnee<EtapeSon>(s));

    private bool DemanderImage(EtapeImage image)
    {
        var d = new OpenFileDialog { Title = Tr("Choisir une image"), Filter = Tr("Images|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.avif|Tous les fichiers|*.*") };
        if (image.Fichier != "") d.InitialDirectory = System.IO.Path.GetDirectoryName(image.Fichier);
        if (d.ShowDialog(this) != true) return false;
        image.Fichier = d.FileName;
        return true;
    }

    private void ChoisirImage(object s, RoutedEventArgs e) => DemanderImage(Donnee<EtapeImage>(s));

    private void ChoisirCible(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Title = Tr("Choisir une application ou un fichier"), Filter = Tr("Tous les fichiers|*.*|Applications|*.exe;*.lnk"), DereferenceLinks = false };
        if (d.ShowDialog(this) == true) Donnee<EtapeOuvrir>(s).Cible = d.FileName;
    }

    private void ChoisirDossier(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = Tr("Choisir un dossier") };
        if (d.ShowDialog(this) == true) Donnee<EtapeOuvrir>(s).Cible = d.FolderName;
    }

    // ---------- Saisie d'un raccourci ----------

    private void InsererCaractere(object s, RoutedEventArgs e)
    {
        var etape = Donnee<EtapeTexte>(s);
        var champ = Dessous(Bulle).OfType<TextBox>().FirstOrDefault(x => x.DataContext == etape);
        if (FenetreCaracteres.Demander(this, _atelier) is not { } c) return;
        if (champ is null) { etape.Texte += c; return; }
        champ.SelectedText = c;
        champ.CaretIndex = champ.SelectionStart + c.Length;
        champ.Focus();
    }

    internal static IEnumerable<DependencyObject> Dessous(DependencyObject o)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var enfant = System.Windows.Media.VisualTreeHelper.GetChild(o, i);
            yield return enfant;
            foreach (var x in Dessous(enfant)) yield return x;
        }
    }

    // ---------- Raccourci fait au clavier ----------

    private void Saisir(object s, RoutedEventArgs e) => Saisir(Donnee<EtapeRaccourci>(s), (Button)s);

    private void Saisir(EtapeRaccourci etape, Button b)
    {
        FinirSaisie();
        // Filet : quoi qu'il arrive, le clavier est rendu à Windows.
        var delai = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        delai.Tick += (_, _) => FinirSaisie();
        SaisieClavier? c = null;
        c = new SaisieClavier(lu => Dispatcher.BeginInvoke(() =>
        {
            if (_saisie?.Capture != c) return;
            var connues = lu.Suite.Prepend(lu.Vk).Where(v => v != 0 && TouchesWindows.Toutes.Any(t => t.Vk == v)).ToArray();
            if (connues.Length < lu.Suite.Length + (lu.Vk == 0 ? 0 : 1)) _atelier.Dire("", Tr("Une de ces touches ne peut pas être envoyée, elle est laissée de côté."), true);
            if (connues.Length > 0 || lu.Mods != 0) (etape.Mods, etape.Vk, etape.Suite) = (lu.Mods, connues.FirstOrDefault(), [.. connues.Skip(1)]);
            b.Content = etape.Resume + (lu.Relachee ? "" : " + …");
            // Un court silence, mains levées, termine le raccourci : on peut donc aussi l'enfoncer touche après touche.
            delai.Stop();
            delai.Interval = lu.Relachee ? TimeSpan.FromMilliseconds(900) : TimeSpan.FromSeconds(15);
            delai.Start();
        }));
        if (!c.Active)
        {
            c.Dispose();
            _atelier.Dire("", Tr("Windows refuse la capture du clavier. Choisissez le raccourci avec « Liste »."), true);
            return;
        }
        _saisie = (b, c, delai);
        delai.Start();
        b.Content = Tr("Faites le raccourci sur votre clavier…");
        (b.BorderBrush, b.BorderThickness) = ((System.Windows.Media.Brush)FindResource("Lampe"), new(2));
    }

    private void FinirSaisie()
    {
        if (_saisie is not { } x) return;
        _saisie = null;
        x.Delai.Stop();
        x.Capture.Dispose();
        Rendre(x.Bouton);
    }

    private static void Rendre(Button b)
    {
        b.ClearValue(ContentProperty);
        b.ClearValue(BorderBrushProperty);
        b.ClearValue(BorderThicknessProperty);
    }

    /// <summary>Un raccourci tout juste ajouté attend aussitôt qu'on le fasse : pas de clic de plus.</summary>
    private void SaisirDesQueVisible(EtapeRaccourci etape) => Dispatcher.BeginInvoke(() =>
    {
        if (IsActive && Dessous(Bulle).OfType<Button>().FirstOrDefault(x => x.Tag is "Saisie" && x.DataContext == etape) is { } b) Saisir(etape, b);
    }, System.Windows.Threading.DispatcherPriority.ContextIdle);

    /// <summary>Un clic n'importe où abandonne la saisie ; sur le même bouton, il ne la relance pas.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        if (_saisie is { } x)
        {
            FinirSaisie();
            if (x.Bouton.IsMouseOver) e.Handled = true;
        }
        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // En vérification, les touches arrivent aussi à la fenêtre : elles ne doivent rien y actionner.
        if (_atelier.Verification is not null) { e.Handled = true; return; }
        if (_saisie is not null) { e.Handled = true; return; } // la touche qui a cliqué sur le bouton, encore tenue
        if (e.OriginalSource is not TextBox) e.Handled = Commande(e.Key, Keyboard.Modifiers);
        else if (e.Key == Key.Escape && _atelier.Selection is not null) { e.Handled = true; _atelier.Selection = null; }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (_atelier.Verification is not null) e.Handled = true;
        base.OnPreviewKeyUp(e);
    }

    private bool Commande(Key k, ModifierKeys m)
    {
        switch (k, m)
        {
            case (Key.Escape, ModifierKeys.None) when _atelier.Selection is not null: _atelier.Selection = null; return true;
            case (Key.Escape, ModifierKeys.None) when _atelier.SonAPoser is not null: _atelier.AbandonnerPose(); return true;
            case (Key.C, ModifierKeys.Control): _atelier.CopierTouche(); return true;
            case (Key.V, ModifierKeys.Control): _atelier.CollerTouche(); return true;
            case (Key.Z, ModifierKeys.Control): _atelier.Annuler(); return true;
            default: return false;
        }
    }

    /// <summary>Alt puis F4, tapées pour la vérification, ne doivent pas fermer la fenêtre.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_atelier.Verification is not null && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) e.Cancel = true;
        base.OnClosing(e);
    }

    private void PasserTouche(object s, RoutedEventArgs e) => _atelier.PasserTouche(_atelier.Verification?.Cible);

    private void PasserLeReste(object s, RoutedEventArgs e)
    {
        if (_atelier.Verification is not { } v) return;
        if (MessageBox.Show(this, TrF($"Passer les {v.Reste} touches restantes ? Elles restent réglables, mais rien ne dira si elles répondent."), "PlagniDeck", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            _atelier.PasserLeReste();
    }

    private void FinirVerification(object s, RoutedEventArgs e) => _atelier.FinirVerification();

    private void CopierReleve(object s, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_atelier.Verification?.Releve() ?? ""); _atelier.Dire("", Tr("Relevé copié."), false); }
        catch (System.Runtime.InteropServices.ExternalException) { _atelier.Dire("", Tr("Le presse-papiers est occupé, réessayez."), true); }
    }

    // ---------- Apparence ----------

    private void OuvrirIcones(object s, RoutedEventArgs e) => PopupIcones.IsOpen = true;
    private void PrendreIcone(object s, RoutedEventArgs e) => PoserIcone(Donnee<string>(s));
    private void IconeAuto(object s, RoutedEventArgs e) => PoserIcone("");

    private void PoserIcone(string i)
    {
        PopupIcones.IsOpen = false;
        if (_atelier.Edition is { } a) a.Icone = i;
    }

    private async void Essayer(object s, RoutedEventArgs e) => await _atelier.Essayer(TimeSpan.Zero);
    private async void EssayerPlusTard(object s, RoutedEventArgs e) => await _atelier.Essayer(TimeSpan.FromSeconds(3));
    private void Copier(object s, RoutedEventArgs e) => _atelier.CopierTouche();
    private void Coller(object s, RoutedEventArgs e) => _atelier.CollerTouche();
    private void Vider(object s, RoutedEventArgs e) => _atelier.ViderTouche();

    // ---------- Profils ----------

    private void NouveauProfil(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)s, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var vide = new MenuItem { Header = Tr("Profil vide…") };
        vide.Click += (_, _) => { if (FenetreNom.Demander(this, Tr("Nouveau profil"), "") is { } n) _atelier.AjouterProfil(n); };
        var importer = new MenuItem { Header = Tr("Importer un preset…") };
        importer.Click += (_, _) => FenetrePreset.Importer(this, _atelier);
        m.Items.Add(vide);
        var enPlus = new MenuItem { Header = Tr("Touches en plus pour les jeux…"), ToolTip = Tr("Chaque touche en envoie une que votre clavier habituel n'a pas") };
        enPlus.Click += (_, _) => FenetreTouchesEnPlus.Ouvrir(this, _atelier);
        m.Items.Add(enPlus);
        var enLigne = new MenuItem { Header = Tr("Trouver un preset en ligne…") };
        enLigne.Click += OuvrirCatalogue;
        m.Items.Add(new Separator());
        m.Items.Add(enLigne);
        m.Items.Add(importer);
        var extensions = new MenuItem { Header = Tr("Extensions…") };
        extensions.Click += OuvrirExtensions;
        m.Items.Add(new Separator());
        m.Items.Add(extensions);
        m.IsOpen = true;
    }

    private void MenuProfil(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)s, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Entree(string titre, Action faire, bool possible = true)
        {
            var i = new MenuItem { Header = titre, IsEnabled = possible };
            i.Click += (_, _) => faire();
            m.Items.Add(i);
        }
        var p = _atelier.ProfilActif;
        Entree(Tr("Renommer…"), () => { if (FenetreNom.Demander(this, Tr("Renommer le profil"), p.Nom) is { } n) { p.Nom = n; _atelier.Planifier(); } });
        Entree(p.Programmes.Count > 0 ? Tr("Jeu qui l'active…") : Tr("Activer avec un jeu…"), () => FenetreJeu.Ouvrir(this, _atelier));
        Entree(Tr("Dupliquer…"), () => { if (FenetreNom.Demander(this, Tr("Dupliquer le profil"), p.Nom + Tr(" (copie)")) is { } n) _atelier.AjouterProfil(n, p); });
        Entree(Tr("Exporter en preset…"), () => FenetrePreset.Exporter(this, _atelier), p.Touches.Count > 0);
        Entree(Tr("Supprimer…"), () =>
        {
            if (MessageBox.Show(this, TrF($"Supprimer le profil « {p.Nom} » et ses {p.Touches.Count} touche(s) réglée(s) ?"), "PlagniDeck", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                _atelier.SupprimerProfil();
        }, _atelier.Profils.Count > 1);
        m.IsOpen = true;
    }

    private void MenuClaviers(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)s, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (cle, f) in _atelier.Claviers)
        {
            var i = new MenuItem { Header = f.NomAffiche.Replace("_", "__"), InputGestureText = _atelier.EtatDe(f), IsChecked = cle == _atelier.Reglages.Actif };
            i.Click += (_, _) => { if (!_atelier.PasserA(cle)) _atelier.Dire("", Tr("Terminez d'abord la vérification en cours."), true); };
            m.Items.Add(i);
        }
        if (m.Items.Count > 0) m.Items.Add(new Separator());
        var libre = _atelier.Verification is null;
        var regler = new MenuItem { Header = Tr("Configurer le clavier…"), FontWeight = FontWeights.SemiBold };
        regler.Click += OuvrirClavier;
        m.Items.Add(regler);
        var ajouter = new MenuItem { Header = Tr("Ajouter un clavier…"), IsEnabled = libre };
        ajouter.Click += (_, _) => new FenetreClavier(_atelier, ajouter: true) { Owner = this }.ShowDialog();
        m.Items.Add(ajouter);
        var assistant = new MenuItem { Header = Tr("Assistant de démarrage…"), IsEnabled = libre };
        assistant.Click += OuvrirAssistant;
        m.Items.Add(assistant);
        if (_atelier.NomClavier != "")
        {
            var nom = new MenuItem { Header = Tr("Renommer ce clavier…") };
            nom.Click += (_, _) => { if (FenetreNom.Demander(this, Tr("Renommer le clavier"), _atelier.NomClavier) is { } n) _atelier.RenommerClavier(n); };
            m.Items.Add(nom);
            var suppr = new MenuItem { Header = Tr("Supprimer ce clavier…"), IsEnabled = libre };
            suppr.Click += (_, _) => SupprimerClavier();
            m.Items.Add(suppr);
        }
        m.IsOpen = true;
    }

    private void SupprimerClavier()
    {
        var f = _atelier.Fiche;
        if (_atelier.ARendreAvant(f))
        {
            if (MessageBox.Show(this, TrF($"« {f.NomAffiche} » est réservé à PlagniDeck. Rendez-le d'abord à Windows, sinon il n'écrirait plus nulle part.\n\nOuvrir la page où le rendre ?"),
                "PlagniDeck", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes) OuvrirClavier(this, new());
            return;
        }
        var n = f.Profils.Sum(p => p.Touches.Count);
        if (MessageBox.Show(this, TrF($"Supprimer « {f.NomAffiche} », ses {Nombre(f.Profils.Count, "profil")} et ses {Nombre(n, "touche")} réglées ? C'est définitif. Pour garder un profil, exportez-le d'abord en preset.")
            + (_atelier.ResteReserve(f) ? Tr("\n\nCe clavier est débranché, mais toujours réservé sur sa prise. S'il y revient, il n'écrira pas : PlagniDeck le reprendra à son prochain démarrage, et vous pourrez le rendre à Windows.") : ""),
            "PlagniDeck", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var nom = f.NomAffiche;
        if (_atelier.Fiche == f && _atelier.SupprimerClavier(_atelier.Reglages.Actif)) _atelier.Dire("", TrF($"Clavier « {nom} » supprimé."), false);
        else _atelier.Dire("", Tr("Le clavier n'a pas été supprimé : il vient de changer. Réessayez."), true);
    }

    private async void InstallerMaj(object s, RoutedEventArgs e) { if (_atelier.Maj is { } m) { await m.Installer(); _atelier.Dire("", m.Etat, true); } }

    private void OuvrirClavier(object s, RoutedEventArgs e) => new FenetreClavier(_atelier) { Owner = this }.ShowDialog();

    private void OuvrirAssistant(object s, RoutedEventArgs e) => OuvrirAssistant();

    /// <summary>L'assistant de démarrage, puis ce que l'utilisateur a choisi sur son dernier écran.</summary>
    internal void OuvrirAssistant()
    {
        if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
        if (_atelier.Verification is not null) { _atelier.Dire("", Tr("Terminez d'abord la vérification en cours."), true); return; }
        _atelier.Selection = null;
        _atelier.ModePlanche = false;
        switch (FenetreAssistant.Ouvrir(this, _atelier))
        {
            case SuiteAssistant.Verifier: _atelier.CommencerVerification(refaire: false); break;
            case SuiteAssistant.Presets: FenetreCatalogue.Ouvrir(this, _atelier); break;
        }
    }
}

/// <summary>Petite demande de nom, sans fichier XAML : un champ et deux boutons.</summary>
public static class FenetreNom
{
    public static string? Demander(Window parent, string titre, string valeur)
    {
        var champ = new TextBox { Text = valeur, MaxLength = 40, Margin = new(0, 0, 0, 18) };
        var ok = new Button { Content = Tr("Valider"), IsDefault = true, MinWidth = 100 };
        var non = new Button { Content = Tr("Annuler"), IsCancel = true, MinWidth = 100, Margin = new(10, 0, 0, 0) };
        var f = new Window
        {
            Title = titre, Owner = parent, Width = 400, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = (System.Windows.Media.Brush)parent.FindResource("Fond"),
            Content = new StackPanel
            {
                Margin = new(22),
                Children =
                {
                    new TextBlock { Text = Tr("Nom"), Style = (Style)parent.FindResource("Intitule") }, champ,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, non } },
                },
            },
        };
        Fenetres.Assombrir(f);
        ok.Click += (_, _) => f.DialogResult = champ.Text.Trim() != "";
        f.Loaded += (_, _) => { champ.Focus(); champ.SelectAll(); };
        return f.ShowDialog() == true ? champ.Text.Trim() : null;
    }
}
