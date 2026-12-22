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

    private void JouerTuile(object s, MouseButtonEventArgs e)
    {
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
        if (MessageBox.Show(this, TrF($"Supprimer « {son.Nom} » de la soundboard ?") + (n == 0 ? "" : TrF($"\n\nTouches de vos profils qui ne le joueront plus : {n}.")), "KeyBrad", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
            _atelier.SupprimerSon(son);
    }

    private void OuvrirSiteCable(object s, RoutedEventArgs e) => Atelier.OuvrirPage(VbCable.Site);

    /// <summary>Télécharge VB-CABLE depuis son site, vérifie qu'il vient bien de VB-Audio, puis lance son installeur.</summary>
    private async void InstallerCable(object s, RoutedEventArgs e)
    {
        if (_installe) return;
        if (MessageBox.Show(this, Tr("KeyBrad va télécharger VB-CABLE depuis vb-audio.com, vérifier qu'il est bien signé par VB-Audio, puis ouvrir son installation. Windows vous demandera l'autorisation, puis cliquez sur « Install Driver ».\n\nVB-CABLE est un logiciel gratuit de VB-Audio, qui vit de dons. Continuer ?"),
            "KeyBrad", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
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
