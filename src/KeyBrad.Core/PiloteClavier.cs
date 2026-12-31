using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KeyBrad.Core;

public sealed record EtatInterface(string Id, bool Present, string Service, string Classe)
{
    private const string ClasseHid = "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}";
    public bool Reservee => Service.Equals("WinUSB", StringComparison.OrdinalIgnoreCase);
    /// <summary>Exactement l'état d'origine ; faux aussi si une bascule s'est arrêtée en chemin.</summary>
    public bool Normale => Service.Equals("HidUsb", StringComparison.OrdinalIgnoreCase) && Classe.Equals(ClasseHid, StringComparison.OrdinalIgnoreCase);
}

public enum ResultatPilote { Fait = 0, Refuse = 10, PasAdministrateur = 11, PiloteIntrouvable = 12, Echec = 13, EchecEtRetabli = 14, RedemarrageNecessaire = 15 }

/// <summary>
/// Confie UNE interface de clavier à WinUSB, le pilote générique fourni avec Windows, ou la rend.
/// Aucun fichier n'est téléchargé ni ajouté à Windows ; aucun autre appareil n'est touché.
/// </summary>
public static unsafe partial class PiloteClavier
{
    /// <summary>Adresse sous laquelle KeyBrad retrouve le clavier réservé.</summary>
    public static readonly Guid GuidInterface = new("{6B0C6B59-5E0E-4C0B-9D5C-2F1B6F1B7A11}");

    /// <summary>Signal demandant à KeyBrad, s'il tourne, de fermer le clavier le temps de le rendre.</summary>
    public const string NomSignalLacher = @"Local\KeyBrad.LacherClavier";

