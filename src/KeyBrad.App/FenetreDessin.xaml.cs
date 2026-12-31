using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Dessiner un clavier de n'importe quelle forme en appuyant sur ses touches, rangée par rangée.</summary>
public partial class FenetreDessin : Window
{
    private readonly Atelier _atelier;
    private readonly Dictionary<string, string> _etiquettes;
    private readonly bool _reserve;
    private EditeurDessin _editeur;
    private readonly Rectangle _bande = new() { RadiusX = 10, RadiusY = 10 };
    private readonly Dictionary<string, Button> _touches = [];
    private bool _pret;

    public static bool Ouvrir(Window parent, Atelier atelier) => new FenetreDessin(atelier) { Owner = parent }.ShowDialog() == true;

    internal FenetreDessin(Atelier atelier)
    {
        _atelier = atelier;
        _reserve = atelier.ClavierLu;
        _etiquettes = new(atelier.Fiche.Etiquettes);
        _editeur = new EditeurDessin(atelier.Fiche.Dessin);
        InitializeComponent();
        Fenetres.Assombrir(this);
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        (_bande.Stroke, _bande.Fill) = ((Brush)FindResource("Filet"), (Brush)FindResource("Carte"));
        Canvas.SetLeft(_bande, -8);
        Toile.Children.Add(_bande);
        atelier.Capturer(Recevoir);
        foreach (var p in new[] { BordDroit, BordBas, Coin })
        {
            p.DragStarted += (_, _) =>
            {
                Prendre();
                // On attrape rarement le bord au pixel près : garder l'écart évite un saut au départ.
                if (_tirage is { Touche: var t }) _ecart = new Point(t.X + t.L, t.Y + t.H) - Mouse.GetPosition(Toile);
            };
            p.DragDelta += (_, _) => Tirer(p != BordBas, p != BordDroit, Mouse.GetPosition(Toile) + _ecart);
            p.DragCompleted += (_, _) => Lacher();
        }
        Montrer();
    }

    protected override void OnClosed(EventArgs e)
    {
        _atelier.Capturer(null);
        base.OnClosed(e);
    }

    // ---------- Touches ----------

    /// <summary>Pas encore réservé, le clavier écrit aussi dans Windows : ses touches ne doivent rien déclencher dans cette fenêtre.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e) { if (!Etiquette.IsKeyboardFocused) e.Handled = true; base.OnPreviewKeyDown(e); }
    protected override void OnPreviewKeyUp(KeyEventArgs e) { if (!Etiquette.IsKeyboardFocused) e.Handled = true; base.OnPreviewKeyUp(e); }

    internal void Recevoir(byte code, bool enfonce)
    {
        if (_tirage is not null) return; // une main tient un bord
        // Pendant l'écriture d'une étiquette avec ce clavier, ses lettres vont au texte.
        if (!enfonce || !_reserve && Etiquette.IsKeyboardFocused) return;
        var r = _editeur.Appuyer(code);
        Montrer(r switch
        {
            Appui.DejaLa => Tr("Cette touche est déjà dessinée : la voici. Vous pouvez la retoucher, ou continuer."),
            Appui.Refusee => Tr("Cette rangée est pleine, ou ce code n'est pas celui d'une touche."),
            _ => null,
        });
    }

    // ---------- Dessin ----------

