using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Threading;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>
/// Mises à jour : cherche et télécharge seul. Installer demande l'accord de Windows, sauf si KeyBrad tourne
/// déjà en administrateur ; il attend alors que personne ne s'en serve.
/// </summary>
public sealed class SuiviMaj : Observable, IDisposable
{
    private static readonly TimeSpan Intervalle = TimeSpan.FromHours(6);
    private static readonly TimeSpan Calme = TimeSpan.FromMinutes(10);

    public static Version Courante { get; } = MiseAJour.NumeroDe(typeof(SuiviMaj).Assembly.GetName().Version?.ToString()) ?? new Version(0, 0, 0);
    /// <summary>Seule la copie posée par l'installeur peut être remplacée par lui.</summary>
    public static bool Installee { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(20) };
    private readonly CancellationTokenSource _arret = new();
    private readonly DispatcherTimer _minuteur;
    private readonly MiseAJour _maj;
    private readonly Func<bool> _autorise;
    private readonly Func<TimeSpan?> _repos;
    private readonly string _temoin;
    private readonly bool _essai;
    private DateTime _prochaine = DateTime.MinValue;
    private bool _occupe;
    private string? _fichier;
    private Version? _prete;

    /// <summary>Version téléchargée et vérifiée, prête à installer ; vide sinon.</summary>
    public string Prete => _prete?.ToString() ?? "";
    public string Etat { get; private set; } = Installee ? Tr("Pas encore cherché.") : Tr("Cette copie n'a pas été posée par l'installeur : elle ne se met pas à jour seule.");
    public event Action<Version>? NouvellePrete;

    /// <param name="repos">Temps écoulé depuis le dernier appui ; null si la fenêtre est ouverte.</param>
    /// <param name="adresse">Développement : autre serveur, et installation immédiate. La signature reste exigée.</param>
    public SuiviMaj(string dossier, Func<bool> autorise, Func<TimeSpan?> repos, Uri? adresse)
    {
        (_autorise, _repos, _essai) = (autorise, repos, adresse is not null);
        var place = dossier.Equals(Stockage.DossierParDefaut, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyBrad", "maj") : Path.Combine(dossier, "maj");
        _temoin = Path.Combine(place, "essai.txt");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("KeyBrad/" + Courante);
        _maj = new MiseAJour(_http, adresse ?? MiseAJour.Adresse, place, Courante);
        _minuteur = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_essai ? 2 : 60) };
        _minuteur.Tick += async (_, _) => await Passer();
        if (!Installee) return;
        _maj.Nettoyer();
        _minuteur.Start();
    }

    private async Task Passer()
    {
        if (!_autorise() || _occupe) return;
        if (_prete is null && DateTime.UtcNow >= _prochaine) await Chercher();
        if (_prete is null || _occupe) return;
        if (_essai || Environment.IsPrivilegedProcess && _repos() is { } r && r >= Calme && !DejaTentee()) await Installer();
    }

    /// <summary>Une installation qui a échoué n'est pas retentée seule : sinon KeyBrad redémarrerait sans fin.</summary>
    private bool DejaTentee()
    {
        try { return File.Exists(_temoin) && File.ReadAllText(_temoin) == Prete; }
        catch (IOException) { return true; }
    }

    public async Task Chercher()
    {
        if (!Installee || _occupe) return;
        _occupe = true;
        _prochaine = DateTime.UtcNow + Intervalle;
        Dire(Tr("Recherche d'une mise à jour…"));
        try
        {
            if (await _maj.Chercher(_arret.Token) is not { } a) { Dire(TrF($"PlagniDeck est à jour (vérifié à {DateTime.Now:HH:mm}).")); return; }
            Dire(TrF($"Téléchargement de la version {a.Version}…"));
            _fichier = await _maj.Telecharger(a, _arret.Token);
            var nouvelle = _prete != a.Version;
            _prete = a.Version;
            Dire(TrF($"La version {a.Version} est prête."));
            Signaler(nameof(Prete));
            if (nouvelle) NouvellePrete?.Invoke(a.Version);
        }
        catch (OperationCanceledException) when (_arret.IsCancellationRequested) { }
        catch (MiseAJourRefusee e) { Dire(Tr("Mise à jour refusée. ") + e.Message); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            Dire(Tr("Recherche impossible pour l'instant. Nouvel essai plus tard."));
        }
        finally { _occupe = false; }
    }

    /// <summary>L'installeur ferme KeyBrad, le remplace et le rouvre. Si l'on est encore là après lui, il n'a rien fait.</summary>
    public async Task Installer()
    {
        if (_fichier is null || _prete is not { } v || _occupe) return;
        _occupe = true;
        try
        {
            using var garde = await Task.Run(() => _maj.Ouvrir(_fichier, v));
            File.WriteAllText(_temoin, v.ToString());
            Dire(TrF($"Installation de la version {v}…"));
            using var p = Process.Start(new ProcessStartInfo(_fichier, "/SILENT /SUPPRESSMSGBOXES /NORESTART /MAJ=1") { UseShellExecute = true });
            if (p is not null) await p.WaitForExitAsync(_arret.Token);
            Dire(TrF($"La version {v} n'a pas été installée. PlagniDeck continue avec la {Courante}."));
        }
        catch (OperationCanceledException) { }
        catch (Win32Exception) { Dire(TrF($"La version {v} n'a pas été installée. PlagniDeck continue avec la {Courante}.")); }
        catch (Exception e) when (e is MiseAJourRefusee or IOException or UnauthorizedAccessException)
        {
            (_fichier, _prete, _prochaine) = (null, null, DateTime.UtcNow + Intervalle);
            Signaler(nameof(Prete));
            Dire(Tr("Mise à jour refusée. ") + e.Message);
        }
        finally { _occupe = false; }
    }

    private void Dire(string texte) { Etat = texte; Signaler(nameof(Etat)); }

    /// <summary>Pour les captures : l'état « prête », sans réseau.</summary>
    internal void Montrer(Version v) { _prete = v; Dire(TrF($"La version {v} est prête.")); Signaler(nameof(Prete)); }

    public void Dispose()
    {
        _minuteur.Stop();
        _arret.Cancel();
        _http.Dispose();
    }
}
