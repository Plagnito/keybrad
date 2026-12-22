using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>L'assistant de démarrage à l'écran. Toute sa logique est dans <see cref="Assistant"/> ; ici, on montre et on transmet.</summary>
public partial class FenetreAssistant : Window
{
    private readonly Atelier _atelier;
    private readonly Assistant _m;
    private SourceRaw? _ecoute;
    private IReadOnlyList<ToucheVue> _touches = [];
    private EtapeAssistant? _montree;
    private bool _pret, _essai;

    public SuiteAssistant SuiteVoulue { get; private set; }

    /// <summary>Ouvre l'assistant et attend sa fin. Fermé en route, il ne laisse rien derrière lui.</summary>
    public static SuiteAssistant Ouvrir(Window parent, Atelier atelier)
    {
        var f = new FenetreAssistant(atelier, atelier.NouvelAssistant()) { Owner = parent };
        f.ShowDialog();
        atelier.Devant = parent.IsActive;
        return f.SuiteVoulue;
    }

    internal FenetreAssistant(Atelier atelier, Assistant modele)
    {
        (_atelier, _m) = (atelier, modele);
        InitializeComponent();
        DataContext = modele;
        Fenetres.Assombrir(this);
        ListeLettres.ItemsSource = Disposition.Legendes.Select(l => new KeyValuePair<string, string>(l.Key, l.Value.Nom)).ToList();
        _pret = true;
        // Une seule écoute par application : le mode essai s'efface. Un clavier réservé, que Windows n'entend plus, passe par la capture.
        atelier.SuspendreEssai(true);
        atelier.Capturer((usage, enfonce) => Recevoir(new(atelier.Reglages.Clavier, usage, enfonce)));
        if (atelier.Materiel)
        {
            _ecoute = new SourceRaw();
            _ecoute.Frappe += f => Dispatcher.BeginInvoke(() => Recevoir(f));
            _ecoute.Debranche += i => Dispatcher.BeginInvoke(() => _m.Debrancher(i));
        }
        atelier.Moteur.Trace += Resultat;
        modele.PropertyChanged += (_, _) => Afficher();
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Afficher();
    }

    private static Visibility Si(bool oui) => oui ? Visibility.Visible : Visibility.Collapsed;

    private void Afficher()
    {
        var e = _m.Etape;
        EcranClavier.Visibility = Si(e == EtapeAssistant.Clavier && !_m.Seul);
        EcranSeul.Visibility = Si(_m.Seul);
        EcranForme.Visibility = Si(e == EtapeAssistant.Forme);
        EcranAction.Visibility = Si(e == EtapeAssistant.Action);
        EcranTouche.Visibility = Si(e == EtapeAssistant.Touche);
        EcranFin.Visibility = Si(e == EtapeAssistant.Fin);
        TexteAvis.Visibility = Si(e is EtapeAssistant.Clavier or EtapeAssistant.Touche && !_m.Seul);
        BoutonPasser.Visibility = Si(e != EtapeAssistant.Fin);

        BoutonSuite.Content = _m.Seul ? Tr("Continuer sans second clavier") : e switch
        {
            EtapeAssistant.Touche => Tr("Garder cette touche"),
            EtapeAssistant.Fin when _m.AVerifier => Tr("Vérifier les touches"),
            EtapeAssistant.Fin => Tr("Terminer"),
            _ => Tr("Continuer"),
        };
        BoutonSuite.IsEnabled = _m.PeutAvancer || _m.Seul || e == EtapeAssistant.Fin;
        BoutonAutre.Content = e == EtapeAssistant.Fin ? (_m.AVerifier ? Tr("Plus tard") : Tr("Voir les presets en ligne"))
            : e == EtapeAssistant.Clavier && !_m.Seul ? Tr("Recommencer") : Tr("Revenir");
        BoutonAutre.Visibility = Si(e == EtapeAssistant.Fin || _m.PeutReculer);

        MontrerClaviers();
        FormeGrande.IsChecked = _m.Grand == true;
        FormePetite.IsChecked = _m.Grand == false;
        var us = _m.Lettres == "US";
        DessinGrand.Plan = us ? PlanClavier.CompletAnsi : PlanClavier.Complet;
        DessinPetit.Plan = us ? PlanClavier.CompactAnsi : PlanClavier.Compact;
        ListeLettres.SelectedValue = _m.Lettres;
        if (e == EtapeAssistant.Touche) MontrerTouche(refaire: _montree != e);
        if (e == EtapeAssistant.Fin) (ToucheFin.Text, ActionFin.Text) = (_m.Legende(_m.Touche), _m.Action!.Nom);
        _montree = e;
    }