    /// <summary>
    /// Forme acceptée : l'interface 0 d'un appareil USB composite. Jamais l'appareil entier, ni ses autres
    /// interfaces (multimédia), ni un concentrateur. Le reste se vérifie sur l'appareil lui-même : <see cref="Refus"/>.
    /// </summary>
    [GeneratedRegex(@"^USB\\(VID_[0-9A-F]{4}&PID_[0-9A-F]{4})&MI_00\\[0-9A-Z&]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotifAutorise();
    /// <summary>Claviers de jeu pilotés par leur propre logiciel (Corsair) : changer leur pilote le casserait.</summary>
    private static readonly string[] MarquesExclues = ["VID_1B1C"];
    private const string CleEnum = @"SYSTEM\CurrentControlSet\Enum\";
    private const string ClavierDemarrage = @"USB\Class_03&SubClass_01&Prot_01", SourisDemarrage = @"USB\Class_03&SubClass_01&Prot_02";

    public static bool EstAutorise(string id) => MotifAutorise().IsMatch(id) && !MarquesExclues.Any(m => id.StartsWith(@"USB\" + m, StringComparison.OrdinalIgnoreCase));

    /// <summary>L'adresse WinUSB est-elle celle de ce clavier précis ?</summary>
    public static bool CheminAutorise(string chemin, string id) =>
        EstAutorise(id) && chemin.StartsWith(@"\\?\" + id.Replace('\\', '#') + "#", StringComparison.OrdinalIgnoreCase);

    /// <summary>« VID_04D9&amp;PID_0006 » : des claviers différents peuvent partager ces numéros.</summary>
    public static string Modele(string id) => MotifAutorise().Match(id) is { Success: true } m ? m.Groups[1].Value.ToUpperInvariant() : "";

    /// <summary>Clé de la fiche d'un clavier : elle ne dépend pas de la prise, contrairement à l'interface.</summary>
    public static string Cle(string id, string nom) => Modele(id) + "|" + nom;

    // ---------- Lecture seule ----------

    private static string[] Compatibles(string id)
    {
        using var k = Registry.LocalMachine.OpenSubKey(CleEnum + id);
        return k?.GetValue("CompatibleIDs") as string[] ?? [];
    }

    private static string? Parent(string id) =>
        CM_Locate_DevNode(out var n, id, 0) == 0 && CM_Get_Parent(out var p, n, 0) == 0 ? Identifiant(p) : null;

    /// <summary>Deux interfaces du même objet USB : certains claviers envoient leurs touches par plusieurs.</summary>
    public static bool MemeAppareil(string a, string b) =>
        a.Equals(b, StringComparison.OrdinalIgnoreCase) || Parent(a) is { } p && (p == Parent(b) || p.Equals(b, StringComparison.OrdinalIgnoreCase));

    /// <summary>Pourquoi cette interface ne peut pas servir de pavé ; <c>null</c> si elle convient.</summary>
    public static string? Refus(string id)
    {
        if (!MotifAutorise().IsMatch(id))
            return id.Contains("&MI_", StringComparison.OrdinalIgnoreCase) ? Tr("Cette touche passe par une partie secondaire du clavier. Appuyez sur une lettre.")
                : Tr("Ce clavier n'est pas fait comme ceux que PlagniDeck sait réserver (USB, touches et multimédia séparés).");
        if (!EstAutorise(id)) return Tr("Ce clavier de jeu a son propre logiciel : PlagniDeck ne le réserve jamais.");
        if (Lire(id) is not { Present: true }) return Tr("Ce clavier n'est pas branché.");
        if (!Compatibles(id).Contains(ClavierDemarrage, StringComparer.OrdinalIgnoreCase)) return Tr("Cette interface n'est pas un clavier ordinaire.");
        if (CM_Locate_DevNode(out var n, id, 0) != 0 || CM_Get_Parent(out var parent, n, 0) != 0) return Tr("Ce clavier n'est pas branché.");
        // Récepteur commun à un clavier et une souris : on n'y touche pas.
        for (var r = CM_Get_Child(out var e, parent, 0); r == 0; r = CM_Get_Sibling(out e, e, 0))
            if (Identifiant(e) is { } frere && Compatibles(frere).Contains(SourisDemarrage, StringComparer.OrdinalIgnoreCase) && PorteSouris(Enfants(e))) return Tr("Une souris partage cet appareil : PlagniDeck n'y touche pas.");
        return null;
    }

    private static List<string[]> Enfants(uint noeud)
    {
        var l = new List<string[]>();
        for (var r = CM_Get_Child(out var e, noeud, 0); r == 0; r = CM_Get_Sibling(out e, e, 0))
        {
            using var k = Identifiant(e) is { } id ? Registry.LocalMachine.OpenSubKey(CleEnum + id) : null;
            l.Add(k?.GetValue("HardwareID") as string[] ?? []);
        }
        return l;
    }

    /// <summary>
    /// Des claviers annoncent à tort le protocole de démarrage d'une souris sur leur partie multimédia. On croit
    /// plutôt ce que Windows y a trouvé ; au moindre doute (rien trouvé, rien de lisible), c'est une souris.
    /// </summary>
    public static bool PorteSouris(IReadOnlyCollection<string[]> enfants) =>
        enfants.Count == 0 || enfants.Any(m => m.Length == 0 || m.Any(i => i.Contains("SYSTEM_MOUSE", StringComparison.OrdinalIgnoreCase) || i.EndsWith("UP:0001_U:0002", StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Claviers que KeyBrad a réservés, ou laissés à mi-chemin, même débranchés. Reconnus à l'adresse qu'il
    /// a inscrite, jamais au seul pilote WinUSB : des téléphones et d'autres appareils l'emploient aussi.
    /// </summary>
    public static List<EtatInterface> Lister() => [.. Interfaces().Where(Marquee).Select(Lire).OfType<EtatInterface>()];

    /// <summary>Claviers branchés qui pourraient servir de pavé.</summary>
    public static List<EtatInterface> Candidats() => [.. Interfaces().Where(i => Refus(i) is null).Select(Lire).OfType<EtatInterface>()];

    private static IEnumerable<string> Interfaces()
    {
        using var usb = Registry.LocalMachine.OpenSubKey(CleEnum + "USB");
        foreach (var m in usb?.GetSubKeyNames().Where(n => n.EndsWith("&MI_00", StringComparison.OrdinalIgnoreCase)).ToList() ?? [])
        {
            using var modele = usb!.OpenSubKey(m);
            foreach (var n in modele?.GetSubKeyNames() ?? [])
                if (EstAutorise($@"USB\{m}\{n}")) yield return $@"USB\{m}\{n}".ToUpperInvariant(); // même écriture que Windows par ailleurs
        }
    }

    private static bool Marquee(string id)
    {
        using var k = Registry.LocalMachine.OpenSubKey(CleEnum + id + @"\Device Parameters");
        return k?.GetValue("DeviceInterfaceGUIDs") is string[] g && g.Contains(GuidInterface.ToString("B"), StringComparer.OrdinalIgnoreCase);
    }

    public static EtatInterface? Lire(string id)
    {
        using var k = Registry.LocalMachine.OpenSubKey(CleEnum + id);
        return k is null ? null : new(id, CM_Locate_DevNode(out _, id, 0) == 0, k.GetValue("Service") as string ?? "", k.GetValue("ClassGUID") as string ?? "");
    }

    /// <summary>Nom que le clavier branché donne de lui-même.</summary>
    public static string? NomUsb(string id) => Parent(id) is { } p && CM_Locate_DevNode(out var n, p, 0) == 0 ? NomDe(n) : null;

    private static string? NomDe(uint noeud)
    {
        var cle = new CleProp { Groupe = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), Numero = 4 };
        var t = new char[128];
        var octets = t.Length * 2;
        return CM_Get_DevNode_Property(noeud, in cle, out _, t, ref octets, 0) == 0 && new string(t).Split('\0')[0] is { Length: > 0 } nom ? nom : null;
    }

    /// <summary>Variante du premier clavier Raspberry Pi branché : sert de dessin tant qu'aucun clavier n'est choisi.</summary>
    public static string? VarianteBranchee() => Interfaces().Where(i => i.Contains(@"\VID_04D9&PID_0006&", StringComparison.OrdinalIgnoreCase))
        .Select(NomUsb).OfType<string>().Select(VarianteDepuisNom).FirstOrDefault(v => v is not null);

    public static bool EstRaspberry(string nom) => nom.StartsWith("RPI Wired Keyboard ", StringComparison.Ordinal);

    /// <summary>
    /// Le clavier Raspberry Pi dit son pays : « RPI Wired Keyboard 5 ». Le dernier chiffre est un code de
    /// la table kb_countries de piwiz, l'assistant de Raspberry Pi OS. <c>null</c> si inconnu.
    /// </summary>
    public static string? VarianteDepuisNom(string nom) => !EstRaspberry(nom) ? null : nom[^1] switch
    {
        '1' => "UK",
        '2' => "FR",
        '4' => "US",
        '5' => "DE",
        _ => null,
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct CleProp { public Guid Groupe; public uint Numero; }
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static partial uint CM_Get_DevNode_Property(uint noeud, in CleProp cle, out uint type, [Out] char[] t, ref int octets, uint drapeaux);

    /// <summary>« \\?\HID#VID_…#8&amp;…#{…} » (Raw Input) vers l'interface USB qui porte ce clavier.</summary>
    public static string? InterfaceDepuisChemin(string chemin)
    {
        var p = chemin.Replace(@"\\?\", "").Split('#');
        if (p.Length < 3) return null;
        if (CM_Locate_DevNode(out var n, string.Join('\\', p[0], p[1], p[2]), 0) != 0) return null;
        if (CM_Get_Parent(out var parent, n, 0) != 0) return null;
        return Identifiant(parent);
    }

    private static string? Identifiant(uint noeud)
    {
        var t = new char[256];
        return CM_Get_Device_ID(noeud, t, t.Length, 0) == 0 ? new string(t).Split('\0')[0].ToUpperInvariant() : null;
    }

    /// <summary>
    /// Un vrai clavier est-il branché là ? Vaut aussi pour celui d'un portable, qui n'est pas USB (ACPI, I2C) :
    /// c'est le clavier que l'utilisateur a montré en tapant dessus, et non un clavier USB de plus, qui le protège.
    /// </summary>
    public static bool PorteClavier(string porteur)
    {
        const uint drapeaux = 0x200 | 0x100; // classe + présents
        if (porteur == "" || CM_Get_Device_ID_List_Size(out var taille, ClasseClavier, drapeaux) != 0) return false;
        var t = new char[taille];
        if (CM_Get_Device_ID_List(ClasseClavier, t, taille, drapeaux) != 0) return false;
        return new string(t).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Any(c => !EstVirtuel(c) && porteur.Equals(Parent(c), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Claviers sans touches : bureau à distance, logiciels.</summary>
    public static bool EstVirtuel(string clavier) =>
        new[] { @"ROOT\", @"SWD\", @"TERMINPUT_BUS\", @"HID\VIRTUALDEVICE" }.Any(v => clavier.StartsWith(v, StringComparison.OrdinalIgnoreCase));

    // ---------- Claviers annexes ----------

    /// <summary>
    /// Clavier supplémentaire logé dans une AUTRE partie du même objet USB. L'interface principale ne sait dire
    /// que six touches à la fois : des claviers de jeu envoient les suivantes par là, donc à Windows, même réservés.
    /// </summary>
    public sealed record Annexe(string Id, bool Present, string Service, string Proprietaire)
    {
        public bool Active => Service.Equals("kbdhid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Un clavier d'une interface autre que la principale, et rien d'autre : ni multimédia, ni souris, qui n'ont pas le pilote kbdhid.</summary>
    [GeneratedRegex(@"^HID\\(VID_[0-9A-F]{4}&PID_[0-9A-F]{4})&MI_(?!00)[0-9A-F]{2}(&COL[0-9A-F]{2})?\\[0-9A-Z&]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotifAnnexe();
    private const string MarqueAnnexe = "KeyBradAnnexe";
    private const string ClasseClavier = "{4d36e96b-e325-11ce-bfc1-08002be10318}";

    /// <summary>Cette annexe a-t-elle la forme attendue pour ce clavier ?</summary>
    public static bool AnnexeAutorisee(string annexe, string id) =>
        EstAutorise(id) && MotifAnnexe().Match(annexe) is { Success: true } m && m.Groups[1].Value.Equals(Modele(id), StringComparison.OrdinalIgnoreCase);

    private static Annexe? LireAnnexe(string annexe)
    {
        using var k = Registry.LocalMachine.OpenSubKey(CleEnum + annexe);
        using var p = k?.OpenSubKey("Device Parameters");
        return k is null ? null : new(annexe, CM_Locate_DevNode(out _, annexe, 0) == 0, k.GetValue("Service") as string ?? "", p?.GetValue(MarqueAnnexe) as string ?? "");
    }

    /// <summary>Annexes de ce clavier branché par lesquelles des touches vont encore à Windows.</summary>
    public static List<string> AnnexesActives(string id)
    {
        var l = new List<string>();
        if (!EstAutorise(id) || CM_Locate_DevNode(out var n, id, 0) != 0 || CM_Get_Parent(out var parent, n, 0) != 0) return l;
        for (var r = CM_Get_Child(out var partie, parent, 0); r == 0; r = CM_Get_Sibling(out partie, partie, 0))
            for (var s = CM_Get_Child(out var e, partie, 0); s == 0; s = CM_Get_Sibling(out e, e, 0))
            {
                if (Identifiant(e) is not { } a || !AnnexeAutorisee(a, id) || LireAnnexe(a) is not { Active: true }) continue;
                using var k = Registry.LocalMachine.OpenSubKey(CleEnum + a);
                if (ClasseClavier.Equals(k?.GetValue("ClassGUID") as string, StringComparison.OrdinalIgnoreCase)) l.Add(a);
            }
        return l;
    }

    /// <summary>Annexes que KeyBrad a coupées, même débranchées : reconnues à sa marque, jamais à leur seul état.</summary>
    public static List<Annexe> AnnexesCoupees()
    {
        var l = new List<Annexe>();
        using var hid = Registry.LocalMachine.OpenSubKey(CleEnum + "HID");
        foreach (var m in hid?.GetSubKeyNames().Where(n => n.Contains("&MI_", StringComparison.OrdinalIgnoreCase)).ToList() ?? [])
        {
            using var modele = hid!.OpenSubKey(m);
            foreach (var n in modele?.GetSubKeyNames() ?? [])
                if (LireAnnexe($@"HID\{m}\{n}") is { Proprietaire: not "" } a && AnnexeAutorisee(a.Id, a.Proprietaire)) l.Add(a);
        }
        return l;
    }

    /// <summary>
    /// Windows interdit de désactiver un clavier : on donne à chaque annexe le pilote neutre « HID_DEVICE » de son
    /// input.inf, celui des parties sans usage, qui ne fait rien. Un échec ici n'annule pas la réservation.
    /// </summary>
    private static ResultatPilote CouperAnnexes(string id, Action<string> dire, bool simuler)
    {
        var reste = AnnexesActives(id);
        var redemarrer = false;
        if (reste.Count > 0) dire(TrF($"Claviers annexes, pour plus de six touches à la fois : {reste.Count}."));
        foreach (var a in reste)
            try
            {
                if (simuler)
                {
                    using var essai = new Appareil(a);
                    dire(essai.ChercherNeutre() is null ? TrF($"{a} : pilote neutre introuvable.") : TrF($"{a} : pilote neutre trouvé (input.inf, de Microsoft)."));
                    continue;
                }
                // Marquée avant tout, comme le clavier : même interrompu ici, le retour en arrière la retrouve.
                using var app = new Appareil(a);
                app.EcrireValeur(MarqueAnnexe, id);
                var pilote = app.ChercherNeutre() ?? throw new InvalidOperationException(Tr("pilote neutre introuvable."));
                redemarrer |= app.Installer(pilote);
                app.EcrireValeur(MarqueAnnexe, id);
                if (!AttendreAnnexe(a, active: false)) throw new InvalidOperationException(Tr("Windows n'a pas changé de pilote."));
                dire(Tr("Clavier annexe coupé."));
            }
            catch (Exception e)
            {
                dire(TrF($"Clavier annexe laissé à Windows : {e.Message} Au-delà de six touches tenues, les suivantes s'y écriront."));
                if (!simuler) RendreAnnexe(a, dire);
            }
        if (simuler) dire(Tr("Simulation : rien n'a été modifié."));
        return redemarrer ? ResultatPilote.RedemarrageNecessaire : ResultatPilote.Fait;
    }

    private static bool AttendreAnnexe(string a, bool active)
    {
        for (var i = 0; i < 25; i++)
        {
            if (LireAnnexe(a) is { Present: true } x && x.Active == active) return true;
            Thread.Sleep(200);
        }
        return false;
    }

    private static bool RendreAnnexe(string a, Action<string> dire)
    {
        if (LireAnnexe(a) is not { Proprietaire: not "" } e || !AnnexeAutorisee(a, e.Proprietaire)) return true;
        try
        {
            var porteur = Parent(a);
            using var app = new Appareil(a);
            if (e.Present)
            {
                if (!e.Active)
                    try { app.Installer(null); }
                    catch (InvalidOperationException x) { dire(Tr("Première méthode refusée : ") + x.Message); }
                if (AttendreAnnexe(a, active: true))
                {
                    using (var apres = new Appareil(a)) apres.EffacerValeur(MarqueAnnexe);
                    dire(Tr("Clavier annexe rendu à Windows."));
                    return true;
                }
            }
            app.Oublier();
            if (!e.Present) { dire(Tr("Clavier annexe d'une ancienne prise oublié : il y sera normal.")); return true; }
            if (porteur is not null && CM_Locate_DevNode(out var noeud, porteur, 0) == 0) CM_Reenumerate_DevNode(noeud, 1);
            if (AttendreAnnexe(a, active: true)) { dire(Tr("Clavier annexe rendu à Windows.")); return true; }
        }
        catch (Exception x) { dire(Tr("Échec : ") + x.Message); }
        dire(Tr("Un clavier annexe n'a pas pu être rendu : voir RETOUR-EN-ARRIERE.md. Les touches écrivent quand même, par six au plus."));
        return false;
    }

    // ---------- Changement de pilote (droits administrateur) ----------

    /// <summary>Avec <paramref name="simuler"/>, cherche le pilote et s'arrête avant toute modification.</summary>
    /// <param name="principal">Clavier gardé pour écrire, montré par l'utilisateur : il doit être là, et être un autre objet.</param>
    public static ResultatPilote Reserver(string id, string principal, Action<string> dire, bool simuler = false)
    {
        if (Refus(id) is { } refus) { dire(Tr("Refusé : ") + refus); return ResultatPilote.Refuse; }
        if (principal == "" || CM_Locate_DevNode(out _, principal, 0) != 0) { dire(Tr("Refusé : le clavier gardé pour écrire n'est pas branché. Refaites le choix du clavier.")); return ResultatPilote.Refuse; }
        if (MemeAppareil(id, principal)) { dire(Tr("Refusé : c'est le clavier gardé pour écrire.")); return ResultatPilote.Refuse; }
        var etat = Lire(id)!;
        if (etat.Reservee)
        {
            dire(Tr("Ce clavier est déjà réservé."));
            if (AnnexesActives(id).Count == 0) return ResultatPilote.Fait;
            if (!simuler && !Environment.IsPrivilegedProcess) { dire(Tr("Il faut les droits administrateur.")); return ResultatPilote.PasAdministrateur; }
            return CouperAnnexes(id, dire, simuler);
        }
        if (!etat.Normale) { dire(TrF($"Refusé : pilote inattendu ({etat.Service}).")); return ResultatPilote.Refuse; }
        if (!PorteClavier(principal)) { dire(Tr("Refusé : le clavier gardé pour écrire ne répond plus, vous ne pourriez plus écrire. Refaites le choix du clavier.")); return ResultatPilote.Refuse; }
        dire(TrF($"Clavier vérifié : {id}. Clavier gardé pour écrire : {principal}."));
        if (!simuler && !Environment.IsPrivilegedProcess) { dire(Tr("Il faut les droits administrateur.")); return ResultatPilote.PasAdministrateur; }

        using (var catalogue = new Appareil(null))
            if (catalogue.ChercherWinUsb() is null) { dire(Tr("Le pilote « WinUsb Device » de Windows est introuvable.")); return ResultatPilote.PiloteIntrouvable; }
        dire(Tr("Pilote trouvé dans Windows : WinUsb Device, de Microsoft (winusb.inf)."));
        if (simuler) return CouperAnnexes(id, dire, simuler: true);

        try
        {
            // Windows ne propose que les pilotes de la même classe : on la libère d'abord,
            // comme le Gestionnaire de périphériques quand on choisit un pilote à la main.
            // L'adresse est inscrite avant tout : même interrompu ici, le retour en arrière retrouve ce clavier.
            using (var avant = new Appareil(id)) { avant.EcrireAdresse(GuidInterface); avant.LibererClasse(); }
            using var app = new Appareil(id);
            var pilote = app.ChercherWinUsb() ?? throw new InvalidOperationException(Tr("WinUsb Device n'est pas proposé pour ce clavier."));
            var redemarrer = app.Installer(pilote);
            app.EcrireAdresse(GuidInterface);
            app.Redemarrer();
            if (!Attendre(id, e => e is { Reservee: true })) throw new InvalidOperationException(Tr("Windows n'a pas changé de pilote."));
            dire(redemarrer ? Tr("Clavier réservé ; Windows demande un redémarrage.") : Tr("Clavier réservé à PlagniDeck."));
            var annexes = CouperAnnexes(id, dire, simuler: false);
            return redemarrer ? ResultatPilote.RedemarrageNecessaire : annexes;
        }
        catch (Exception e)
        {
            dire(Tr("Échec : ") + e.Message + Tr(" Retour en arrière…"));
            return Rendre(id, dire) ? ResultatPilote.EchecEtRetabli : ResultatPilote.Echec;
        }
    }

    /// <summary>Rend à Windows tout ce que KeyBrad a réservé, y compris sur une ancienne prise.</summary>
    /// <param name="seul">Interface du seul clavier à rendre ; les autres restent réservés.</param>
    public static ResultatPilote RendreTout(Action<string> dire, string? seul = null)
    {
        if (!Environment.IsPrivilegedProcess) { dire(Tr("Il faut les droits administrateur.")); return ResultatPilote.PasAdministrateur; }
        var reserves = Lister().Where(e => !e.Normale && (e.Present || e.Reservee)
            && (seul is null || e.Id.Equals(seul, StringComparison.OrdinalIgnoreCase))).ToList();
        // Aussi celles dont le clavier est déjà rendu, après une interruption.
        var annexes = AnnexesCoupees().Where(a => seul is null || a.Proprietaire.Equals(seul, StringComparison.OrdinalIgnoreCase)).ToList();
        if (reserves.Count == 0 && annexes.Count == 0) { dire(seul is not null ? Tr("Ce clavier n'est pas réservé.") : Tr("Aucun clavier n'est réservé : tous sont normaux pour Windows.")); return ResultatPilote.Fait; }
        EventWaitHandle.TryOpenExisting(NomSignalLacher, out var lacher);
        try
        {
            if (lacher is not null) { lacher.Set(); Thread.Sleep(500); }
            var tousFaits = true;
            foreach (var e in reserves) tousFaits &= Rendre(e.Id, dire);
            foreach (var a in annexes) tousFaits &= RendreAnnexe(a.Id, dire);
            return tousFaits ? ResultatPilote.Fait : ResultatPilote.Echec;
        }
        finally { lacher?.Reset(); lacher?.Dispose(); }
    }

    private static bool Rendre(string id, Action<string> dire)
    {
        if (!EstAutorise(id)) return false;
        var present = Lire(id) is { Present: true };
        try
        {
            var porteur = Parent(id);
            using var app = new Appareil(id);
            // L'adresse n'est effacée qu'une fois le clavier rendu : elle permet de le retrouver en cas d'échec.
            if (present)
            {
                // Sans consigne, Windows reprend le pilote qui correspond le mieux : le sien, pour les claviers.
                try { app.Installer(null); }
                catch (InvalidOperationException e) { dire(Tr("Première méthode refusée : ") + e.Message); }
                if (Attendre(id, EstRendu))
                {
                    using (var apres = new Appareil(id)) apres.EffacerAdresse();
                    dire(Tr("Clavier rendu à Windows."));
                    return true;
                }
            }
            // Seconde méthode : oublier l'interface ; Windows la redécouvre avec son propre pilote.
            app.Oublier();
            if (!present) { dire(Tr("Ancienne prise oubliée : le clavier y sera normal.")); return true; }
            // Une interface oubliée ne revient qu'en faisant relire ses interfaces à l'appareil qui la porte.
            if (porteur is not null && CM_Locate_DevNode(out var noeud, porteur, 0) == 0) CM_Reenumerate_DevNode(noeud, 1);
            if (Attendre(id, EstRendu)) { dire(Tr("Clavier rendu à Windows.")); return true; }
        }
        catch (Exception e) { dire(Tr("Échec : ") + e.Message); }
        dire(Tr("Le clavier n'a pas pu être rendu automatiquement : voir RETOUR-EN-ARRIERE.md."));
        return false;
    }

    private static bool EstRendu(EtatInterface? e) => e is { Present: true, Normale: true };

    private static bool Attendre(string id, Func<EtatInterface?, bool> voulu)
    {
        for (var i = 0; i < 40; i++)
        {
            if (voulu(Lire(id))) return true;
            Thread.Sleep(200);
        }
        return false;
    }

    private static InvalidOperationException Erreur(string quoi)
    {
        var code = Marshal.GetLastPInvokeError();
        return new($"{quoi} (0x{code:X8} : {Marshal.GetPInvokeErrorMessage(code)})");
    }

    /// <summary>Poignée SetupAPI sur un seul appareil, ouvert par son identifiant exact ; sans identifiant, sur le catalogue seul.</summary>
    private sealed unsafe class Appareil : IDisposable
    {
        private const int TailleDrv = 1568, TailleDetail = 1584, TailleParams = 584;
        private readonly nint _liste;
        private readonly DevInfo* _info;

        public Appareil(string? id)
        {
            _liste = SetupDiCreateDeviceInfoList(0, 0);
            if (_liste == -1) throw Erreur(Tr("Liste d'appareils impossible"));
            if (id is null) return;
            _info = (DevInfo*)NativeMemory.AllocZeroed((nuint)sizeof(DevInfo));
            _info->Taille = sizeof(DevInfo);
            if (SetupDiOpenDeviceInfo(_liste, id, 0, 0, _info) == 0) { var e = Erreur(Tr("Appareil introuvable")); Dispose(); throw e; }
        }

        private byte[] Params()
        {
            var p = new byte[TailleParams];
            BitConverter.TryWriteBytes(p, TailleParams);
            if (SetupDiGetDeviceInstallParams(_liste, _info, p) == 0) throw Erreur(Tr("Paramètres illisibles"));
            return p;
        }

        /// <summary>
        /// Cherche « WinUsb Device » dans le winusb.inf de Windows. Deux entrées portent ce nom ;
        /// seule celle qui a l'identifiant USB\MS_COMP_WINUSB fait de WinUSB le pilote de l'appareil.
        /// </summary>
        public byte[]? ChercherWinUsb()
        {
            var p = Params();
            BitConverter.TryWriteBytes(p.AsSpan(4), BitConverter.ToUInt32(p, 4) | 0x00010000u); // un seul fichier INF
            BitConverter.TryWriteBytes(p.AsSpan(8), BitConverter.ToUInt32(p, 8) | 0x00000800u); // même non proposé
            var inf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "winusb.inf");
            p.AsSpan(60, 520).Clear();
            Encoding.Unicode.GetBytes(inf).CopyTo(p, 60);
            if (SetupDiSetDeviceInstallParams(_liste, _info, p) == 0) throw Erreur(Tr("Choix du pilote refusé"));
            if (SetupDiBuildDriverInfoList(_liste, _info, 1) == 0) throw Erreur(Tr("Lecture de winusb.inf impossible"));
            for (uint i = 0; ; i++)
            {
                var d = new byte[TailleDrv];
                BitConverter.TryWriteBytes(d, TailleDrv);
                if (SetupDiEnumDriverInfo(_liste, _info, 1, i, d) == 0) return null;
                var det = new byte[4096];
                BitConverter.TryWriteBytes(det, TailleDetail);
                if (SetupDiGetDriverInfoDetail(_liste, _info, d, det, det.Length, out _) == 0) continue;
                if (Texte(det, 1576, 260).Equals(@"USB\MS_COMP_WINUSB", StringComparison.OrdinalIgnoreCase)
                    && Texte(d, 1040, 256) == "Microsoft") return d;
            }
        }

        /// <summary>Le pilote « HID_DEVICE » d'input.inf, que Windows propose à toute partie HID : aucun service, donc aucun effet.</summary>
        public byte[]? ChercherNeutre()
        {
            const uint compatibles = 2;
            var p = Params();
            BitConverter.TryWriteBytes(p.AsSpan(4), BitConverter.ToUInt32(p, 4) | 0x00010000u); // un seul fichier INF
            BitConverter.TryWriteBytes(p.AsSpan(8), BitConverter.ToUInt32(p, 8) | 0x00000800u); // même non proposé
            p.AsSpan(60, 520).Clear();
            Encoding.Unicode.GetBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "input.inf")).CopyTo(p, 60);
            if (SetupDiSetDeviceInstallParams(_liste, _info, p) == 0) throw Erreur(Tr("Choix du pilote refusé"));
            if (SetupDiBuildDriverInfoList(_liste, _info, compatibles) == 0) throw Erreur(Tr("Lecture d'input.inf impossible"));
            for (uint i = 0; ; i++)
            {
                var d = new byte[TailleDrv];
                BitConverter.TryWriteBytes(d, TailleDrv);
                if (SetupDiEnumDriverInfo(_liste, _info, compatibles, i, d) == 0) return null;
                var det = new byte[4096];
                BitConverter.TryWriteBytes(det, TailleDetail);
                if (SetupDiGetDriverInfoDetail(_liste, _info, d, det, det.Length, out _) == 0) continue;
                // Cette entrée n'a pas d'identifiant propre : le sien est le premier des identifiants compatibles.
                var debut = (int)BitConverter.ToUInt32(det, 12);
                if (debut is > 0 and < 1000 && Texte(det, 1576, 260) == "" && Texte(det, 1576 + debut * 2, 40).Equals("HID_DEVICE", StringComparison.OrdinalIgnoreCase) && Texte(d, 1040, 256) == "Microsoft") return d;
            }
        }

        private static string Texte(byte[] d, int debut, int max) => Encoding.Unicode.GetString(d, debut, max * 2).Split('\0')[0];

        /// <summary><c>null</c> : laisser Windows choisir. Rend vrai si un redémarrage est demandé.</summary>
        public bool Installer(byte[]? pilote)
        {
            if (DiInstallDevice(0, _liste, _info, pilote, 0, out var r) == 0) throw Erreur(Tr("Installation refusée par Windows"));
            return r != 0;
        }

        public void EcrireAdresse(Guid g) => Ecrire("DeviceInterfaceGUIDs", new[] { g.ToString("B").ToUpperInvariant() }, RegistryValueKind.MultiString);
        public void EcrireValeur(string nom, string valeur) => Ecrire(nom, valeur, RegistryValueKind.String);

        private void Ecrire(string nom, object valeur, RegistryValueKind genre)
        {
            var h = SetupDiCreateDevRegKey(_liste, _info, 1, 0, 1, 0, 0);
            if (h == -1) throw Erreur(Tr("Écriture de l'adresse impossible"));
            using var k = RegistryKey.FromHandle(new Microsoft.Win32.SafeHandles.SafeRegistryHandle(h, true));
            k.SetValue(nom, valeur, genre);
        }

        public void EffacerAdresse() => EffacerValeur("DeviceInterfaceGUIDs");

        public void EffacerValeur(string nom)
        {
            var h = SetupDiOpenDevRegKey(_liste, _info, 1, 0, 1, 0x0002 | 0x0001);
            if (h == -1) return;
            using var k = RegistryKey.FromHandle(new Microsoft.Win32.SafeHandles.SafeRegistryHandle(h, true));
            k.DeleteValue(nom, false);
        }

        /// <summary>Arrête puis relance cette seule interface, pour que WinUSB lise son adresse.</summary>
        public void Redemarrer()
        {
            var p = new ChangementEtat { Taille = 8, Fonction = 0x12, Etat = 3, Portee = 1 };
            if (SetupDiSetClassInstallParams(_liste, _info, in p, Marshal.SizeOf<ChangementEtat>()) == 0
                || SetupDiCallClassInstaller(0x12, _liste, _info) == 0) throw Erreur(Tr("Relance du clavier refusée"));
        }

        public void Oublier()
        {
            if (DiUninstallDevice(0, _liste, _info, 0, out _) == 0) throw Erreur(Tr("Désinstallation refusée"));
        }

        public void LibererClasse()
        {
            if (SetupDiSetDeviceRegistryProperty(_liste, _info, 8, 0, 0) == 0) throw Erreur(Tr("Windows refuse de libérer ce clavier"));
        }

        public void Dispose()
        {
            if (_liste != -1) SetupDiDestroyDeviceInfoList(_liste);
            NativeMemory.Free(_info);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevInfo { public int Taille; public Guid Classe; public uint Noeud; public nint Reserve; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ChangementEtat { public int Taille; public uint Fonction, Etat, Portee, Profil; }

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Locate_DevNode(out uint noeud, string id, uint drapeaux);
    [LibraryImport("cfgmgr32.dll")] private static partial uint CM_Get_Child(out uint enfant, uint noeud, uint drapeaux);
    [LibraryImport("cfgmgr32.dll")] private static partial uint CM_Get_Sibling(out uint frere, uint noeud, uint drapeaux);
    [LibraryImport("cfgmgr32.dll")] private static partial uint CM_Get_Parent(out uint parent, uint noeud, uint drapeaux);
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_IDW")] private static partial uint CM_Get_Device_ID(uint noeud, [Out] char[] t, int n, uint drapeaux);
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_ID_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_ID_List_Size(out int n, string filtre, uint drapeaux);
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_ID_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_ID_List(string filtre, [Out] char[] t, int n, uint drapeaux);
    [LibraryImport("cfgmgr32.dll")] private static partial uint CM_Reenumerate_DevNode(uint noeud, uint drapeaux);

    [LibraryImport("setupapi.dll", SetLastError = true)] private static partial nint SetupDiCreateDeviceInfoList(nint classe, nint h);
    [LibraryImport("setupapi.dll")] private static partial int SetupDiDestroyDeviceInfoList(nint l);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiOpenDeviceInfoW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int SetupDiOpenDeviceInfo(nint l, string id, nint h, uint drapeaux, DevInfo* d);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInstallParamsW", SetLastError = true)]
    private static partial int SetupDiGetDeviceInstallParams(nint l, DevInfo* d, [In, Out] byte[] p);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiSetDeviceInstallParamsW", SetLastError = true)]
    private static partial int SetupDiSetDeviceInstallParams(nint l, DevInfo* d, byte[] p);
    [LibraryImport("setupapi.dll", SetLastError = true)] private static partial int SetupDiBuildDriverInfoList(nint l, DevInfo* d, uint type);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiEnumDriverInfoW", SetLastError = true)]
    private static partial int SetupDiEnumDriverInfo(nint l, DevInfo* d, uint type, uint i, [In, Out] byte[] drv);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDriverInfoDetailW", SetLastError = true)]
    private static partial int SetupDiGetDriverInfoDetail(nint l, DevInfo* d, byte[] drv, [In, Out] byte[] detail, int taille, out int voulue);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiCreateDevRegKeyW", SetLastError = true)]
    private static partial nint SetupDiCreateDevRegKey(nint l, DevInfo* d, uint portee, uint profil, uint type, nint inf, nint section);
    [LibraryImport("setupapi.dll", SetLastError = true)]
    private static partial nint SetupDiOpenDevRegKey(nint l, DevInfo* d, uint portee, uint profil, uint type, uint acces);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiSetClassInstallParamsW", SetLastError = true)]
    private static partial int SetupDiSetClassInstallParams(nint l, DevInfo* d, in ChangementEtat p, int taille);
    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiSetDeviceRegistryPropertyW", SetLastError = true)]
    private static partial int SetupDiSetDeviceRegistryProperty(nint l, DevInfo* d, uint propriete, nint valeur, int taille);
    [LibraryImport("setupapi.dll", SetLastError = true)] private static partial int SetupDiCallClassInstaller(uint fonction, nint l, DevInfo* d);
    [LibraryImport("newdev.dll", SetLastError = true)]
    private static partial int DiInstallDevice(nint h, nint l, DevInfo* d, byte[]? drv, uint drapeaux, out int redemarrer);
    [LibraryImport("newdev.dll", SetLastError = true)]
    private static partial int DiUninstallDevice(nint h, nint l, DevInfo* d, uint drapeaux, out int redemarrer);
}
