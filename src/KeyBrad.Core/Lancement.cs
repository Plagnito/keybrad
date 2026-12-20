using System.ComponentModel;
using System.Diagnostics;

namespace KeyBrad.Core;

public interface ILanceur
{
    void Ouvrir(string cible, string arguments);
    /// <param name="siEchec">Appelé plus tard si la commande se termine en erreur.</param>
    void Commander(string ligne, bool montrer, Action<string> siEchec);
}

/// <summary>
/// Ouvre programmes, fichiers et sites. Si KeyBrad tourne en administrateur, ce qu'il lance ne doit
/// PAS en hériter : on passe alors par le Bureau de Windows, qui a les droits ordinaires.
/// </summary>
public sealed class LanceurWindows : ILanceur
{
    /// <summary>Réglable pour les essais ; sinon, vrai seulement si KeyBrad a les droits administrateur.</summary>
    public bool ParLeBureau { get; init; } = Environment.IsPrivilegedProcess;

    private static string Accueil => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public void Ouvrir(string cible, string arguments)
    {
        var c = Ouverture.Normaliser(cible);
        var dossier = File.Exists(c) ? Path.GetDirectoryName(c)! : Accueil;
        if (ParLeBureau) { DemanderAuBureau(c, arguments, dossier, 1); return; }
        Process.Start(new ProcessStartInfo(c) { UseShellExecute = true, Arguments = arguments, WorkingDirectory = dossier })?.Dispose();
    }

    public void Commander(string ligne, bool montrer, Action<string> siEchec)
    {
        // /k garde la fenêtre ouverte pour lire le résultat ; /s laisse les guillemets de la commande tranquilles.
        var args = $"/d /s {(montrer ? "/k" : "/c")} \"{ligne}\"";
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        if (ParLeBureau) { DemanderAuBureau(cmd, args, Accueil, montrer ? 1 : 0); return; }
        var p = Process.Start(new ProcessStartInfo(cmd, args) { UseShellExecute = montrer, CreateNoWindow = !montrer, WorkingDirectory = Accueil });
        if (p is null || montrer) { p?.Dispose(); return; }
        _ = p.WaitForExitAsync().ContinueWith(_ =>
        {
            if (p.ExitCode != 0) siEchec(TrF($"la commande s'est terminée en erreur (code {p.ExitCode})"));
            p.Dispose();
        }, TaskScheduler.Default);
    }

    /// <summary>Un à la fois : .NET mémorise les objets du Bureau dans une table qui échoue quand deux fils la remplissent ensemble.</summary>
    private static readonly Lock UnAlaFois = new();

    /// <summary>Le Bureau (explorer.exe) exécute la demande lui-même, avec ses propres droits.</summary>
    private static void DemanderAuBureau(string fichier, string arguments, string dossier, int fenetre)
    {
        Exception? erreur = null;
        var fil = new Thread(() =>
        {
            if (!UnAlaFois.TryEnter(TimeSpan.FromSeconds(10))) { erreur = new InvalidOperationException(Tr("le Bureau de Windows est occupé")); return; }
            try
            {
                dynamic fenetres = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true)!)!;
                object lieu = 0, racine = 0;
                var h = 0;
                dynamic? bureau = fenetres.FindWindowSW(ref lieu, ref racine, 8, ref h, 1);
                if (bureau is null) throw new InvalidOperationException(Tr("le Bureau de Windows ne répond pas"));
                bureau.Document.Application.ShellExecute(fichier, arguments, dossier, "open", fenetre);
            }
            catch (Exception e) { erreur = e; }
            finally { UnAlaFois.Exit(); }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        // Jamais de repli sur un lancement direct : il donnerait les droits administrateur en silence.
        if (erreur is not null) throw new Win32Exception(Tr("non lancé, pour ne pas lui donner les droits administrateur : ") + erreur.Message);
    }
}
