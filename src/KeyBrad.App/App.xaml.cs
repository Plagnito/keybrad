using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KeyBrad.Core;
using Forms = System.Windows.Forms;

namespace KeyBrad.App;

/// <summary>
/// Le moteur vit aussi longtemps que l'application ; la fenêtre n'en est qu'une vue, détruite à la
/// fermeture et recréée à la demande depuis l'icône près de l'horloge.
/// </summary>
public partial class App : Application
{
    public string DossierDonnees { get; init; } = "";
    /// <summary>Outil de développement : dessine l'interface dans des images, hors écran, puis quitte.</summary>
    public string? DossierCaptures { get; init; }
    public bool Reduit { get; init; }
    public string? Avis { get; init; }
    public bool AvisErreur { get; init; }
    /// <summary>Levé par un second lancement : on rouvre la fenêtre au lieu de démarrer deux fois.</summary>
    public EventWaitHandle? Appel { get; init; }
    /// <summary>Levé par « --quitter », que l'installeur emploie avant de remplacer ou d'effacer des fichiers.</summary>
    public EventWaitHandle? Quitter { get; init; }

    /// <summary>Développement : autre adresse où chercher les mises à jour.</summary>
    public Uri? AdresseMaj { get; init; }
    /// <summary>Premier lancement après une mise à jour.</summary>
    public bool ApresMaj { get; init; }

