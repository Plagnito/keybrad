using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Un programme qui a une fenêtre : son nom lisible et celui de son fichier, sans « .exe ».</summary>
public sealed record ProgrammeOuvert(string Nom, string Programme) { public override string ToString() => Nom; }

/// <summary>Lie un profil à un jeu, choisi parmi les programmes ouverts ou par son fichier.</summary>
public partial class FenetreJeu : Window
{
    private readonly Atelier _atelier;
    private readonly Profil _profil;

    public static void Ouvrir(Window parent, Atelier atelier)
    {
        new FenetreJeu(atelier, atelier.ProfilActif) { Owner = parent }.ShowDialog();
        atelier.Devant = parent.IsActive;
    }

    /// <param name="ouverts">Pour les images ; sinon, lus dans Windows.</param>
    internal FenetreJeu(Atelier atelier, Profil profil, IReadOnlyList<ProgrammeOuvert>? ouverts = null)
    {
        (_atelier, _profil) = (atelier, profil);
        InitializeComponent();
        Fenetres.Assombrir(this);
        Activated += (_, _) => atelier.Devant = true;
        Deactivated += (_, _) => atelier.Devant = false;
        Titre.Text = TrF($"Activer « {profil.Nom} » avec un jeu");
        var lie = profil.Programmes.Count > 0;
        Deja.Text = lie ? TrF($"Lié pour l'instant à {Nommer(profil)}. En choisir un autre le remplace.") : "";
        Deja.Visibility = BoutonDelier.Visibility = lie ? Visibility.Visible : Visibility.Collapsed;
        Remplir(ouverts ?? ProgrammesOuverts());
    }

    internal static string Nommer(Profil p) => (p.Jeu == "" ? "" : p.Jeu + " ") + (p.Jeu == "" ? "" : "(") + string.Join(", ", p.Programmes.Select(x => x + ".exe")) + (p.Jeu == "" ? "" : ")");

    private void Remplir(IReadOnlyList<ProgrammeOuvert> l)
    {
        Liste.ItemsSource = l;
        Vide.Visibility = l.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Rafraichir(this, new());
    }

    private void Actualiser(object s, RoutedEventArgs e) => Remplir(ProgrammesOuverts());
    private void Rafraichir(object s, RoutedEventArgs e) { if (BoutonLier is not null) BoutonLier.IsEnabled = Liste.SelectedItem is not null; }
    private void Choisir(object s, SelectionChangedEventArgs e)
    {
        if (Liste.SelectedItem is ProgrammeOuvert p) ChampJeu.Text = Presets.Couper(p.Nom, 60);
        Rafraichir(s, e);
    }

    private void Parcourir(object s, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = Tr("Choisir le programme du jeu"), Filter = Tr("Programme|*.exe") };
        if (d.ShowDialog(this) != true) return;
        var p = new ProgrammeOuvert(NomLisible(d.FileName) ?? Path.GetFileNameWithoutExtension(d.FileName), Path.GetFileNameWithoutExtension(d.FileName));
        Remplir([p, .. Liste.Items.Cast<ProgrammeOuvert>().Where(x => !x.Programme.Equals(p.Programme, StringComparison.OrdinalIgnoreCase))]);
        Liste.SelectedItem = p;
    }

    private void Lier(object s, RoutedEventArgs e)
    {
        if (Liste.SelectedItem is not ProgrammeOuvert p) return;
        var autre = _atelier.Lier(_profil, [p.Programme], ChampJeu.Text);
        _atelier.Dire("", TrF($"« {_profil.Nom} » s'activera avec {(_profil.Jeu == "" ? p.Programme : _profil.Jeu)}") + (autre is null ? "." : TrF($", à la place de « {autre} ».")), false);
        DialogResult = true;
    }

    private void Delier(object s, RoutedEventArgs e)
    {
        _atelier.Lier(_profil, [], "");
        _atelier.Dire("", TrF($"« {_profil.Nom} » ne s'activera plus tout seul."), false);
        DialogResult = true;
    }

    // ---------- Programmes ouverts ----------

    /// <summary>Fenêtres de Windows lui-même : jamais un jeu.</summary>
    private static readonly HashSet<string> Ecartes = new(StringComparer.OrdinalIgnoreCase) { "explorer", "ApplicationFrameHost", "TextInputHost", "ShellExperienceHost", "SearchHost", "StartMenuExperienceHost", "SystemSettings", "LockApp" };

    internal static List<ProgrammeOuvert> ProgrammesOuverts()
    {
        var pids = new HashSet<uint>();
        EnumWindows((h, _) =>
        {
            // Visible, avec un titre, sans propriétaire, et pas masquée par Windows.
            if (IsWindowVisible(h) && GetWindowTextLength(h) > 0 && GetWindow(h, 4) == 0 && (DwmGetWindowAttribute(h, 14, out var masquee, 4) != 0 || masquee == 0))
            { GetWindowThreadProcessId(h, out var pid); pids.Add(pid); }
            return true;
        }, 0);
        pids.Remove((uint)Environment.ProcessId);
        var l = new Dictionary<string, ProgrammeOuvert>(StringComparer.OrdinalIgnoreCase);
        foreach (var pid in pids)
            try
            {
                using var p = Process.GetProcessById((int)pid);
                if (!Ecartes.Contains(p.ProcessName)) l.TryAdd(p.ProcessName, new(NomLisible(Chemin(pid)) ?? p.ProcessName, p.ProcessName));
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { /* fermé entre-temps */ }
        return [.. l.Values.OrderBy(p => p.Nom, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Nom que le programme donne de lui-même dans ses propriétés.</summary>
    private static string? NomLisible(string? chemin)
    {
        if (chemin is null) return null;
        try { var i = FileVersionInfo.GetVersionInfo(chemin); return new[] { i.FileDescription, i.ProductName }.Select(t => t?.Trim()).FirstOrDefault(t => t is { Length: > 1 }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception) { return null; }
    }

    private static string? Chemin(uint pid)
    {
        var h = OpenProcess(0x1000, false, pid); // le strict nécessaire : lire le chemin, même d'un programme en administrateur
        if (h == 0) return null;
        try { var t = new char[1024]; var n = t.Length; return QueryFullProcessImageName(h, 0, t, ref n) ? new string(t, 0, n) : null; }
        finally { CloseHandle(h); }
    }

    private delegate bool Visite(nint h, nint l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visite f, nint l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(nint h);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint h, uint quoi);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h, int a, out int v, int n);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint droits, bool herite, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint h, int forme, [Out] char[] nom, ref int taille);
}
