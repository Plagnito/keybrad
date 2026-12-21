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
        var d = new OpenFileDialog { Title = Tr("Ajouter des sons"), Multiselect = true, Filter = Tr("Sons|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.wma;*.ogg;*.opus|Tous les fichiers|*.*") };
        if (d.ShowDialog(this) == true) _atelier.AjouterSons(d.FileNames.Select(f => (f, "")));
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

    private void ToucheDuSon(object s, RoutedEventArgs e) { if (SonDe(s) is { } son) _atelier.ToucheAttendue = son; }

    private void RetirerToucheDuSon(object s, RoutedEventArgs e) { if (SonDe(s) is { } son) _atelier.RetirerTouche(son); }

    private void RenommerSon(object s, RoutedEventArgs e)
    {
        if (SonDe(s) is { } son && FenetreNom.Demander(this, Tr("Renommer le son"), son.Nom) is { } nom) _atelier.RenommerSon(son, nom);
    }

    private void SupprimerSon(object s, RoutedEventArgs e)
    {
        if (SonDe(s) is { } son && MessageBox.Show(this, TrF($"Supprimer « {son.Nom} » de la soundboard ?"), "KeyBrad", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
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
