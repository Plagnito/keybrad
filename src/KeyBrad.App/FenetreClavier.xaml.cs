using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

public partial class FenetreClavier : Window
{
    private static readonly string SortieWindows = Tr("Celle de Windows");
    private readonly Atelier _atelier;
    private SourceRaw? _ecoute;
    private string? _candidat;
    private bool _pret, _enCours;

    /// <param name="ajouter">Demander aussitôt un nouveau clavier.</param>
    public FenetreClavier(Atelier atelier, bool ajouter = false)
    {
        _atelier = atelier;
        InitializeComponent();
        Fenetres.Assombrir(this);
        RemplirLettres();
        var sorties = new List<string> { SortieWindows };
        sorties.AddRange(MixeurWindows.Sorties());
        // Une sortie choisie mais débranchée reste affichée : la remplacer en silence tromperait.
        if (atelier.Reglages.SortieAudio != "" && !sorties.Contains(atelier.Reglages.SortieAudio)) sorties.Add(atelier.Reglages.SortieAudio);
        ListeSorties.ItemsSource = sorties;
        ListeSorties.SelectedItem = atelier.Reglages.SortieAudio == "" ? SortieWindows : atelier.Reglages.SortieAudio;
        ListeLangues.ItemsSource = new KeyValuePair<string, string>[] { new("", Tr("Comme Windows")), new("fr", "Français"), new("en", "English") };
        ListeLangues.SelectedValue = atelier.Reglages.Langue is "fr" or "en" ? atelier.Reglages.Langue : "";
        CaseDevant.IsChecked = atelier.Reglages.AgirDevant;
        CaseAdmin.IsChecked = atelier.Reglages.Administrateur;
        CaseMaj.IsChecked = atelier.Reglages.MisesAJour;
        CaseMaj.IsEnabled = BoutonChercher.IsEnabled = SuiviMaj.Installee;
        foreach (var x in new FrameworkElement[] { EtatMaj, BoutonMaj, BoutonChercher }) x.DataContext = atelier.Maj;
        TexteMaj.Text = TrF($"Version {SuiviMaj.Courante}. PlagniDeck demande à plagnito.com s'il existe une version plus récente, sans rien envoyer sur vous. ")
            + (Environment.IsPrivilegedProcess ? Tr("Elle s'installe seule, quand le pavé n'a pas servi depuis dix minutes.") : Tr("Elle se télécharge seule ; Windows demande votre accord pour l'installer."));
        _pret = true;
        // L'application principale passe à l'arrière-plan, mais c'est toujours KeyBrad qui est devant.
        // Au retour du Gestionnaire des tâches, le démarrage a pu changer.
        Activated += (_, _) => { atelier.Devant = true; AfficherDemarrage(); };
        Deactivated += (_, _) => atelier.Devant = false;
        Afficher();
        AfficherDemarrage();
        if (ajouter) Loaded += (_, _) => Choisir(this, new RoutedEventArgs());
    }

    private void RemplirLettres()
    {
        _pret = false;
        ListePlans.ItemsSource = _atelier.Fiche.PlanNomme(PlanClavier.IdPersonnel) is { } mien ? [.. PlanClavier.Tous, mien] : PlanClavier.Tous;
        ListePlans.SelectedValue = _atelier.Fiche.Plan;
        // « Selon le clavier » n'est proposé que si ce clavier annonce sa langue.
        var lue = _atelier.VarianteLue;
        ListeLegendes.ItemsSource = Disposition.Legendes.Select(l => new KeyValuePair<string, Tuple<string>>(l.Key, Tuple.Create(l.Value.Nom)))
            .Concat(lue is null ? [] : [new("AUTO", Tuple.Create(Tr("Selon le clavier : ") + Disposition.Legendes[lue].Nom))]).ToList();
        ListeLegendes.SelectedValue = lue is null ? _atelier.Variante : _atelier.Reglages.Legendes;
        _pret = true;
    }

