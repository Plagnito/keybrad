using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Ce que fait l'écran de la soundboard.</summary>
public partial class MainWindow
{
    private static readonly string[] ExtensionsAudio = [".mp3", ".wav", ".m4a", ".aac", ".flac", ".wma", ".ogg", ".opus"];
    private bool _installe;

    private static SonPlanche? SonDe(object s) => (s as FrameworkElement)?.DataContext as SonPlanche;

    private void AjouterSons(object s, RoutedEventArgs e)
    {
        DemanderSons(this, _atelier);
    }

    /// <summary>Rend le nombre de sons ajoutés.</summary>
    internal static int DemanderSons(Window parent, Atelier atelier)
    {
        var d = new OpenFileDialog { Title = Tr("Ajouter des sons"), Multiselect = true, Filter = Tr("Sons|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.wma;*.ogg;*.opus|Tous les fichiers|*.*") };
        return d.ShowDialog(parent) == true ? atelier.AjouterSons(d.FileNames.Select(f => (f, ""))) : 0;
    }

    // ---------- Du profil à la soundboard, et retour ----------

    /// <summary>Cliquer un profil montre son clavier, même si c'est déjà celui en service.</summary>
    private void CliquerProfil(object s, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject o && ItemsControl.ContainerFromElement((ItemsControl)s, o) is not null) _atelier.ModePlanche = false;
    }

    private void ToucheProfil(object s, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Enter or Key.Space) _atelier.ModePlanche = false;
    }

    private void ChangerSonDeTouche(object s, RoutedEventArgs e)
    {
        var x = Donnee<EtapeExtension>(s);
        var a = _atelier.Edition;
        var avant = x.Valeur;
        if (FenetreSons.Demander(this, _atelier, avant, commandes: false) is not { } c) return;
        x.Valeur = c.Valeur;
        if (a is not null && (a.Nom == "" || ReglagePlanche.MemeNom(a.Nom, avant))) a.Nom = c.Valeur; // visible sur la touche
    }

    private static string[] Audio(DragEventArgs e) => e.Data.GetData(DataFormats.FileDrop) is string[] f
        ? [.. f.Where(x => File.Exists(x) && ExtensionsAudio.Contains(Path.GetExtension(x).ToLowerInvariant()))] : [];

    private void SurvolerSons(object s, DragEventArgs e)
    {
        e.Effects = Audio(e).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DeposerSons(object s, DragEventArgs e)
    {
        if (Audio(e) is { Length: > 0 } f) _atelier.AjouterSons(f.Select(x => (x, "")));
        e.Handled = true;
    }

    private void ImporterVoicemod(object s, RoutedEventArgs e) => FenetreVoicemod.Ouvrir(this, _atelier);

    private void ArreterSons(object s, RoutedEventArgs e) => _atelier.ArreterSons();

    // ---------- Ranger les sons ----------

    private void CliquerEtoile(object s, RoutedEventArgs e) { if (SonDe(s) is { } son) _atelier.BasculerFavori(son); }

    private void MenuRanger(object s, RoutedEventArgs e)
    {
        if (s is not MenuItem m || SonDe(s) is not { } son || e.OriginalSource != s) return;
        m.Items.Clear();
        void Entree(string titre, bool coche, Action faire)
        {
            var i = new MenuItem { Header = titre.Replace("_", "__"), IsChecked = coche };
            i.Click += (_, _) => faire();
            m.Items.Add(i);
        }
        foreach (var c in _atelier.Planche.Categories()) Entree(c, ReglagePlanche.MemeNom(c, son.Categorie), () => _atelier.RangerSon(son, c));
        if (m.Items.Count > 0) m.Items.Add(new Separator());
        Entree(Tr("Nouvelle catégorie…"), false, () => { if (FenetreNom.Demander(this, Tr("Nouvelle catégorie"), "") is { } n) _atelier.RangerSon(son, n); });
        if (son.Categorie != "") Entree(Tr("Retirer de sa catégorie"), false, () => _atelier.RangerSon(son, ""));
    }

    private void MenuMode(object s, RoutedEventArgs e)
    {
        if (s is not MenuItem m || SonDe(s) is not { } son || e.OriginalSource != s) return;
        m.Items.Clear();
        foreach (var (mode, titre) in new[] { (ModeSon.Recommencer, Tr("Reprendre du début")), (ModeSon.MarcheArret, Tr("Arrêter le son")), (ModeSon.Superposer, Tr("Superposer")) })
        {
            var i = new MenuItem { Header = titre, IsChecked = son.Mode == mode };
            i.Click += (_, _) => { son.Mode = mode; _atelier.Planifier(); };
            m.Items.Add(i);
        }
    }

    private void MenuCategorie(object s, ContextMenuEventArgs e)
    {
        if (s is not FrameworkElement { DataContext: FiltreSons { EstCategorie: true } f, ContextMenu: { } m }) { e.Handled = true; return; }
        m.Items.Clear();
        var nom = new MenuItem { Header = Tr("Renommer…") };
        nom.Click += (_, _) => { if (FenetreNom.Demander(this, Tr("Renommer la catégorie"), f.Nom) is { } n) _atelier.RenommerCategorie(f.Nom, n); };
        var suppr = new MenuItem { Header = Tr("Supprimer la catégorie, garder ses sons") };
        suppr.Click += (_, _) => _atelier.RenommerCategorie(f.Nom, "");
        m.Items.Add(nom);
        m.Items.Add(suppr);
    }

    // Glisser une tuile sur une catégorie : plus rapide que le menu quand il y en a des dizaines.
    private const string FormatSon = "KeyBrad.Son";
    private (SonPlanche Son, Point Depart)? _saisi;

    private void SaisirTuile(object s, MouseButtonEventArgs e) => _saisi = SonDe(s) is { } son ? (son, e.GetPosition(this)) : null;

    private void GlisserTuile(object s, MouseEventArgs e)
    {
        if (_saisi is not { } x || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(this) - x.Depart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _saisi = null; // relâché ailleurs, il ne doit pas jouer
        DragDrop.DoDragDrop((DependencyObject)s, new DataObject(FormatSon, x.Son.Id), DragDropEffects.Move);
    }

    private SonPlanche? SonGlisse(DragEventArgs e) => e.Data.GetData(FormatSon) is string id ? _atelier.Planche.Sons.FirstOrDefault(x => x.Id == id) : null;

    private void SurvolerCategorie(object s, DragEventArgs e)
    {
        if (SonGlisse(e) is null) return; // des fichiers : la soundboard s'en charge
        e.Effects = s is FrameworkElement { DataContext: FiltreSons { Genre: not GenreFiltre.Tous } } ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void DeposerDansCategorie(object s, DragEventArgs e)
    {
        if (SonGlisse(e) is not { } son || s is not FrameworkElement { DataContext: FiltreSons f }) return;
        e.Handled = true;
        if (f.EstCategorie) _atelier.RangerSon(son, f.Nom);
        else if (f.EstFavoris && !son.Favori) _atelier.BasculerFavori(son);
    }

    private void JouerTuile(object s, MouseButtonEventArgs e)
    {
        if (_saisi is null) return; // elle vient d'être glissée
        _saisi = null;
        if (SonDe(s) is { } son) _atelier.JouerSon(son);
    }

    private void ToucheDuSon(object s, RoutedEventArgs e) { if (SonDe(s) is { } son) DemanderProfil(son, s as Button); }

    /// <summary>Un seul profil : on passe au choix de la touche. Plusieurs : on demande d'abord lequel.</summary>
    internal ContextMenu? DemanderProfil(SonPlanche son, UIElement? depuis)
    {
        if (_atelier.Profils.Count == 1) { _atelier.ChoisirToucheDe(son, _atelier.ProfilActif); return null; }
        var m = new ContextMenu { Placement = depuis is null ? System.Windows.Controls.Primitives.PlacementMode.MousePoint : System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = depuis ?? this, MaxHeight = 520 };
        m.Items.Add(new MenuItem { Header = Tr("Dans quel profil ?"), IsEnabled = false });
        foreach (var p in _atelier.Profils.OrderBy(p => p != _atelier.ProfilActif))
        {
            var i = new MenuItem { Header = p.Nom.Replace("_", "__"), InputGestureText = p == _atelier.ProfilActif ? Tr("en service") : "" };
            i.Click += (_, _) => _atelier.ChoisirToucheDe(son, p);
            m.Items.Add(i);
        }
        // Ouvert depuis un autre menu, il attend que celui-ci soit refermé.
        Dispatcher.BeginInvoke(() => m.IsOpen = true, System.Windows.Threading.DispatcherPriority.Input);
        return m;
    }

    private void AbandonnerPose(object s, RoutedEventArgs e) => _atelier.AbandonnerPose();

    private void GarderSons(object s, RoutedEventArgs e) => _atelier.Planifier(); // le volume se règle dans ce menu

    private void RetirerToucheDuSon(object s, RoutedEventArgs e) { if (SonDe(s) is { } son) _atelier.RetirerTouches(son); }

    private void RenommerSon(object s, RoutedEventArgs e)
    {
        if (SonDe(s) is { } son && FenetreNom.Demander(this, Tr("Renommer le son"), son.Nom) is { } nom) _atelier.RenommerSon(son, nom);
    }

    private void SupprimerSon(object s, RoutedEventArgs e)
    {
        if (SonDe(s) is not { } son) return;
        var n = _atelier.TouchesDe(son);
        if (MessageBox.Show(this, TrF($"Supprimer « {son.Nom} » de la soundboard ?") + (n == 0 ? "" : TrF($"\n\nTouches de vos profils qui ne le joueront plus : {n}.")), "PlagniDeck", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
            _atelier.SupprimerSon(son);
    }

    private void OuvrirSiteCable(object s, RoutedEventArgs e) => Atelier.OuvrirPage(VbCable.Site);

    /// <summary>Télécharge VB-CABLE depuis son site, vérifie qu'il vient bien de VB-Audio, puis lance son installeur.</summary>
    private async void InstallerCable(object s, RoutedEventArgs e)
    {
        if (_installe) return;
        if (MessageBox.Show(this, Tr("PlagniDeck va télécharger VB-CABLE depuis vb-audio.com, vérifier qu'il est bien signé par VB-Audio, puis ouvrir son installation. Windows vous demandera l'autorisation, puis cliquez sur « Install Driver ».\n\nVB-CABLE est un logiciel gratuit de VB-Audio, qui vit de dons. Continuer ?"),
            "PlagniDeck", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        _installe = true;
        try
        {
            _atelier.Dire("", Tr("Téléchargement de VB-CABLE…"), false);
            var exe = await VbCable.Preparer(Path.Combine(Path.GetTempPath(), "KeyBrad"), SuiviMaj.Courante.ToString());
            _atelier.Dire("", Tr("Installation de VB-CABLE : suivez sa fenêtre."), false);
            using var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(exe)! });
            if (p is not null) await p.WaitForExitAsync();
            _atelier.AccorderPlanche();
            _atelier.Dire("", _atelier.CableAbsent
                ? Tr("VB-CABLE n'apparaît pas encore. S'il vient d'être installé, redémarrez l'ordinateur, puis rouvrez la soundboard.")
                : Tr("VB-CABLE est prêt. Dans Discord ou votre jeu, choisissez le micro « CABLE Output »."), _atelier.CableAbsent);
        }
        catch (Win32Exception w) when (w.NativeErrorCode == 1223) { _atelier.Dire("", Tr("Vous avez refusé la demande de Windows : VB-CABLE n'est pas installé."), true); }
        catch (Exception x) when (x is System.Net.Http.HttpRequestException or IOException or InvalidOperationException or InvalidDataException or TaskCanceledException or Win32Exception or UnauthorizedAccessException)
        {
            _atelier.Dire("", Tr("VB-CABLE n'a pas pu être installé : ") + x.Message, true);
        }
        finally { _installe = false; }
    }
}