    internal void Montrer(string? note = null)
    {
        _pret = false;
        var plan = PlanClavier.Dessine(_editeur.Dessin);
        var v = _atelier.Variante;
        // Pendant qu'on tire un bord, l'échelle ne bouge pas : la touche fuirait sous la souris.
        var fige = _tirage is not null;
        if (!fige) Toile.Width = Math.Max(plan.Largeur, 400);
        var (haut, fond) = PlanClavier.Bandes(_editeur.Dessin)[_editeur.Rang];
        if (!fige) Toile.Height = Math.Max(plan.Hauteur, fond);
        (_bande.Width, _bande.Height) = (Toile.Width + 16, fond - haut + 12);
        Canvas.SetTop(_bande, haut - 6);
        _bande.Visibility = plan.Touches.Count > 0 || _editeur.Dessin.Rangees.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var id in _touches.Keys.Where(id => plan.Touche(id) is null).ToList()) { _touches.Remove(id, out var b); Toile.Children.Remove(b); }
        foreach (var t in plan.Touches)
        {
            if (!_touches.TryGetValue(t.Id, out var b))
            {
                b = _touches[t.Id] = new Button { Style = (Style)FindResource("Touche"), Focusable = false, ToolTip = t.Muette ? Tr("Touche sans code") : null };
                b.Click += (_, _) => { _editeur.Choisir(t.Id); Keyboard.ClearFocus(); Montrer(); };
                Toile.Children.Add(b);
            }
            // Ne refaire que les touches dont la forme change : tirer un bord doit rester fluide.
            if (b.DataContext is not ToucheVue vue || vue.Physique with { X = t.X, Y = t.Y } != t) b.DataContext = vue = new ToucheVue(t);
            vue.Legende = _etiquettes.GetValueOrDefault(t.Id) ?? Disposition.Legende(t.Id, v);
            vue.Verif = _editeur.Vus.Contains(t.Usage) ? EtatVerif.Vue : EtatVerif.Aucun;
            vue.Selectionnee = t.Id == _editeur.Choisie?.Id;
            Canvas.SetLeft(b, t.X);
            Canvas.SetTop(b, t.Y);
        }
        var c = _editeur.Choisie;
        PlacerPoignees(c is null ? null : plan.Touche(c.Id));
        BoutonEquerre.Visibility = c?.Id == "Entree" ? Visibility.Visible : Visibility.Collapsed;
        BlocTouche.IsEnabled = c is not null;
        BlocTouche.Opacity = c is null ? .4 : 1;
        Etiquette.Text = c is null ? "" : _etiquettes.GetValueOrDefault(c.Id) ?? Disposition.Legende(c.Id, v);
        var total = plan.Touches.Count;
        Vide.Visibility = total == 0 && _editeur.Dessin.Rangees.Count == 1 ? Visibility.Visible : Visibility.Collapsed;
        Consigne.Text = note ?? (total == 0 ? Tr("Appuyez sur les touches une par une, de gauche à droite. À la fin d'une rangée, cliquez sur « Rangée suivante ».")
            : TrF($"Rangée {_editeur.Rang + 1}. Appuyez sur les touches suivantes, ou cliquez sur une touche du dessin : ses points jaunes se tirent pour changer sa taille."))
            + (_reserve ? "" : Tr(" Ce clavier n'est pas réservé : évitez la touche Windows, Impr et les verrous, qui agiraient pour de vrai."));
        Compte.Text = total == 0 ? "" : TrF($"{total} touche{(total > 1 ? "s" : "")}, {_editeur.Dessin.Rangees.Count(r => r.Touches.Count > 0)} rangée(s)");
        BoutonEnregistrer.IsEnabled = plan.Touches.Any(t => !t.Muette);
        BoutonAnnuler.IsEnabled = _editeur.PeutAnnuler;
        _pret = true;
    }

    // ---------- Taille à la souris ----------

    /// <summary>Touche prise, telle qu'elle était, et bords des autres où elle peut s'aligner.</summary>
    private (TouchePhysique Touche, double[] X, double[] Y)? _tirage;

    private Vector _ecart;

    private void PlacerPoignees(TouchePhysique? t)
    {
        foreach (var p in new[] { BordDroit, BordBas, Coin }) p.Visibility = t is null || p != BordDroit && t.EstEntree ? Visibility.Collapsed : Visibility.Visible;
        if (t is null) return;
        (BordDroit.Height, BordBas.Width) = (Math.Max(12, t.H - 12), Math.Max(12, t.L - 12));
        void Poser(Thumb p, double x, double y) { Canvas.SetLeft(p, x); Canvas.SetTop(p, y); }
        Poser(BordDroit, t.X + t.L - 8, t.Y);
        Poser(BordBas, t.X, t.Y + t.H - 8);
        Poser(Coin, t.X + t.L - 9, t.Y + t.H - 9);
    }

    internal void Prendre()
    {
        if (_editeur.Choisie is not { } c) return;
        var plan = PlanClavier.Dessine(_editeur.Dessin);
        var t = plan.Touche(c.Id)!;
        // Seulement les rangées qui ne bougent pas avec elle.
        var autres = plan.Touches.Where(o => o.Id != t.Id).ToList();
        _editeur.Saisir();
        _tirage = (t, [.. autres.Where(o => o.Y != t.Y).SelectMany(o => new[] { o.X + o.L, o.X - PlanClavier.Jeu })], [.. autres.Where(o => o.Y <= t.Y).Select(o => o.Y + o.H)]);
    }

    /// <summary>Le bord suit la souris par petits pas, et s'arrête volontiers à hauteur d'une autre touche.</summary>
    internal void Tirer(bool enLargeur, bool enHauteur, Point souris)
    {
        if (_tirage is not { } p || _editeur.Choisie is not { } c) return;
        static double Aimanter(double v, double[] bords) => bords.Where(b => Math.Abs(b - v) < 5).OrderBy(b => Math.Abs(b - v)).Select(b => (double?)b).FirstOrDefault() is { } b ? b : double.NaN;
        static double Mesure(double bord, double origine, double[] bords)
        {
            var a = Aimanter(bord, bords);
            var v = ((double.IsNaN(a) ? bord : a) - origine + PlanClavier.Jeu) / PlanClavier.U;
            return double.IsNaN(a) ? Math.Round(v * 20) / 20 : v;
        }
        var (l, h) = (c.Largeur, c.Hauteur);
        _editeur.Tailler(enLargeur ? Mesure(souris.X, p.Touche.X, p.X) : l, enHauteur ? Mesure(souris.Y, p.Touche.Y, p.Y) : h);
        if ((l, h) != (c.Largeur, c.Hauteur)) Montrer(TrF($"Largeur {c.Largeur:0.##}, hauteur {c.Hauteur:0.##} (1 = une touche ordinaire)."));
    }

    internal void Lacher()
    {
        if (_tirage is null) return;
        _tirage = null;
        _editeur.Lacher();
        Montrer();
    }

    private void Faire(Action quoi) { quoi(); Keyboard.ClearFocus(); Montrer(); }

    private void RangeeSuivante(object s, RoutedEventArgs e)
    {
        var ok = _editeur.RangeeSuivante();
        Keyboard.ClearFocus();
        Montrer(ok ? null : Tr("Cette rangée est encore vide : ajoutez-y d'abord une touche."));
    }

    private void RangeeAuDessus(object s, RoutedEventArgs e) => Faire(() => _editeur.RangeeAuDessus());
    private void SupprimerRangee(object s, RoutedEventArgs e) => Faire(_editeur.SupprimerRangee);
    private void MoinsEspace(object s, RoutedEventArgs e) => Faire(() => _editeur.Espacer(-.1));
    private void PlusEspace(object s, RoutedEventArgs e) => Faire(() => _editeur.Espacer(.1));
    private void AjouterSansCode(object s, RoutedEventArgs e)
    {
        Faire(() => _editeur.AjouterSansCode());
        Etiquette.Focus();
    }
    private void Retrecir(object s, RoutedEventArgs e) => Faire(() => _editeur.Elargir(-.25));
    private void Elargir(object s, RoutedEventArgs e) => Faire(() => _editeur.Elargir(.25));
    private void Baisser(object s, RoutedEventArgs e) => Faire(() => _editeur.Hausser(-.25));
    private void Hausser(object s, RoutedEventArgs e) => Faire(() => _editeur.Hausser(.25));
    private void EgaliserHauteur(object s, RoutedEventArgs e) => Faire(_editeur.EgaliserHauteur);
    private void MoinsVide(object s, RoutedEventArgs e) => Faire(() => _editeur.Ecarter(-.25));
    private void PlusVide(object s, RoutedEventArgs e) => Faire(() => _editeur.Ecarter(.25));
    private void VersGauche(object s, RoutedEventArgs e) => Faire(() => _editeur.Deplacer(-1));
    private void VersDroite(object s, RoutedEventArgs e) => Faire(() => _editeur.Deplacer(1));
    private void MettreEnEquerre(object s, RoutedEventArgs e) => Faire(_editeur.MettreEnEquerre);
    private void SupprimerTouche(object s, RoutedEventArgs e) => Faire(_editeur.Supprimer);
    private void Annuler(object s, RoutedEventArgs e) => Faire(_editeur.Annuler);
    private void DepuisComplet(object s, RoutedEventArgs e) => Faire(() => _editeur.Remplacer(DessinClavier.Complet()));
    private void Effacer(object s, RoutedEventArgs e) => Faire(() => _editeur.Remplacer(new DessinClavier()));
    private void QuitterChamp(object s, MouseButtonEventArgs e) => Keyboard.ClearFocus();

    private void Etiqueter(object s, TextChangedEventArgs e)
    {
        if (!_pret || _editeur.Choisie is not { } c) return;
        var texte = Etiquette.Text.Trim();
        if (texte == "" || texte == Disposition.Legende(c.Id, _atelier.Variante)) _etiquettes.Remove(c.Id); else _etiquettes[c.Id] = texte;
        if (_touches.GetValueOrDefault(c.Id)?.DataContext is ToucheVue vue)
            vue.Legende = texte == "" ? Disposition.Legende(c.Id, _atelier.Variante) : texte;
    }

    /// <summary>Pour les captures et les essais.</summary>
    internal EditeurDessin Editeur { get => _editeur; set { _editeur = value; Montrer(); } }
    internal void Nommer(string id, string texte) => _etiquettes[id] = texte;

    // ---------- Fin ----------

    internal bool Poser()
    {
        if (_editeur.Terminer() is not { } d) return false;
        _atelier.PoserDessin(d, _editeur.Vus, _etiquettes);
        return true;
    }

    private void Enregistrer(object s, RoutedEventArgs e) { if (Poser()) DialogResult = true; }

    private void Fermer(object s, RoutedEventArgs e)
    {
        if (_editeur.PeutAnnuler && MessageBox.Show(this, Tr("Abandonner ce dessin ? Les changements seront perdus."), "PlagniDeck", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Close();
    }
}