    private void Afficher()
    {
        _atelier.ActualiserClavier();
        var id = _atelier.Reglages.Clavier;
        var etat = id == "" ? null : PiloteClavier.Lire(id);
        var reserve = _atelier.ClavierReserve;
        var aRendre = reserve || etat is { Present: true, Normale: false };
        if (_ecoute is null)
            TexteChoix.Text = id == "" ? Tr("PlagniDeck vous demandera d'appuyer sur une touche de ce clavier, puis sur une touche de celui que vous gardez pour écrire.")
                : reserve ? TrF($"{NomClavier}, réservé à PlagniDeck. Vous pouvez en ajouter un autre : chacun garde son plan et ses actions.")
                : etat is not { Present: true } ? TrF($"{NomClavier}, débranché ou branché sur une autre prise. Choisissez-le à nouveau.")
                : _atelier.Reglages.ClavierPrincipal == "" ? TrF($"{NomClavier}, branché. Refaites le choix pour montrer aussi le clavier que vous gardez pour écrire.")
                : TrF($"{NomClavier}, branché et reconnu. Chaque clavier garde son plan et ses actions.");
        var plan = _atelier.PlanChoisi;
        ListePlans.IsEnabled = ListeLegendes.IsEnabled = !_enCours && _ecoute is null;
        TextePlan.Text = !plan ? Tr("Ce clavier ne dit pas à quoi il ressemble. Choisissez son plan et ses lettres, ou dessinez-le s'il a une autre forme.")
            : id == "" ? Tr("Sert au dessin, en attendant le choix d'un clavier.")
            : _atelier.Fiche.Releve is { Terminee: true } v ? TrF($"Confirmé par la vérification : {v.Vues.Count} touches vues, {v.Passees.Count} passée(s), {_atelier.Fiche.Ajoutees.Count} ajoutée(s). En changer oblige à la refaire ; vos actions restent.")
            : Tr("À confirmer en vérifiant ses touches : une touche absente se passe, une touche imprévue s'ajoute au dessin.");
        BoutonDessiner.Content = _atelier.Fiche.Plan == PlanClavier.IdPersonnel ? Tr("Modifier mon dessin…") : Tr("Dessiner mon clavier…");
        BoutonDessiner.IsEnabled = _ecoute is null && !_enCours && id != "" && (_atelier.ClavierLu || etat is { Present: true, Normale: true });
        TextePlan.Foreground = (Brush)FindResource(plan ? "Sourd" : "Lampe");
        BoutonChoisir.IsEnabled = !_enCours;
        BoutonVerifier.IsEnabled = _ecoute is null && !_enCours && plan && (reserve || etat is { Present: true, Normale: true });
        BlocEssai.Visibility = reserve ? Visibility.Collapsed : Visibility.Visible;
        CaseEssai.IsEnabled = plan && etat is { Present: true, Normale: true };
        CaseEssai.IsChecked = _atelier.Reglages.ModeEssai;
        TexteReserve.Text = reserve ? Tr("Ce clavier n'écrit plus dans Windows : chaque touche ne fait que ce que vous lui avez donné.")
            : Tr("Étape nécessaire pour que les touches n'écrivent plus rien. Elle change le pilote de ce seul clavier, se défait à tout moment, et Windows vous demandera votre accord.");
        AvantReserve.Visibility = BoutonReserver.Visibility = reserve ? Visibility.Collapsed : Visibility.Visible;
        // Le plan peut attendre : dessiner un clavier est plus sûr une fois qu'il n'écrit plus dans Windows.
        BoutonReserver.IsEnabled = !_enCours && CaseCompris.IsChecked == true && _atelier.Reglages.ClavierPrincipal != "" && etat is { Present: true, Normale: true };
        var annexes = reserve && PiloteClavier.AnnexesActives(id).Count > 0;
        BlocAnnexes.Visibility = annexes ? Visibility.Visible : Visibility.Collapsed;
        BoutonAnnexes.IsEnabled = !_enCours && _atelier.Reglages.ClavierPrincipal != "";
        TexteIdentifiant.Text = PiloteClavier.Modele(id) is { Length: > 0 } m ? TrF($"Pour le retrouver à la main dans Windows : {m}&MI_00.") : "";
        TexteIdentifiant.Visibility = TexteIdentifiant.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        BoutonRendre.IsEnabled = !_enCours && aRendre;
        // Le thème ne grise pas un contenu composé (icône + texte) : sans ça, ils ont l'air cliquables.
        var eleve = Environment.IsPrivilegedProcess;
        TexteAdmin.Text = (eleve ? Tr("PlagniDeck tourne en ce moment en administrateur. ") : "")
            + Tr("Utile seulement pour un jeu lancé lui-même en administrateur : sans cela, Windows bloque les touches que PlagniDeck lui envoie. ")
            + Tr("Windows demandera votre accord à chaque lancement ; au démarrage de Windows, PlagniDeck part donc sans ces droits. Les programmes et commandes que PlagniDeck lance gardent des droits ordinaires.");
        BoutonRelancer.Visibility = CaseAdmin.IsChecked == true && !eleve ? Visibility.Visible : Visibility.Collapsed;
        foreach (var b in new[] { BoutonReserver, BoutonRendre }) b.Opacity = b.IsEnabled ? 1 : .4;
    }