    private Action? _auClic;
    private Atelier? _atelier;
    private Forms.NotifyIcon? _icone;
    private RegisteredWaitHandle? _attente, _attenteFin;
    private bool _dejaDit;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        PoserAccent();
        _atelier = new Atelier(DossierDonnees, materiel: DossierCaptures is null);
        _atelier.Maj = new SuiviMaj(DossierDonnees, () => _atelier.Reglages.MisesAJour,
            () => MainWindow is null ? TimeSpan.FromMilliseconds(Environment.TickCount64 - _atelier.DernierAppui) : null, AdresseMaj);
        DispatcherUnhandledException += Imprevu;
        if (DossierCaptures is { } d) { Captures.Faire(_atelier, d); Shutdown(); return; }
        PoserIcone(_atelier);
        // Session verrouillée ou mise en veille : les relâchements n'arriveraient plus.
        Microsoft.Win32.SystemEvents.SessionSwitch += (_, x) => { if (x.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect) _atelier.Moteur.ToutRelacher(); };
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, x) => { if (x.Mode == Microsoft.Win32.PowerModes.Suspend) _atelier.Moteur.ToutRelacher(); };
        if (Appel is not null)
            _attente = ThreadPool.RegisterWaitForSingleObject(Appel, (_, _) => Dispatcher.BeginInvoke(Repondre), null, Timeout.Infinite, false);
        if (Quitter is not null)
            _attenteFin = ThreadPool.RegisterWaitForSingleObject(Quitter, (_, _) => Dispatcher.BeginInvoke(() => Shutdown()), null, Timeout.Infinite, true);
        if (Avis is not null) _atelier.Dire("", Avis, AvisErreur);
        if (ApresMaj) Bulle(Tr("PlagniDeck a été mis à jour"), TrF($"Version {SuiviMaj.Courante}. Vos profils et vos claviers sont inchangés."), Ouvrir);
        // Avec les droits administrateur elle se pose seule : rien à demander.
        _atelier.Maj.NouvellePrete += v =>
        {
            if (!Environment.IsPrivilegedProcess) Bulle(TrF($"PlagniDeck {v} est prêt"), Tr("Cliquez ici pour l'installer. Windows demandera votre accord."), () => _ = _atelier.Maj.Installer());
        };
        if (!Reduit) Repondre();
        _ = Reprendre(_atelier);
    }

    /// <summary>KeyBrad vient d'être lancé, ou relancé, peut-être par un clic sur le site.</summary>
    private void Repondre()
    {
        if (_atelier is null) return;
        var lien = Lien.Prendre(_atelier.Dossier);
        if (lien is { Sorte: SorteLien.Claviers } && _atelier.Claviers.Any())
        {
            // La page reçoit la forme des claviers ; rien d'autre à montrer ici.
            Atelier.OuvrirPage(KeyBrad.Core.Catalogue.Page("#claviers=" + _atelier.FormesDesClaviers()));
            return;
        }
        // Un preset demandé depuis le site passe d'abord : l'assistant se mettrait devant.
        Ouvrir(assistant: lien is not { Sorte: SorteLien.Preset });
        if (lien is null || MainWindow is not MainWindow f) return;
        if (lien.Sorte == SorteLien.Claviers) { _atelier.Dire("", Tr("Choisissez d'abord votre clavier ici : le site pourra ensuite en reprendre la forme."), true); return; }
        _ = Proposer(f, _atelier, lien);
    }

    /// <summary>Télécharge ce que le lien désigne et le montre. Rien n'est ajouté sans l'accord de l'utilisateur.</summary>
    private async Task Proposer(MainWindow f, Atelier a, Lien lien)
    {
        bool Occupe()
        {
            if (!System.Windows.Interop.ComponentDispatcher.IsThreadModal && a.Verification is null) return false;
            Bulle(Tr("PlagniDeck est déjà occupé"), Tr("Terminez ce qui est ouvert dans PlagniDeck, puis cliquez de nouveau sur le site."), Ouvrir);
            return true;
        }
        if (Occupe()) return;
        using var http = KeyBrad.Core.Catalogue.Client(SuiviMaj.Courante.ToString());
        var c = new Catalogue(http);
        a.Dire("", Tr("Téléchargement depuis plagnito.com…"), false);
        try
        {
            var p = await c.PrendrePreset(lien.Id);
            if (MainWindow != f || Occupe()) return;
            a.Dire("", "", false);
            if (FenetrePreset.Proposer(f, a, p)) await c.Compter(new FichePreset { Id = lien.Id });
        }
        catch (PresetInvalide e) { a.Dire("", e.Message, true); }
    }

    private static async Task Reprendre(Atelier a)
    {
        using var http = KeyBrad.Core.Catalogue.Client(SuiviMaj.Courante.ToString());
        await a.ReprendreEuroTruck(new(http));
    }

    private void Ouvrir() => Ouvrir(assistant: true);

    /// <param name="assistant">Au premier lancement, proposer l'assistant de démarrage.</param>
    private void Ouvrir(bool assistant)
    {
        if (_atelier is null) return;
        if (MainWindow is MainWindow f)
        {
            if (f.WindowState == WindowState.Minimized) f.WindowState = WindowState.Normal;
            f.Activate();
            return;
        }
        var n = new MainWindow(_atelier);
        MainWindow = n;
        n.Closed += (_, _) =>
        {
            MainWindow = null;
            _atelier.Devant = false;
            _atelier.FinirVerification();
            if (_dejaDit || Dispatcher.HasShutdownStarted) return;
            _dejaDit = true;
            Bulle(Tr("PlagniDeck reste actif"), Tr("Vos touches continuent d'agir. Clic droit sur l'icône pour quitter."), Ouvrir);
        };
        n.Show();
        n.Activate();
        if (assistant && _atelier.AssistantAOuvrir)
            Dispatcher.BeginInvoke(() => { if (MainWindow == n && _atelier.AssistantAOuvrir) n.OuvrirAssistant(); }, DispatcherPriority.ContextIdle);
    }

    private void Bulle(string titre, string texte, Action auClic)
    {
        _auClic = auClic;
        _icone?.ShowBalloonTip(8000, titre, texte, Forms.ToolTipIcon.None);
    }

    private void PoserIcone(Atelier a)
    {
        var menu = new Forms.ContextMenuStrip();
        // Rempli à l'ouverture : les profils changent de nom et de nombre.
        menu.Opening += (_, x) =>
        {
            x.Cancel = false;
            menu.Items.Clear();
            menu.Items.Add(new Forms.ToolStripMenuItem(Tr("Ouvrir PlagniDeck"), null, (_, _) => Ouvrir()) { Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold) });
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach (var p in a.Profils)
                menu.Items.Add(new Forms.ToolStripMenuItem(Tr("Profil ") + p.Nom.Replace("&", "&&"), null, (_, _) => a.ProfilActif = p) { Checked = p == a.ProfilActif });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(new Forms.ToolStripMenuItem(Tr("Montrer l'antisèche"), null, (_, _) => { if (a.Antiseche.Visible) a.Antiseche.Cacher(); else a.Antiseche.Montrer(); }) { Checked = a.Antiseche.Visible });
            if (a.Reglages.Administrateur && !Environment.IsPrivilegedProcess)
                menu.Items.Add(Tr("Passer en administrateur…"), null, (_, _) =>
                {
                    a.EnregistrerMaintenant();
                    if (Programme.RelancerEleve(a.Dossier, reduit: MainWindow is null)) Shutdown();
                });
            if (a.Maj is { Prete: not "" } maj) menu.Items.Add(TrF($"Installer la version {maj.Prete}"), null, (_, _) => _ = maj.Installer());
            menu.Items.Add(Tr("Quitter"), null, (_, _) => Shutdown());
        };
        using var flux = GetResourceStream(new Uri("pack://application:,,,/keybrad.ico")).Stream;
        _icone = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(flux, Forms.SystemInformation.SmallIconSize),
            Text = "PlagniDeck",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icone.MouseClick += (_, x) => { if (x.Button == Forms.MouseButtons.Left) Ouvrir(); };
        _icone.BalloonTipClicked += (_, _) => _auClic?.Invoke();
        void Dire()
        {
            var t = Tr("PlagniDeck : ") + a.EtatClavier;
            _icone.Text = t.Length > 63 ? t[..63] : t;
        }
        a.PropertyChanged += (_, x) => { if (x.PropertyName == nameof(Atelier.EtatClavier)) Dire(); };
        Dire();
    }

    /// <summary>
    /// Le thème Fluent peint boutons et curseurs avec la couleur d'accent de Windows : on redéfinit
    /// chaque pinceau qui la porte, sinon la teinte changerait d'un ordinateur à l'autre.
    /// </summary>
    private void PoserAccent()
    {
        Color[] accents = [SystemColors.AccentColor, SystemColors.AccentColorLight1, SystemColors.AccentColorLight2, SystemColors.AccentColorLight3,
            SystemColors.AccentColorDark1, SystemColors.AccentColorDark2, SystemColors.AccentColorDark3];
        var lampe = ((SolidColorBrush)Resources["Lampe"]).Color;
        void Parcourir(ResourceDictionary d)
        {
            foreach (var m in d.MergedDictionaries) Parcourir(m);
            foreach (var cle in d.Keys.Cast<object>().ToList())
                if (d[cle] is SolidColorBrush b && accents.Contains(b.Color))
                    Resources[cle] = new SolidColorBrush(lampe) { Opacity = b.Opacity };
        }
        foreach (var m in Resources.MergedDictionaries) Parcourir(m);
    }

    private void Imprevu(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _atelier?.Moteur.ToutRelacher(); // avant tout le reste : aucune touche ne doit rester enfoncée
        MessageBox.Show(Tr("PlagniDeck a rencontré un problème et continue si possible.\n\n") + e.Exception.Message, "PlagniDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = _atelier is not null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _attente?.Unregister(null);
        _attenteFin?.Unregister(null);
        if (_icone is not null) { _icone.Visible = false; _icone.Dispose(); } // sinon une icône fantôme reste près de l'horloge
        _atelier?.Dispose();
        base.OnExit(e);
    }
}
