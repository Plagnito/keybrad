using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using KeyBrad.Core;

namespace KeyBrad.App;

public static class Programme
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Le gardien n'ouvre ni fenêtre ni WPF : il attend la fin de KeyBrad, puis relâche les touches.
        if (args is ["--gardien", var pid] && int.TryParse(pid, out var n))
        {
            Gardien.Veiller(n, new SortieWindows());
            return 0;
        }
        // « --lien » vient d'un clic sur une page web : seule l'adresse qui le suit compte, quoi qu'on ait glissé derrière.
        if (args is ["--lien", ..]) args = args[..Math.Min(2, args.Length)];
        string? Valeur(string nom) => Array.IndexOf(args, nom) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        var dossier = Valeur("--donnees") is { } d ? Path.GetFullPath(d) : Stockage.DossierParDefaut;
        var captures = Valeur("--captures");
        Langue.Choisir(Valeur("--langue") ?? Langue.Enregistree(dossier));
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(Langue.Code);
        // Lancé par Windows à l'ouverture de session : ni fenêtre, ni demande de droits.
        var parWindows = args.Contains(Demarrage.Argument);
        var apresMaj = args.Contains("--apres-maj");
        var reduit = parWindows || apresMaj || args.Contains("--reduit");
        if (int.TryParse(Valeur("--apres"), out var avant)) AttendreFin(avant);

        var nomUnique = "Local\\KeyBrad." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dossier.ToLowerInvariant())))[..16];
        if (args.Contains("--quitter")) return Quitter(nomUnique);
        // Rouvert par un installeur lancé en administrateur : ses droits ne nous reviennent pas. L'Explorateur ouvre avec ceux de la session.
        if (args.Contains("--sans-droits") && Environment.IsPrivilegedProcess && !VeutAdministrateur(dossier))
        {
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{Environment.ProcessPath}\"")?.Dispose();
            return 0;
        }
        if (Lien.Lire(Valeur("--lien")) is { } lien)
            try { lien.Deposer(dossier); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* KeyBrad s'ouvre quand même */ }
        // Droits donnés à l'utilisateur lui-même : sinon un lancement ordinaire ne pourrait pas
        // parler à un KeyBrad lancé en administrateur.
        var moi = WindowsIdentity.GetCurrent().User!;
        var droitsMutex = new MutexSecurity();
        droitsMutex.AddAccessRule(new MutexAccessRule(moi, MutexRights.FullControl, AccessControlType.Allow));
        using var unique = MutexAcl.Create(true, nomUnique, out var premier, droitsMutex);
        var droitsAppel = new EventWaitHandleSecurity();
        droitsAppel.AddAccessRule(new EventWaitHandleAccessRule(moi, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        using var appel = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, nomUnique + ".Ouvrir", out _, droitsAppel);
        using var quitter = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, nomUnique + SignalQuitter, out _, droitsAppel);
        if (!premier)
        {
            if (reduit) return 0;
            Fenetres.CederLePremierPlan();
            appel.Set();
            return 0;
        }

        string? avis = null;
        var avisErreur = false;
        if (captures is null && Valeur("--donnees") is null)
            try { if (new Stockage(dossier).Reprendre(Stockage.AncienDossier)) avis = Tr("Vos réglages de Pupitre ont été repris. L'ancien dossier n'a pas été modifié."); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { avisErreur = true; avis = Tr("Les réglages de Pupitre n'ont pas pu être repris : ") + e.Message; }
        if (captures is null && !Environment.IsPrivilegedProcess && VeutAdministrateur(dossier))
        {
            if (apresMaj) avis = Tr("Rouvert après la mise à jour, sans les droits administrateur. Clic droit sur l'icône près de l'horloge pour les demander.");
            else if (parWindows) avis = Tr("Démarré avec Windows, donc sans les droits administrateur. Clic droit sur l'icône près de l'horloge pour les demander.");
            else if (RelancerEleve(dossier, reduit)) return 0;
            else
            {
                avisErreur = true;
                avis = Tr("Droits administrateur refusés : les jeux lancés en administrateur ne recevront pas les touches.");
            }
        }

        // Après la relance en administrateur, qui perdrait le message. Une seule fois, à qui avait KeyBrad : sinon un logiciel au nom inconnu semblerait s'être installé seul.
        if (captures is null && avis is null)
            try { if (new Stockage(dossier).AnnoncerLeNom()) avis = Tr("KeyBrad s'appelle maintenant PlagniDeck. Vos réglages n'ont pas changé."); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* ce n'est qu'un message */ }
        if (captures is null && dossier.Equals(Stockage.DossierParDefaut, StringComparison.OrdinalIgnoreCase))
            try { new Demarrage().Corriger(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException) { /* l'état réel se lit dans les réglages */ }

        // Développement : seulement en https, ou sur cet ordinateur. La signature reste exigée dans tous les cas.
        if (Uri.TryCreate(Valeur("--marche"), UriKind.Absolute, out var marche) && marche.IsLoopback) KeyBrad.Core.Catalogue.Adresse = marche;
        var maj = Uri.TryCreate(Valeur("--maj"), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.IsLoopback) ? u : null;
        var app = new App { AdresseMaj = maj, ApresMaj = apresMaj, DossierDonnees = dossier, DossierCaptures = captures, Reduit = reduit, Appel = appel, Quitter = quitter, Avis = avis, AvisErreur = avisErreur };
        app.InitializeComponent();
        return app.Run();
    }

    private const string SignalQuitter = ".Quitter";

    /// <summary>
    /// Pour l'installeur : ferme KeyBrad proprement, touches relâchées et réglages enregistrés, et attend
    /// que ses fichiers soient libres. Rend 0 s'il ne tourne plus.
    /// </summary>
    private static int Quitter(string nomUnique)
    {
        try
        {
            if (Mutex.TryOpenExisting(nomUnique, out var unique)) using (unique)
            {
                if (!EventWaitHandle.TryOpenExisting(nomUnique + SignalQuitter, out var signal)) return 1; // version trop ancienne
                using (signal) signal.Set();
                try { if (!unique.WaitOne(15_000)) return 1; }
                catch (AbandonedMutexException) { /* il s'est arrêté : c'est ce qu'on attendait */ }
                unique.ReleaseMutex();
            }
        }
        catch (UnauthorizedAccessException) { return 1; }
        // Le gardien s'arrête juste après, et tient encore le fichier. Reste aussi le KeyBrad d'un autre compte : on ne le ferme pas, on le dit.
        for (var i = 0; i < 50; i++)
        {
            if (!Process.GetProcessesByName("KeyBrad").Any(MemeProgramme)) return 0;
            Thread.Sleep(100);
        }
        return 1;
    }

    private static bool MemeProgramme(Process p)
    {
        using (p)
            try { return p.Id != Environment.ProcessId && p.MainModule?.FileName.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) == true; }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }
    }

    private static bool VeutAdministrateur(string dossier) =>
        File.Exists(Path.Combine(dossier, "reglages.json")) && new Stockage(dossier).Lire().Administrateur;

    /// <summary>
    /// Démarre un second KeyBrad avec l'accord de Windows ; il attend que celui-ci s'arrête. Le dossier
    /// est donné explicitement : un autre compte administrateur aurait le sien. Faux si l'accord est refusé.
    /// </summary>
    public static bool RelancerEleve(string dossier, bool reduit = false)
    {
        var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        foreach (var a in (string[])["--donnees", dossier, "--apres", Environment.ProcessId.ToString()]) psi.ArgumentList.Add(a);
        if (reduit) psi.ArgumentList.Add("--reduit");
        try { Process.Start(psi)?.Dispose(); return true; }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return false; }
    }

    /// <summary>Le même KeyBrad, avec les mêmes droits ; il attend que celui-ci s'arrête.</summary>
    public static void Relancer(string dossier)
    {
        var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        foreach (var a in (string[])["--donnees", dossier, "--apres", Environment.ProcessId.ToString()]) psi.ArgumentList.Add(a);
        Process.Start(psi)?.Dispose();
    }

    private static void AttendreFin(int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(15_000); }
        catch (ArgumentException) { /* déjà parti */ }
    }
}