    private string NomClavier => PiloteClavier.EstRaspberry(_atelier.Fiche.Nom) ? Tr("Clavier officiel Raspberry Pi")
        : TrF($"Clavier « {_atelier.Fiche.NomAffiche} » ({PiloteClavier.Modele(_atelier.Reglages.Clavier).Replace("&", ", ")})");

    private void Rafraichir(object s, RoutedEventArgs e) => Afficher();

    // ---------- Choix par appui ----------

    private void Choisir(object s, RoutedEventArgs e)
    {
        if (_ecoute is not null) { FinirChoix(); Afficher(); return; }
        _candidat = null;
        TexteChoix.Text = Tr("1 sur 2. Appuyez sur une lettre du clavier qui deviendra le pavé. S'il est déjà réservé, prenez-le plutôt dans la liste des claviers.");
        BoutonChoisir.Content = Tr("Annuler");
        BoutonVerifier.IsEnabled = false;
        // Une seule écoute à la fois par application : celle du mode essai s'efface pendant le choix.
        _atelier.SuspendreEssai(true);
        _ecoute = new SourceRaw();
        _ecoute.Frappe += f => Dispatcher.BeginInvoke(() => Recevoir(f));
    }

    private void Dessiner(object s, RoutedEventArgs e)
    {
        var pose = FenetreDessin.Ouvrir(this, _atelier);
        RemplirLettres();
        Afficher();
        if (pose) VerifierSiBesoin(); // rien à faire si toutes les touches ont été enfoncées
    }

    private void Verifier(object s, RoutedEventArgs e)
    {
        Close();
        _atelier.CommencerVerification(refaire: _atelier.VerificationFaite(_atelier.ClavierReserve));
    }

    /// <summary>Obligatoire une fois par clavier, dès qu'il sert pour de vrai.</summary>
    private void VerifierSiBesoin()
    {
        if (!_atelier.PlanChoisi || !_atelier.VerificationRequise) return;
        Close();
        _atelier.CommencerVerification(refaire: false);
    }

    private void Recevoir(FrappeBrute f)
    {
        if (_ecoute is null || f.Enfonce) return; // au relâchement : la seconde demande ne reçoit pas la même frappe
        if (_candidat is null)
        {
            if (PiloteClavier.Refus(f.Interface) is { } refus)
            {
TexteChoix.Text = TrF($"1 sur 2. {refus}");
                return;
            }
            _candidat = f.Interface;
            TexteChoix.Text = Tr("2 sur 2. Bien reçu. Appuyez maintenant sur une touche du clavier que vous gardez pour écrire.");
            return;
        }
        if (PiloteClavier.MemeAppareil(f.Interface, _candidat))
        {
            TexteChoix.Text = Tr("2 sur 2. C'est encore le même clavier. Appuyez sur une touche de l'autre, celui que vous gardez pour écrire.");
            return;
        }
        _atelier.ChoisirClavier(_candidat, f.Interface);
        FinirChoix();
        RemplirLettres();
        Afficher();
    }

    private void FinirChoix()
    {
        _ecoute?.Dispose();
        _ecoute = null;
        _candidat = null;
        BoutonChoisir.Content = Tr("Choisir en appuyant sur une touche");
        _atelier.SuspendreEssai(false);
    }

    /// <summary>Pendant le choix, Espace ou Entrée ne doivent pas actionner le bouton « Annuler ».</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e) { if (_ecoute is not null) e.Handled = true; base.OnPreviewKeyDown(e); }
    protected override void OnPreviewKeyUp(KeyEventArgs e) { if (_ecoute is not null) e.Handled = true; base.OnPreviewKeyUp(e); }

    protected override void OnClosed(EventArgs e)
    {
        if (_ecoute is not null) FinirChoix();
        base.OnClosed(e);
    }

    // ---------- Pilote ----------