    private void MontrerClaviers()
    {
        void Carte(Border b, bool attendu, bool fait)
        {
            b.BorderBrush = (Brush)FindResource(fait ? "Vert" : attendu ? "Lampe" : "Filet");
            b.Opacity = fait || attendu ? 1 : .5;
        }
        var (second, ecrire) = (_m.Interface != "", _m.Principal != "");
        Carte(CarteSecond, !second, second);
        Carte(CarteEcrire, second && !ecrire, ecrire);
        EtatSecond.Text = !second ? Tr("Appuyez sur une de ses lettres.") : _m.Vu is { Nom: { Length: > 0 } nom } ? TrF($"Reconnu : {nom}") : Tr("Reconnu.");
        EtatEcrire.Text = ecrire ? Tr("Reconnu. Il ne change pas.") : second ? Tr("Appuyez sur une de ses lettres.") : Tr("Ce sera son tour juste après.");
        BoutonSeul.Content = _m.Actuel is { } a ? TrF($"Garder le clavier actuel : {_atelier.NomClavier}") : Tr("Je n'ai qu'un clavier");
        BoutonSeul.Visibility = Si(!_m.PeutAvancer);
    }

    private void MontrerTouche(bool refaire)
    {
        if (refaire)
        {
            _touches = [.. _m.Plan.Touches.Select(t => new ToucheVue(t) { Legende = _m.Legende(t.Id), Affectation = _m.TouchesReglees.GetValueOrDefault(t.Id) })];
            (Dessin.Width, Dessin.Height, Dessin.ItemsSource) = (_m.Plan.Largeur, _m.Plan.Hauteur, _touches);
        }
        foreach (var t in _touches.Where(t => t.Active && !_m.TouchesReglees.ContainsKey(t.Id)))
        {
            var choisie = t.Id == _m.Touche;
            if (choisie == t.Selectionnee) continue;
            (t.Affectation, t.Selectionnee) = (choisie ? _m.Action!.Creer() : null, choisie);
        }
    }

    // ---------- Touches et clics ----------

    internal void Recevoir(FrappeBrute f)
    {
        if (_m.Etape == EtapeAssistant.Touche && f.Interface.Equals(_m.Interface, StringComparison.OrdinalIgnoreCase)
            && _m.Plan.DepuisUsage(f.Usage) is { } p && _touches.FirstOrDefault(t => t.Id == p.Id) is { } vue) vue.Enfoncee = f.Enfonce;
        if (_m.Recevoir(f)) Essayer();
    }

    private void CliquerTouche(object s, RoutedEventArgs e) { if (_m.Cliquer(((ToucheVue)((FrameworkElement)s).DataContext).Id)) Essayer(); }

    private void Essayer()
    {
        _essai = true;
        _ = _atelier.Moteur.Essayer("assistant", _m.Action!.Creer(), _m.Legende(_m.Touche));
    }

    private void Resultat(Trace t) => Dispatcher.BeginInvoke(() =>
    {
        if (!_essai) return;
        _essai = false;
        _m.Constater(t.Erreur ? t.Texte : null);
    });

    private void PrendreForme(object s, RoutedEventArgs e) => _m.ChoisirForme(s == FormeGrande);
    private void PrendreLettres(object s, SelectionChangedEventArgs e) { if (_pret && ListeLettres.SelectedValue is string v && v != _m.Lettres) _m.ChoisirLettres(v); }
    private void PrendreAction(object s, RoutedEventArgs e) => _m.ChoisirAction((ActionProposee)((FrameworkElement)s).DataContext);
    private void MontrerIcone(object s, RoutedEventArgs e) =>
        ((TextBlock)((StackPanel)((RadioButton)s).Content).Children[0]).Text = Icones.Pour(((ActionProposee)((FrameworkElement)s).DataContext).Creer().Etapes[0]);

    private void Seul(object s, RoutedEventArgs e) { if (_m.Actuel is null) _m.ExpliquerSeul(); else _m.GarderActuel(); }

    private void Suite(object s, RoutedEventArgs e)
    {
        if (_m.Seul) _m.ContinuerSansClavier();
        else if (_m.Etape == EtapeAssistant.Touche) _atelier.Adopter(_m);
        else if (_m.Etape != EtapeAssistant.Fin) _m.Avancer();
        else { SuiteVoulue = _m.AVerifier ? SuiteAssistant.Verifier : SuiteAssistant.Rien; Close(); }
    }

    private void Autre(object s, RoutedEventArgs e)
    {
        if (_m.Etape != EtapeAssistant.Fin) { _m.Reculer(); return; }
        SuiteVoulue = _m.AVerifier ? SuiteAssistant.Rien : SuiteAssistant.Presets;
        Close();
    }

    private void Passer(object s, RoutedEventArgs e) => Close();

    /// <summary>Le second clavier écrit encore dans Windows : ses touches ne doivent ni cliquer un bouton ni fermer la fenêtre.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e) { if (_m.Ecoute) e.Handled = true; base.OnPreviewKeyDown(e); }
    protected override void OnPreviewKeyUp(KeyEventArgs e) { if (_m.Ecoute) e.Handled = true; base.OnPreviewKeyUp(e); }

    protected override void OnClosed(EventArgs e)
    {
        _atelier.Moteur.Trace -= Resultat;
        _ecoute?.Dispose();
        _ecoute = null;
        _atelier.Capturer(null);
        _atelier.SuspendreEssai(false);
        _atelier.RetenirAssistantVu();
        if (_m.Etape != EtapeAssistant.Fin) _atelier.Dire("", Tr("Assistant fermé, rien n'a été changé. Il se rouvre depuis le menu du clavier, en haut à droite."), false);
        base.OnClosed(e);
    }
}