    private async void Reserver(object s, RoutedEventArgs e) => await Basculer($"reserver \"{_atelier.Reglages.Clavier}\" \"{_atelier.Reglages.ClavierPrincipal}\"", true);
    private async void Rendre(object s, RoutedEventArgs e) => await Basculer($"rendre \"{_atelier.Reglages.Clavier}\"", false);

    private async Task Basculer(string arguments, bool reserver)
    {
        _enCours = true;
        Annoncer(Tr("Windows demande votre accord…"), false);
        Afficher();
        _atelier.Moteur.ToutRelacher();
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "KeyBrad.Pilote.exe"), $"{arguments} --langue={Langue.Code}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            var debut = Journal().Length;
            using var p = Process.Start(psi) ?? throw new InvalidOperationException(Tr("le programme n'a pas démarré"));
            Annoncer(reserver ? Tr("Réservation en cours…") : Tr("Le clavier est en train d'être rendu…"), false);
            await p.WaitForExitAsync();
            var r = (ResultatPilote)p.ExitCode;
            if (r == ResultatPilote.Fait && reserver)
                for (var i = 0; i < 25 && !_atelier.ClavierLu; i++) await Task.Delay(200);
            Annoncer(r switch
            {
                ResultatPilote.Fait when !reserver => Tr("Le clavier est rendu : il écrit de nouveau normalement."),
                ResultatPilote.Fait when PiloteClavier.AnnexesActives(_atelier.Reglages.Clavier).Count > 0 => Tr("Le clavier est réservé, mais Windows a gardé ses claviers annexes : au-delà de six touches tenues, les suivantes s'y écriront."),
                ResultatPilote.Fait when _atelier.ClavierLu => Tr("Le clavier est réservé et PlagniDeck le lit."),
                ResultatPilote.Fait => Tr("Le clavier est réservé, mais PlagniDeck ne le lit pas encore. Débranchez-le puis rebranchez-le sur la même prise."),
                ResultatPilote.EchecEtRetabli => Tr("La réservation a échoué et le clavier a été remis comme avant."),
                ResultatPilote.RedemarrageNecessaire => Tr("Windows demande un redémarrage pour terminer."),
                ResultatPilote.PiloteIntrouvable => Tr("Le pilote WinUSB de Windows est introuvable. Rien n'a été changé."),
                ResultatPilote.Refuse when Raison(Journal()[Math.Min(debut, Journal().Length)..]) is { } raison => TrF($"PlagniDeck a refusé : {raison} Rien n'a été changé."),
                ResultatPilote.Refuse => Tr("PlagniDeck a refusé : ce clavier ne convient pas, il est débranché, ou celui que vous gardez pour écrire n'est plus là. Rien n'a été changé."),
                _ => TrF($"L'opération a échoué. Détail dans {Path.Combine(Stockage.DossierParDefaut, "pilote.log")}"),
            }, r is not ResultatPilote.Fait);
        }
        catch (Win32Exception x) when (x.NativeErrorCode == 1223) { Annoncer(Tr("Vous avez refusé la demande de Windows. Rien n'a été changé."), false); }
        catch (Exception x) { Annoncer(Tr("Impossible de lancer l'opération : ") + x.Message, true); }
        _enCours = false;
        Afficher();
        // Après la réservation seulement : avant, la touche Windows ou Alt + F4 agiraient pour de vrai.
        if (reserver && _atelier.Voyant is Voyant.Reserve or Voyant.Alerte) VerifierSiBesoin();
    }

    private static string Journal()
    {
        try { return File.ReadAllText(Path.Combine(Stockage.DossierParDefaut, "pilote.log")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>Raison écrite par KeyBrad.Pilote, qui ne peut rendre qu'un code ; rien si un autre compte a donné les droits.</summary>
    internal static string? Raison(string lignes) => lignes.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Contains("  " + Tr("Refusé : "))) is { } l
        && l[(l.IndexOf(Tr("Refusé : ")) + Tr("Refusé : ").Length)..] is { Length: > 0 } r ? char.ToLowerInvariant(r[0]) + r[1..] : null;

    private void Annoncer(string texte, bool erreur)
    {
        Resultat.Text = texte;
        Resultat.Foreground = (Brush)FindResource(erreur ? "Rouge" : "Texte");
        Resultat.Visibility = Visibility.Visible;
    }

    private void OuvrirDossier(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Path.Combine(AppContext.BaseDirectory, "Rendre le clavier a Windows.cmd")}\""))?.Dispose();

    // ---------- Réglages ----------

    private void BasculerEssai(object s, RoutedEventArgs e)
    {
        _atelier.Reglages.ModeEssai = CaseEssai.IsChecked == true;
        _atelier.Planifier();
        Afficher();
        VerifierSiBesoin();
    }

    private void BasculerDevant(object s, RoutedEventArgs e)
    {
        _atelier.Reglages.AgirDevant = CaseDevant.IsChecked == true;
        _atelier.Planifier();
    }

    private void AfficherDemarrage(string? echec = null)
    {
        EtatDemarrage etat;
        try { etat = _atelier.Demarrage.Lire(); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or SecurityException) { etat = EtatDemarrage.Non; echec ??= x.Message; }
        CaseDemarrage.IsChecked = etat == EtatDemarrage.Oui;
        TexteDemarrage.Text = echec is not null ? Tr("Windows a refusé ce réglage : ") + echec : etat switch
        {
            EtatDemarrage.CoupeParWindows => Tr("Désactivé dans Windows, par le Gestionnaire des tâches ou les Paramètres. C'est là qu'il faut le réactiver."),
            EtatDemarrage.AutreCopie => Tr("Windows lance une autre copie de PlagniDeck, dans un autre dossier. Cochez pour lancer celle-ci à la place."),
            _ => Tr("Sans fenêtre : seulement l'icône près de l'horloge, avec le dernier profil utilisé."),
        };
        BoutonDemarrage.Visibility = etat == EtatDemarrage.CoupeParWindows ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BasculerDemarrage(object s, RoutedEventArgs e)
    {
        string? echec = null;
        try { _atelier.Demarrage.Regler(CaseDemarrage.IsChecked == true); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or SecurityException) { echec = x.Message; }
        AfficherDemarrage(echec); // relu dans Windows, pas supposé
    }

    private void OuvrirDemarrageWindows(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();

    private void BasculerAdmin(object s, RoutedEventArgs e)
    {
        _atelier.Reglages.Administrateur = CaseAdmin.IsChecked == true;
        _atelier.Planifier();
        Afficher();
    }


    private void BasculerMaj(object s, RoutedEventArgs e)
    {
        _atelier.Reglages.MisesAJour = CaseMaj.IsChecked == true;
        _atelier.Planifier();
    }

    private async void ChercherMaj(object s, RoutedEventArgs e) { if (_atelier.Maj is { } m) await m.Chercher(); }

    private async void InstallerMaj(object s, RoutedEventArgs e) { if (_atelier.Maj is { } m) await m.Installer(); }

    private void Relancer(object s, RoutedEventArgs e)
    {
        _atelier.EnregistrerMaintenant();
        if (Programme.RelancerEleve(_atelier.Dossier)) Application.Current.Shutdown();
        else MessageBox.Show(this, Tr("Vous avez refusé la demande de Windows. PlagniDeck continue avec des droits ordinaires."), "PlagniDeck");
    }

    private void ChangerPlan(object s, RoutedEventArgs e)
    {
        if (!_pret || ListePlans.SelectedValue is not string v) return;
        _atelier.ChoisirPlan(v);
        Afficher();
    }

    private void ChangerLegendes(object s, RoutedEventArgs e)
    {
        if (!_pret || ListeLegendes.SelectedValue is not string v) return;
        _atelier.Reglages.Legendes = v;
        _atelier.ActualiserLegendes();
        _atelier.Planifier();
    }

    private void ChangerLangue(object s, RoutedEventArgs e)
    {
        if (!_pret || ListeLangues.SelectedValue is not string v) return;
        _atelier.Reglages.Langue = v;
        _atelier.Planifier();
        // Les textes sont lus une fois, au démarrage.
        BlocLangue.Visibility = Langue.Pour(v) == Langue.Code ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RelancerLangue(object s, RoutedEventArgs e)
    {
        _atelier.EnregistrerMaintenant();
        Programme.Relancer(_atelier.Dossier);
        Application.Current.Shutdown();
    }

    private void ChangerSortie(object s, RoutedEventArgs e)
    {
        if (!_pret || ListeSorties.SelectedItem is not string v) return;
        _atelier.Reglages.SortieAudio = _atelier.Mixeur.Sortie = v == SortieWindows ? "" : v;
        _atelier.Planifier();
    }
}
