using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Une touche telle qu'elle est dessinée : plan physique + affectation du profil actif.</summary>
public sealed class ToucheVue(TouchePhysique p) : Observable
{
    private Affectation? _a;
    private string _legende = "";
    private bool _selectionnee, _enfoncee;
    private EtatVerif _verif;

    public TouchePhysique Physique => p;
    public string Id => p.Id;
    public double X => p.X;
    public double Y => p.Y;
    public double L => p.L;
    public double H => p.H;
    public bool Active => !p.Muette;
    public bool Basse => p.H < 60;
    public Geometry Forme { get; } = Dessin.Touche(p);
    /// <summary>Entrée est en équerre : son contenu se cale dans la colonne de droite.</summary>
    public Thickness Marge => p.EstEntree ? new(p.Retrait, 0, 0, 0) : default;

    public string Legende { get => _legende; set { if (Poser(ref _legende, value)) Signaler(nameof(Infobulle)); } }
    public Affectation? Affectation { get => _a; set { _a = value is { EstVide: true } ? null : value; Rafraichir(); } }
    public bool Selectionnee { get => _selectionnee; set { if (Poser(ref _selectionnee, value)) Rafraichir(); } }
    public bool Enfoncee { get => _enfoncee; set { if (Poser(ref _enfoncee, value)) Rafraichir(); } }

    public EtatVerif Verif { get => _verif; set { if (Poser(ref _verif, value)) Rafraichir(); } }
    /// <summary>Passée pendant la vérification : absente de ce clavier, ou cassée. Elle reste réglable.</summary>
    public bool Absente { get => _absente; set { if (Poser(ref _absente, value)) Rafraichir(); } }
    private bool _absente;
    public double Opacite => _verif == EtatVerif.Passee ? .35 : _absente ? .4 : 1;

    public bool Garnie => _a is not null;
    public string Nom => _a is null ? "" : _a.Nom != "" ? _a.Nom : Nommer(_a.Toutes.FirstOrDefault());
    private static string Nommer(Etape? e) => e switch
    {
        EtapeSon { Fichier: not "" } s => Path.GetFileNameWithoutExtension(s.Fichier),
        EtapeImage { Fichier: not "" } i => Path.GetFileNameWithoutExtension(i.Fichier),
        EtapeExtension { Valeur: not "" } x => x.Valeur,
        _ => e?.Resume ?? "",
    };
    public string Icone => _a is null ? "" : _a.Icone != "" ? _a.Icone : Icones.Pour(_a.Toutes.FirstOrDefault());
    /// <summary>Un trait pour l'appui long, deux points pour le double.</summary>
    public string Marques => _a is null ? "" : string.Join(" ", new[] { _a.Longues.Count > 0 ? "—" : "", _a.Doubles.Count > 0 ? "••" : "" }.Where(m => m != ""));
    /// <summary>Ce que font l'appui long et le double appui, pour l'antisèche.</summary>
    public string AutresAppuis => _a is null ? "" : string.Join("  ·  ", new[] { Geste.Long, Geste.Double }.Where(g => _a.Pour(g).Count > 0)
        .Select(g => Presets.Prefixe(g) + string.Join(Tr(", puis "), _a.Pour(g).Select(Nommer))));
    public string Infobulle => !Active ? Tr("Fn est gérée par le clavier lui-même : elle ne peut pas recevoir d'action.")
        : _a is null || !_a.Toutes.Any() ? Legende : Legende + Tr(" : ") + string.Join("\n", Enum.GetValues<Geste>().Where(g => _a.Pour(g).Count > 0)
            .Select(g => Presets.Prefixe(g) + string.Join(Tr(", puis "), _a.Pour(g).Select(e => e.Resume))));

    private Color? Teinte => _a?.Couleur is { Length: 7 } c ? Dessin.Couleur(c) : null;
    private static readonly Color Cap = Dessin.Couleur("#2A2E34"), CapGarni = Dessin.Couleur("#3A4049"), Lampe = Dessin.Couleur("#F0B35E"), Encre = Dessin.Couleur("#16181B");

    public Brush Fond => Dessin.Pinceau(_enfoncee && Active ? Teinte ?? Lampe
        : _a is null ? (Active ? Cap : Dessin.Couleur("#202328")) : Teinte is { } t ? Dessin.Melange(Cap, t, .34) : CapGarni);
    public Brush Contour => Dessin.Pinceau(_selectionnee || _verif == EtatVerif.Cible ? Lampe : _verif == EtatVerif.Vue ? Dessin.Couleur("#7FBF72") : Teinte is { } t ? Dessin.Melange(Cap, t, .62) : Dessin.Couleur("#3A3F47"));
    public double Trait => _selectionnee || _verif is EtatVerif.Cible or EtatVerif.Vue ? 2.4 : 1;
    public Brush EncreIcone => Dessin.Pinceau(_enfoncee ? Encre : Teinte is { } t ? Dessin.Melange(t, Colors.White, .45) : Dessin.Couleur("#E9E7E2"));
    public Brush EncreNom => Dessin.Pinceau(_enfoncee ? Encre : Dessin.Couleur("#F1EFEA"));
    public Brush EncreLegende => Dessin.Pinceau(_enfoncee ? Encre : !Active ? Dessin.Couleur("#565C65")
        : _a is null ? Dessin.Couleur("#A4ABB5") : Teinte is { } t ? Dessin.Melange(t, Colors.White, .35) : Dessin.Couleur("#A9B0BA"));
    public double TailleLegende => _a is not null || p.H < 50 || _legende.Length > 2 ? 11 : 15;

    public void Rafraichir() => Signaler(null);
}

/// <summary>Un onglet du panneau d'une touche : appui court, long ou double.</summary>
public sealed class GesteVue(Geste geste, string nom) : Observable
{
    private bool _garni;
    public Geste Geste => geste;
    public string Nom => nom;
    /// <summary>Cet appui a des actions.</summary>
    public bool Garni { get => _garni; set => Poser(ref _garni, value); }
}

public enum Voyant { Eteint, Essai, Reserve, Alerte }

/// <summary>Relie réglages, moteur, claviers et interface.</summary>
public sealed partial class Atelier : Observable, IDisposable
{
    /// <summary>Le clavier par-dessus le jeu.</summary>
    public AntisecheEcran Antiseche { get; }
    private readonly Stockage _stockage;
    private readonly DispatcherTimer _sauvegarde;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly Process? _gardien;
    private SourceRaw? _raw;
    private Profil _profil;
    private ToucheVue? _selection;
    private Affectation? _edition;
    private string _message = "", _messageTouche = "";
    private bool _messageErreur;

    public Reglages Reglages { get; }
    public Moteur Moteur { get; }
    public MixeurWindows Mixeur { get; } = new();
    public ObservableCollection<Profil> Profils { get; }
    public IReadOnlyList<ToucheVue> Touches { get; private set; } = [];
    public PlanClavier Plan { get; private set; } = PlanClavier.Compact;
    public string Dossier => _stockage.Dossier;
    /// <summary>La fenêtre de KeyBrad a le focus : les touches servent alors à choisir, pas à agir.</summary>
    public bool Devant { get; set; }
    /// <summary>Moment du dernier appui reçu d'un pavé (Environment.TickCount64).</summary>
    public long DernierAppui { get; private set; } = Environment.TickCount64;
    public SuiviMaj? Maj { get; set; }

    public Atelier(string dossier, bool materiel)
    {
        Pont = new PontExtensions(id => _ouvertes.TryGetValue(id, out var r) ? r : null);
        _stockage = new Stockage(dossier);
        var logiciels = Path.Combine(dossier, "logiciels");
        Logiciels.Reprendre(Path.Combine(dossier, "extensions"), logiciels);
        Logiciels.Charger(logiciels);
        Reglages = _stockage.Lire();
        // Réglages illisibles : ne rien oublier sur la foi d'une page blanche.
        if (_stockage.Avertissement is null) Logiciels.Garder(Reglages.Claviers.Values.SelectMany(f => f.Profils).SelectMany(p => Presets.Employes(p.Touches)).ToHashSet());
        Profils = [.. Reglages.Profils];
        _profil = Profils.First(p => p.Id == Reglages.ProfilActif);
        DessinerPlan();
        Mixeur.Sortie = Reglages.SortieAudio;
        _sonsPlanche = new MixeurPlanche(Mixeur);

        AccorderExtensions();
        var tenues = new TouchesTenues(new SortieWindows(), materiel ? Gardien.NomPartage(Environment.ProcessId) : null);
        Moteur = new Moteur(tenues, _sonsPlanche, new LanceurWindows()) { Extensions = new PontAvecLocales(Pont, IdPlanche, CommandePlanche), Antiseche = Antiseche = new(this) };
        Moteur.Trace += t => _ui.BeginInvoke(() => Dire(t.Touche, t.Texte, t.Erreur));
        Moteur.ProfilDemande += id => _ui.BeginInvoke(() => MettreEnService(id));

        Logiciels.Change += LogicielsChanges;
        _sauvegarde = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _sauvegarde.Tick += (_, _) => Enregistrer();
        if (_stockage.Avertissement is { } w)
        {
            Dire("", w, true);
            Reglages.AssistantVu = true; // réglages perdus, pas un premier lancement
        }
        if (!materiel) return;

        try { _gardien = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--gardien", Environment.ProcessId.ToString()]) { UseShellExecute = false }); }
        catch (Win32Exception) { Dire("", Tr("Le gardien n'a pas démarré : si PlagniDeck est tué, une touche pourrait rester enfoncée."), true); }
        _materiel = true;
        // Réglages perdus mais clavier encore réservé : on reprend le sien.
        foreach (var r in PiloteClavier.Lister().Where(e => e is { Reservee: true, Present: true } && CleDe(e.Id) is null))
            if (Reglages.Actif == "") ChoisirClavier(r.Id, Reglages.ClavierPrincipal);
            else Inscrire(r.Id, PiloteClavier.NomUsb(r.Id) ?? "");
        ActualiserClavier();
        AccorderSuivi();
    }

    /// <summary>Ouvre une page de plagnito.com dans le navigateur, sans lui donner les droits de KeyBrad.</summary>
    public static void OuvrirPage(Uri page)
    {
        try { new LanceurWindows().Ouvrir(page.AbsoluteUri, ""); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
    }

    // ---------- Profils ----------

    public Profil ProfilActif
    {
        get => _profil;
        set
        {
            if (value is null || value == _profil) return;
            Moteur.LacherMaintiens();
            if (!_parKeyBrad) Fiche.ProfilAvant = ""; // choisi à la main : plus rien à rendre
            _profil = value;
            Reglages.ProfilActif = value.Id;
            Signaler();
            Signaler(nameof(ConsignePoser));
            ChargerProfil();
            Planifier();
        }
    }

    // ---------- Profil selon le jeu ----------

    private bool _parKeyBrad;
    /// <summary>Change de profil sans oublier celui à reprendre en quittant le jeu.</summary>
    private void MettreEnService(string id)
    {
        if (Profils.FirstOrDefault(p => p.Id == id) is not { } p) return;
        _parKeyBrad = true;
        try { ProfilActif = p; } finally { _parKeyBrad = false; }
    }

    private DispatcherTimer? _suivi;
    private string? _programmeVu, _programmeNouveau;
    private static readonly string Soi = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "KeyBrad";

    /// <summary>On ne regarde la fenêtre de devant que si un profil en dépend.</summary>
    private void AccorderSuivi()
    {
        if (!_materiel) return;
        var utile = Reglages.Claviers.Values.Any(f => f.ProfilAvant != "" || f.Profils.Any(p => p.Programmes.Count > 0));
        if (_suivi is null)
        {
            if (!utile) return;
            _suivi = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _suivi.Tick += (_, _) => SuivreProgramme(Logiciels.ProgrammeDevant());
        }
        if (_suivi.IsEnabled != utile) _suivi.IsEnabled = utile;
    }

    /// <summary>
    /// Ce programme est devant. KeyBrad lui-même ne compte pas : on peut régler le profil du jeu sans le quitter. Il faut
    /// être vu deux fois, sinon passer par Alt + Tab ferait changer de profil pour rien.
    /// </summary>
    internal void SuivreProgramme(string? programme)
    {
        if (programme is null || programme.Equals(Soi, StringComparison.OrdinalIgnoreCase)) return;
        if (programme == _programmeVu) { _programmeNouveau = null; return; }
        if (programme != _programmeNouveau) { _programmeNouveau = programme; return; }
        if (Verification is not null || _capture is not null) return;
        (_programmeVu, _programmeNouveau) = (programme, null);
        // Les autres claviers suivent aussi : ils auront le bon profil dès leur première touche.
        foreach (var f in Reglages.Claviers.Values)
        {
            if (ProfilAuto.Choisir(f, programme) is not { } id) continue;
            if (f != Fiche) { f.ProfilActif = id; Planifier(); continue; }
            MettreEnService(id);
            Dire("", TrF($"Profil « {_profil.Nom} »") + (_profil.Suit(programme) ? TrF($", avec {(_profil.Jeu == "" ? programme : _profil.Jeu)}.") : Tr(" repris.")), false);
        }
    }

    /// <summary>Lie un profil à des programmes, ou l'en délie. Un programme n'a qu'un profil par clavier : rend le nom de celui qui l'a perdu.</summary>
    public string? Lier(Profil p, IReadOnlyList<string> programmes, string jeu)
    {
        string? autre = null;
        foreach (var x in Profils.Where(x => x != p && programmes.Any(x.Suit)))
        {
            x.Programmes = [.. x.Programmes.Where(y => !programmes.Contains(y, StringComparer.OrdinalIgnoreCase))];
            autre ??= x.Nom;
        }
        p.Jeu = Presets.Couper(jeu, 60);
        p.Programmes = [.. programmes];
        _programmeVu = null;
        Planifier();
        return autre;
    }

    private void ChargerProfil()
    {
        foreach (var t in Touches) t.Affectation = _profil.Touches.GetValueOrDefault(t.Id);
        Selection = Selection; // rebranche l'éditeur sur le nouveau profil
        var sons = _profil.Touches.Values.SelectMany(a => a.Toutes).OfType<EtapeSon>().Select(s => s.Fichier).Where(f => f != "").Distinct().ToList();
        if (sons.Count > 0) _ = Task.Run(() => Mixeur.Preparer(sons));
    }

    /// <summary>Sortes d'actions proposées : celles de KeyBrad, puis une par logiciel connu.</summary>
    public IEnumerable<Famille> Familles => Famille.Toutes.Concat(Extensions.Toutes.Where(x => ExtensionsActives.Contains(x.Id)).Select(Famille.Pour)).Concat(Logiciels.Connus.Select(Famille.Pour));

    // ---------- Extensions ----------

    /// <summary>Lu depuis les fils du moteur : remplacé d'un bloc, jamais modifié.</summary>
    private volatile IReadOnlyDictionary<string, (int Port, string Secret)> _ouvertes = new Dictionary<string, (int, string)>();
    public PontExtensions Pont { get; }
    public IReadOnlyCollection<string> ExtensionsActives { get; private set; } = [];
    /// <summary>Derniers choix donnés par l'application, pour que la liste s'ouvre sans attendre.</summary>
    private readonly Dictionary<string, IReadOnlyList<string>> _choix = [];

    private void AccorderExtensions()
    {
        _ouvertes = Reglages.Extensions.Where(r => r.Value.Active && Extensions.Trouver(r.Key) is not null).ToDictionary(r => r.Key, r => (r.Value.Port, Secrets.Ouvrir(r.Value.Secret)));
        ExtensionsActives = [.. _ouvertes.Keys];
        _choix.Clear();
        Signaler(nameof(ExtensionsActives));
        Signaler(nameof(Familles));
        AccorderPlanche();
    }

    /// <param name="secret">null : garder celui d'avant.</param>
    public async Task RegleExtension(Extension x, bool active, int port, string? secret)
    {
        if (!Reglages.Extensions.TryGetValue(x.Id, out var r)) Reglages.Extensions[x.Id] = r = new();
        (r.Active, r.Port) = (active, port);
        if (secret is not null) r.Secret = Secrets.Fermer(secret);
        AccorderExtensions();
        Planifier();
        await Pont.Arreter(x.Id);
    }

    public IReadOnlyList<string> ChoixConnus(EtapeExtension e) => SonsDesProfils.Joue(e) ? Planche.Noms() : _choix.GetValueOrDefault(e.Extension + "|" + e.Commande, []);
    public async Task<IReadOnlyList<string>> Choix(EtapeExtension e)
    {
        // Les sons de la soundboard sont ici même : rien à demander.
        if (SonsDesProfils.Joue(e)) return Planche.Noms();
        var cle = e.Extension + "|" + e.Commande;
        return _choix[cle] = await Pont.Choix(e.Extension, e.Commande);
    }

    /// <summary>Des commandes sont arrivées : menus, dessins et éditeur se refont.</summary>
    private void LogicielsChanges()
    {
        Signaler(nameof(Familles));
        _jeuxVus.Clear();
        VersionJeu++;
        Signaler(nameof(VersionJeu));
        ChargerProfil();
        ActualiserJeu();
    }

    /// <summary>Avant la 0.19, Euro Truck était dans le programme : ses commandes reviennent avec son preset, une fois.</summary>
    public async Task ReprendreEuroTruck(Catalogue catalogue)
    {
        if (Reglages.EuroTruck != true) return;
        try
        {
            if (Logiciels.Trouver("ets2") is null)
                Logiciels.Installer((await catalogue.PrendrePreset("euro-truck-au-volant")).Logiciels?.Find(l => l.Id == "ets2") ?? throw new PresetInvalide(""));
            Reglages.EuroTruck = null;
            Planifier();
            Dire("", Tr("Les commandes d'Euro Truck Simulator 2 ont été reprises, vos touches n'ont pas changé."), false);
        }
        catch (Exception e) when (e is PresetInvalide or IOException or UnauthorizedAccessException)
        {
            Dire("", Tr("Les commandes d'Euro Truck Simulator 2 n'ont pas pu être téléchargées. PlagniDeck réessaiera à son prochain démarrage."), true);
        }
    }

    private List<EtapeJeu> CommandesDeJeu() =>
        [.. Profils.SelectMany(p => p.Touches.Values).SelectMany(a => a.Toutes).Concat(_edition?.Toutes ?? []).OfType<EtapeJeu>().Distinct()];

    /// <summary>Réserve une touche que le jeu pourra apprendre, la même pour une même commande dans tous les profils.</summary>
    public void Apprendre(EtapeJeu e, bool avecLettre)
    {
        if (Logiciels.Trouver(e.Jeu) is not { Lecteur: not null } x) return;
        var toutes = CommandesDeJeu();
        x.ChoisirApprentissage(e, toutes, avecLettre);
        foreach (var y in toutes.Where(y => y != e && y.Jeu == e.Jeu && y.Commande == e.Commande)) (y.ApprendreMods, y.ApprendreVk) = (e.ApprendreMods, e.ApprendreVk);
    }

    /// <summary>F13 à F24 d'abord pour les commandes que le jeu n'a sur aucune touche.</summary>
    private void ApprendreTout(Profil p)
    {
        var faites = CommandesDeJeu();
        foreach (var e in p.Touches.Values.SelectMany(a => a.Toutes).OfType<EtapeJeu>().OrderBy(e => Logiciels.Trouver(e.Jeu)?.ToucheDe(e.Commande) is not null))
        {
            if (Logiciels.Trouver(e.Jeu) is not { Lecteur: not null } x) continue;
            if (faites.Find(y => y.Jeu == e.Jeu && y.Commande == e.Commande) is { } deja) (e.ApprendreMods, e.ApprendreVk) = (deja.ApprendreMods, deja.ApprendreVk);
            else x.ChoisirApprentissage(e, faites, false);
            faites.Add(e);
        }
    }

    /// <summary>Change à chaque relecture des réglages d'un jeu : l'interface s'y accroche pour se redessiner.</summary>
    public int VersionJeu { get; private set; }
    private readonly Dictionary<string, FichierJeu?> _jeuxVus = [];
    public void ActualiserJeu()
    {
        var change = false;
        foreach (var x in Logiciels.Connus.Where(x => x.Lecteur is not null))
        {
            var f = x.Reglages(tout_de_suite: true);
            if (_jeuxVus.TryGetValue(x.Id, out var vu) && ReferenceEquals(f, vu)) continue;
            _jeuxVus[x.Id] = f;
            change = true;
        }
        if (!change) return;
        VersionJeu++;
        Signaler(nameof(VersionJeu));
    }

    public void AjouterProfil(string nom, Profil? modele = null)
    {
        var p = new Profil { Nom = nom };
        if (modele is not null) foreach (var (k, a) in modele.Touches) p.Touches[k] = Stockage.Copier(a);
        Reglages.Profils.Add(p);
        Profils.Add(p);
        ProfilActif = p;
        ModePlanche = false; // un nouveau profil se règle sur le clavier
    }

    /// <summary>Ajoute un profil tout prêt, sans toucher aux autres.</summary>
    public void AjouterProfilPret(Profil p)
    {
        ApprendreTout(p);
        var nom = p.Nom;
        for (var i = 2; Profils.Any(x => x.Nom == p.Nom); i++) p.Nom = $"{nom} ({i})";
        var avant = Reglages.ProfilActif;
        Reglages.Profils.Add(p);
        Profils.Add(p);
        ProfilActif = p;
        ModePlanche = false;
        // Montré pour être relu ; on reviendra au profil d'avant en quittant le jeu.
        if (p.Programmes.Count > 0) (Fiche.ProfilAvant, _programmeVu) = (avant, null);
        Planifier();
        ActualiserJeu();
    }

    /// <summary>Ce qu'envoient les AUTRES claviers reste à eux ; les autres profils de celui-ci ne servent pas en même temps.</summary>
    private IEnumerable<Profil> ProfilsDesAutres => Reglages.Claviers.Where(c => c.Key != Reglages.Actif).SelectMany(c => c.Value.Profils);

    public Dictionary<string, Affectation> TouchesEnPlusPossibles(bool pave) => TouchesEnPlus.Repartir(Plan, pave, TouchesEnPlus.Prises(ProfilsDesAutres));

    /// <summary>Le jeu refuse cette touche : en envoyer une autre, d'une autre sorte.</summary>
    public void ChangerToucheEnPlus(EtapeRaccourci r)
    {
        var echange = "";
        if (TouchesEnPlus.Autre(r.Vk, TouchesEnPlus.Prises(ProfilsDesAutres.Append(ProfilActif)), TouchesEnPlus.Prises([ProfilActif]).Overlaps(TouchesEnPlus.Pave)) is { } vk) r.Vk = vk;
        else if (TouchesEnPlus.Echange(r, ProfilActif, Plan) is { } x)
        {
            (r.Vk, x.Etape.Vk) = (x.Etape.Vk, r.Vk);
            var autre = Touches.First(t => t.Id == x.Id);
            autre.Rafraichir();
            echange = TrF($", échangée avec votre touche « {autre.Legende} »");
        }
        else { Dire("", Tr("Aucune autre touche à donner dans ce profil."), true); return; }
        Planifier();
        Dire("", TrF($"Cette touche envoie maintenant {r.Resume}{echange}. Dans le jeu, refaites le réglage."), false);
    }

    public void SupprimerProfil()
    {
        if (Profils.Count < 2) return;
        var p = _profil;
        ProfilActif = Profils.First(x => x != p);
        Profils.Remove(p);
        Reglages.Profils.Remove(p);
        Planifier();
    }

    // ---------- Clavier en service ----------

    public FicheClavier Fiche => Reglages.Fiche;
    public bool PlanChoisi => Fiche.Plan != "";

    /// <summary>Reprend la fiche de ce clavier, ou en ouvre une : chacun garde son plan, ses lettres, son relevé et ses actions.</summary>
    public void ChoisirClavier(string id, string principal, string? nom = null)
    {
        Reglages.ClavierPrincipal = principal;
        Activer(Inscrire(id, nom ?? PiloteClavier.NomUsb(id) ?? ""));
    }

    private string Inscrire(string id, string nom)
    {
        var cle = PiloteClavier.Cle(id, nom);
        if (!Reglages.Claviers.TryGetValue(cle, out var f))
        {
            // Les actions préparées à l'écran, avant tout choix, vont au premier clavier.
            if (Reglages.Actif != "" || !Reglages.Claviers.Remove("", out f)) f = new FicheClavier();
            (f.Nom, f.Releve, f.Ajoutees, f.Plan) = (nom, null, [], PiloteClavier.EstRaspberry(nom) ? PlanClavier.Raspberry(PiloteClavier.VarianteDepuisNom(nom)).Id : "");
            if (f.Plan == "" && f.Legendes == "AUTO") (f.Legendes, f.Plan) = (Disposition.ParDefaut, Disposition.PlanPour(Disposition.ParDefaut));
            Reglages.Claviers[cle] = f.Reparer();
        }
        f.Interface = id;
        Planifier();
        return cle;
    }

    private void Activer(string cle)
    {
        if (Reglages.Actif != cle)
        {
            Moteur.ToutRelacher();
            Selection = null;
            Reglages.Actif = cle;
            // Le premier clavier reprend les profils déjà montrés : vider la liste y perdrait l'onglet allumé.
            if (!Profils.SequenceEqual(Reglages.Profils))
            {
                Profils.Clear();
                foreach (var p in Reglages.Profils) Profils.Add(p);
            }
            _profil = Profils.First(p => p.Id == Reglages.ProfilActif);
            Signaler(nameof(ProfilActif));
            DessinerPlan();
            Planifier();
        }
        ActualiserClavier();
    }

    /// <summary>Claviers déjà choisis, celui en service compris. Le clavier à l'écran, sans nom, n'en est pas un.</summary>
    public IEnumerable<KeyValuePair<string, FicheClavier>> Claviers => Reglages.Claviers.Where(c => c.Key != "");
    private string? CleDe(string id) => Claviers.Where(c => c.Value.Interface.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(c => c.Key).FirstOrDefault();

    /// <summary>Passe à un autre clavier connu. Refusé pendant une vérification, qui porte sur celui en service.</summary>
    public bool PasserA(string cle)
    {
        if (Verification is not null || !Reglages.Claviers.ContainsKey(cle)) return false;
        Activer(cle);
        return true;
    }

    public void RenommerClavier(string surnom)
    {
        Fiche.Surnom = surnom.Trim() == Fiche.Nom ? "" : surnom.Trim();
        Planifier();
        ActualiserClavier();
    }

    /// <summary>Ce clavier est branché et ne sert qu'à KeyBrad : l'oublier le laisserait muet.</summary>
    public bool ARendreAvant(FicheClavier f) => LireClavier(f.Interface) is { Present: true, Reservee: true };
    public bool ResteReserve(FicheClavier f) => LireClavier(f.Interface) is { Reservee: true };

    /// <summary>Oublie un clavier, ses profils et ses réglages. Faux s'il faut d'abord le rendre à Windows, ou finir la vérification.</summary>
    public bool SupprimerClavier(string cle)
    {
        if (cle == "" || Verification is not null || !Reglages.Claviers.TryGetValue(cle, out var f) || ARendreAvant(f)) return false;
        if (cle == Reglages.Actif)
        {
            // Plus aucun clavier : on retrouve celui à l'écran, comme au premier lancement.
            var autre = Claviers.Where(c => c.Key != cle).OrderByDescending(c => LireClavier(c.Value.Interface) is { Present: true }).Select(c => c.Key).FirstOrDefault() ?? "";
            if (autre == "") Reglages.Claviers[""] = new FicheClavier { Plan = PlanClavier.Compact.Id }.Reparer();
            Activer(autre);
        }
        Reglages.Claviers.Remove(cle);
        Planifier();
        ActualiserClavier();
        return true;
    }

    /// <summary>Forme de chaque clavier, celui en service d'abord, pour la page du site.</summary>
    public string FormesDesClaviers() => FormesClaviers.Ecrire(Claviers.Select(c => c.Value).OrderByDescending(f => f == Fiche),
        f => f.Legendes != "AUTO" ? f.Legendes : PiloteClavier.VarianteDepuisNom(f.Nom) ?? Disposition.ParDefaut);

    public string EtatDe(FicheClavier f) => LireClavier(f.Interface) switch
    {
        not { Present: true } => Tr("débranché"),
        { Reservee: true } => Tr("réservé"),
        _ => f.ModeEssai ? Tr("mode essai") : Tr("branché, pas réservé"),
    };

    /// <summary>
    /// Une touche d'un autre clavier connu le met en service : il suffit de s'en servir pour en changer.
    /// Pas pendant une vérification ni devant une fenêtre ouverte, qui parlent du clavier en service.
    /// </summary>
    internal void RecevoirDe(string id, byte usage, bool enfonce)
    {
        if (_capture is { } c)
        {
            DernierAppui = Environment.TickCount64;
            if (id.Equals(Reglages.Clavier, StringComparison.OrdinalIgnoreCase)) c(usage, enfonce);
            return;
        }
        if (!id.Equals(Reglages.Clavier, StringComparison.OrdinalIgnoreCase))
        {
            if (!enfonce || System.Windows.Interop.ComponentDispatcher.IsThreadModal || CleDe(id) is not { } cle || !PasserA(cle)) return;
            Dire("", TrF($"Clavier en service : {Fiche.NomAffiche}."), false);
        }
        RecevoirDuClavier(usage, enfonce);
    }

    private readonly Dictionary<string, SourceWinUsb> _sources = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _materiel;

    /// <summary>Un lecteur par clavier connu : il attend que le sien soit réservé et branché.</summary>
    private void AccorderLecteurs()
    {
        if (!_materiel) return;
        var voulus = Claviers.Select(c => c.Value.Interface).Where(PiloteClavier.EstAutorise).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var id in _sources.Keys.Where(i => !voulus.Contains(i)).ToList()) { _sources.Remove(id, out var s); s!.Dispose(); }
        foreach (var id in voulus.Where(i => !_sources.ContainsKey(i)))
        {
            var s = _sources[id] = new SourceWinUsb { Cible = id };
            s.Touche += (u, b) => _ui.BeginInvoke(DispatcherPriority.Send, () => RecevoirDe(id, u, b));
            s.Connexion += ok =>
            {
                var actif = id.Equals(Reglages.Clavier, StringComparison.OrdinalIgnoreCase);
                if (!ok && actif) Moteur.ToutRelacher(); // sur le fil de lecture, sans attendre l'interface
                _ui.BeginInvoke(() => { if (!ok && actif) EteindreTouches(); ActualiserClavier(); });
            };
        }
    }

    /// <summary>Changer de plan garde les actions, mais le relevé des touches est à refaire.</summary>
    public void ChoisirPlan(string id)
    {
        if (Fiche.Plan == id || Fiche.PlanNomme(id) is null) return;
        Moteur.ToutRelacher();
        (Fiche.Plan, Fiche.Releve, Fiche.Ajoutees, Fiche.Codes) = (id, null, [], []);
        DessinerPlan();
        Planifier();
        ActualiserClavier();
    }

    /// <summary>Le clavier vient d'être dessiné par l'utilisateur. Les touches enfoncées pour le faire sont déjà vérifiées.</summary>
    public void PoserDessin(DessinClavier d, IReadOnlySet<byte> vus, IReadOnlyDictionary<string, string> etiquettes)
    {
        Moteur.ToutRelacher();
        var plan = PlanClavier.Dessine(d);
        var connues = Fiche.Plan == PlanClavier.IdPersonnel ? Fiche.Releve?.Vues ?? [] : [];
        var vues = plan.Touches.Where(t => !t.Muette && (vus.Contains(t.Usage) || connues.Contains(t.Id))).Select(t => t.Id).ToList();
        (Fiche.Plan, Fiche.Dessin, Fiche.Ajoutees, Fiche.Codes) = (PlanClavier.IdPersonnel, d, [], []);
        Fiche.Releve = new() { Date = DateTime.Now, Vues = vues, Terminee = plan.Touches.Count(t => !t.Muette) == vues.Count };
        Fiche.Etiquettes = etiquettes.Where(e => e.Value != "" && (!DessinClavier.EstSansCode(e.Key) || plan.Touche(e.Key) is not null)).ToDictionary();
        DessinerPlan();
        Planifier();
        ActualiserClavier();
    }

    private Action<byte, bool>? _capture;

    /// <summary>Pendant le dessin d'un clavier, ses touches vont à la fenêtre de dessin et ne déclenchent rien.</summary>
    public void Capturer(Action<byte, bool>? vers)
    {
        Moteur.ToutRelacher();
        _capture = vers;
        ActualiserClavier();
    }

    private void DessinerPlan()
    {
        Selection = null;
        Plan = (Fiche.PlanNomme(Fiche.Plan) ?? PlanClavier.Complet).Avec(Fiche.Ajoutees, Fiche.Codes);
        Fiche.Rattacher(Plan);
        Touches = [.. Plan.Touches.Select(t => new ToucheVue(t))];
        ActualiserLegendes();
        MarquerAbsentes();
        ChargerProfil();
        Signaler(nameof(Plan));
        Signaler(nameof(Touches));
    }

    private void MarquerAbsentes() { foreach (var t in Touches) t.Absente = Verification is null && Fiche.Releve?.Passees.Contains(t.Id) == true; }

    // ---------- Touche en cours de réglage ----------

    public ToucheVue? Selection
    {
        get => _selection;
        set
        {
            if (value is { Active: false } || value is not null && ModePlanche) return; // la bulle se pose à côté d'une touche visible
            if (_selection is not null) _selection.Selectionnee = false;
            Debrancher();
            if (_selection?.Id != value?.Id) _geste = Gestes[0];
            _selection = value;
            if (value is not null)
            {
                value.Selectionnee = true;
                Brancher(_profil.Touches.GetValueOrDefault(value.Id) ?? new Affectation());
            }
            Signaler();
            Signaler(nameof(Edition));
            SignalerGeste();
        }
    }

    public Affectation? Edition => _edition;

    /// <summary>Les trois façons d'appuyer, en onglets ; chacune a ses actions.</summary>
    public IReadOnlyList<GesteVue> Gestes { get; } = [new(Geste.Court, Tr("Appui court")), new(Geste.Long, Tr("Appui long")), new(Geste.Double, Tr("Double appui"))];
    private GesteVue? _geste;
    public GesteVue GesteChoisi { get => _geste ??= Gestes[0]; set { if (value is not null && Poser(ref _geste, value)) SignalerGeste(); } }
    /// <summary>Actions de l'appui choisi.</summary>
    public ObservableCollection<Etape>? Etapes => _edition?.Pour(GesteChoisi.Geste);
    public bool SansEtape => Etapes is { Count: 0 };
    public string AideGeste => GesteChoisi.Geste switch
    {
        Geste.Long => Tr("Se lance si vous gardez la touche enfoncée une demi-seconde."),
        Geste.Double => Tr("Se lance si vous appuyez deux fois de suite. L'appui court attend alors un instant avant d'agir."),
        _ => _edition is { AvecGestes: true } ? Tr("Se lance quand vous relâchez la touche, car elle a aussi un autre appui.") : "",
    };

    private void SignalerGeste()
    {
        foreach (var g in Gestes) g.Garni = _edition?.Pour(g.Geste).Count > 0;
        Signaler(nameof(GesteChoisi));
        Signaler(nameof(Etapes));
        Signaler(nameof(SansEtape));
        Signaler(nameof(AideGeste));
    }

    private void Brancher(Affectation a)
    {
        _edition = a;
        a.PropertyChanged += Change;
        foreach (var l in a.Listes) l.CollectionChanged += EtapesChangent;
        foreach (var e in a.Toutes) e.PropertyChanged += Change;
    }

    private void Debrancher()
    {
        if (_edition is null) return;
        _edition.PropertyChanged -= Change;
        foreach (var l in _edition.Listes) l.CollectionChanged -= EtapesChangent;
        foreach (var e in _edition.Toutes) e.PropertyChanged -= Change;
        _edition = null;
    }

    private void EtapesChangent(object? s, NotifyCollectionChangedEventArgs e)
    {
        foreach (Etape x in e.OldItems ?? Array.Empty<Etape>()) x.PropertyChanged -= Change;
        foreach (Etape x in e.NewItems ?? Array.Empty<Etape>()) { x.PropertyChanged -= Change; x.PropertyChanged += Change; }
        SignalerGeste();
        Change(s, null);
    }

    private void Change(object? s, PropertyChangedEventArgs? e)
    {
        if (_edition is null || _selection is null) return;
        if (_edition.EstVide) _profil.Touches.Remove(_selection.Id);
        else _profil.Touches[_selection.Id] = _edition;
        _selection.Affectation = _edition;
        Planifier();
    }

    // ---------- Copier, coller, vider, annuler ----------

    private Affectation? _copie;
    private (Profil Profil, string Touche, Affectation? Avant)? _retour;
    public bool PeutColler => _copie is not null;

    public void CopierTouche()
    {
        if (_selection is null || _edition is null or { EstVide: true }) return;
        _copie = Stockage.Copier(_edition);
        Signaler(nameof(PeutColler));
        Dire(_selection.Legende, Tr("Touche copiée."), false);
    }

    public void CollerTouche()
    {
        if (_selection is null || _copie is null) return;
        Remplacer(Stockage.Copier(_copie));
        Dire(_selection.Legende, Tr("Touche collée. Ctrl + Z pour revenir."), false);
    }

    public void ViderTouche()
    {
        if (_selection is null || _edition is null or { EstVide: true }) return;
        Remplacer(null);
        Dire(_selection.Legende, Tr("Touche vidée. Ctrl + Z pour revenir."), false);
    }

    private void Remplacer(Affectation? a)
    {
        var t = _selection!;
        _retour = (_profil, t.Id, _profil.Touches.GetValueOrDefault(t.Id));
        PoserAffectation(t, a);
    }

    private void PoserAffectation(ToucheVue t, Affectation? a)
    {
        if (a is null) _profil.Touches.Remove(t.Id); else _profil.Touches[t.Id] = a;
        t.Affectation = a;
        Selection = t;
        Planifier();
    }

    public void Annuler()
    {
        if (_retour is not { } r || !Profils.Contains(r.Profil)) return;
        _retour = null;
        ModePlanche = false;
        ProfilActif = r.Profil;
        var t = Touches.First(x => x.Id == r.Touche);
        PoserAffectation(t, r.Avant);
        Dire(t.Legende, Tr("Touche remise comme avant."), false);
    }

    public async Task Essayer(TimeSpan delai)
    {
        if (_selection is not { } t || Etapes is not { Count: > 0 } l) return;
        var a = new Affectation { Etapes = [.. l] }; // l'appui montré, tout de suite
        for (var s = (int)delai.TotalSeconds; s > 0; s--)
        {
            Dire(t.Legende, TrF($"Envoi dans {s} s : placez-vous dans l'autre fenêtre."), false);
            await Task.Delay(1000);
        }
        t.Enfoncee = true;
        await Moteur.Essayer(t.Id, a, t.Legende);
        await Task.Delay(90);
        t.Enfoncee = false;
    }

    // ---------- Touches du vrai clavier ----------

    /// <summary>Un clavier jamais vérifié ne déclenche rien : on ne sait pas encore ce qu'il envoie.</summary>
    private void RecevoirDuClavier(byte usage, bool enfonce)
    {
        if (Verification is null && VerificationRequise)
        {
            if (enfonce) Dire("", Tr("Les touches de ce clavier n'ont pas encore été vérifiées : cliquez sur « Configurer le clavier », en haut."), true);
            return;
        }
        Recevoir(usage, enfonce);
    }

    internal void Recevoir(byte usage, bool enfonce)
    {
        DernierAppui = Environment.TickCount64;
        if (Verification is { } v)
        {
            v.Noter(usage, enfonce);
            // Comparer le contenu : le dessin a son propre exemplaire du plan, et le refaire à chaque frappe est lent.
            if (!v.Plan.Ajoutees.SequenceEqual(Plan.Ajoutees))
            {
                Fiche.Ajoutees = [.. v.Plan.Ajoutees];
                DessinerPlan();
                Planifier();
            }
            if (Plan.DepuisUsage(usage) is { } q) Touches.First(x => x.Id == q.Id).Enfoncee = enfonce;
            MontrerVerification();
            return;
        }
        if (Plan.DepuisUsage(usage) is null && enfonce && PlanClavier.EstTouche(usage))
        {
            Fiche.Ajoutees.Add(usage);
            DessinerPlan();
            Planifier();
            if (Devant) Selection = Touches.First(x => x.Physique.Usage == usage);
            Dire("", Tr("Nouvelle touche détectée et ajoutée au dessin. Cliquez sur son étiquette pour écrire ce qu'elle porte."), false);
        }
        if (Plan.DepuisUsage(usage) is not { } p) return;
        var t = Touches.First(x => x.Id == p.Id);
        t.Enfoncee = enfonce;
        if (!enfonce) { Moteur.Relacher(t.Id); return; }
        if (RecevoirPlanche(t)) return;
        if (Devant && !Reglages.AgirDevant)
        {
            // Une fenêtre ouverte parle de la touche choisie : ne pas en changer dessous.
            if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
            if (Selection != t) Selection = t;
            if (JoueUnSon(t)) { Moteur.Enfoncer(t.Id, t.Affectation, t.Legende); return; }
            if (t.Garnie && !ModePlanche) Dire(t.Legende, Tr("Touche choisie. Elle agira dès que vous serez dans une autre fenêtre."), false);
            return;
        }
        Moteur.Enfoncer(t.Id, t.Affectation, t.Legende);
    }

    public Verification? Verification { get; private set; }

    /// <summary>Le clavier est réservé et KeyBrad le lit en ce moment.</summary>
    public bool ClavierLu => _sources.GetValueOrDefault(Reglages.Clavier)?.Connecte == true;

    /// <summary>Faite une fois par modèle ; les touches mises de côté en mode essai restent dues une fois réservé.</summary>
    public bool VerificationFaite(bool reserve) =>
        Fiche.Releve is { Terminee: true } r && (!reserve || r.ARevoir.Count == 0);

    public bool VerificationRequise => (ClavierLu || Reglages.ModeEssai) && !VerificationFaite(ClavierLu);

    /// <param name="refaire">Repartir de zéro au lieu de reprendre le relevé existant.</param>
    public void CommencerVerification(bool refaire)
    {
        Moteur.ToutRelacher();
        EteindreTouches();
        Selection = null;
        foreach (var t in Touches) t.Absente = false;
        Verification = new Verification(Plan, Variante, ClavierLu, refaire ? null : Fiche.Releve, planSur: PiloteClavier.EstRaspberry(Fiche.Nom), etiquette: id => Fiche.Etiquettes.GetValueOrDefault(id));
        MontrerVerification();
        Signaler(nameof(Verification));
        ActualiserClavier();
    }

    public void PasserTouche(string? id)
    {
        if (id is null || Verification is null) return;
        Verification.Passer(id);
        MontrerVerification();
    }

    public void PasserLeReste() { Verification?.PasserLeReste(); MontrerVerification(); }

    private void MontrerVerification()
    {
        foreach (var t in Touches) t.Verif = Verification is null || !t.Active ? EtatVerif.Aucun : Verification.Etat(t.Id);
    }

    public void FinirVerification()
    {
        if (Verification is not { } v) return;
        // Une reprise abandonnée en route n'efface pas une vérification déjà terminée.
        if (v.Terminee || Fiche.Releve is not { Terminee: true })
        {
            Fiche.Releve = v.Enregistrer();
            Planifier();
        }
        Verification = null;
        EteindreTouches();
        MontrerVerification();
        MarquerAbsentes();
        Signaler(nameof(Verification));
        ActualiserClavier();
    }

    private void EteindreTouches() { foreach (var t in Touches) t.Enfoncee = false; }

    public Voyant Voyant { get; private set; }
    public string EtatClavier { get; private set; } = Tr("Clavier à l'écran seulement");
    public bool ClavierReserve { get; private set; }

    /// <summary>Relit l'état réel dans Windows plutôt que de croire ce qu'on vient de demander.</summary>
    public void ActualiserClavier()
    {
        AccorderLecteurs();
        bool Normal(FicheClavier f) => f.Interface != "" && LireClavier(f.Interface) is { Present: true, Normale: true };
        var reserves = PiloteClavier.Lister().Where(e => e.Reservee).Select(e => e.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ClavierReserve = reserves.Contains(Reglages.Clavier);
        var normal = Normal(Fiche);
        var enEssai = Reglages.Claviers.Values.Where(f => f.ModeEssai && f.Interface != "" && !reserves.Contains(f.Interface)).ToList();
        Guetter(!_essaiSuspendu && enEssai.Any(f => !Normal(f)));
        var essai = ((Reglages.ModeEssai || Verification is not null) && PlanChoisi || _capture is not null) && normal && !_essaiSuspendu;
        var ecouter = essai || !_essaiSuspendu && enEssai.Any(f => f.Plan != "" && Normal(f));
        if (ecouter && _raw is null && _materiel)
        {
            _raw = new SourceRaw();
            _raw.Debranche += i =>
            {
                var actif = i == Reglages.Clavier;
                if (actif) Moteur.ToutRelacher();
                _ui.BeginInvoke(() => { if (actif) EteindreTouches(); ActualiserClavier(); });
            };
            _raw.Frappe += f => _ui.BeginInvoke(DispatcherPriority.Send, () =>
            {
                if (_capture is not null) { if (Devant) RecevoirDe(f.Interface, f.Usage, f.Enfonce); }
                else if (f.Interface == Reglages.Clavier) { if (Verification is null ? Reglages.ModeEssai : Devant) RecevoirDuClavier(f.Usage, f.Enfonce); }
                else if (CleDe(f.Interface) is { } cle && Reglages.Claviers[cle] is { ModeEssai: true, Plan: not "" }) RecevoirDe(f.Interface, f.Usage, f.Enfonce);
            });
        }
        else if (!ecouter && _raw is not null)
        {
            _raw.Dispose();
            _raw = null;
            Moteur.ToutRelacher();
            EteindreTouches();
        }
        (Voyant, EtatClavier) = Verification is not null ? (Voyant.Essai, Tr("Vérification des touches"))
            : Reglages.Clavier != "" && !PlanChoisi ? (Voyant.Alerte, Tr("Plan du clavier à choisir"))
            : VerificationRequise && (ClavierLu || essai) ? (Voyant.Alerte, Tr("Touches à vérifier"))
            : ClavierLu ? (Voyant.Reserve, Tr("Clavier réservé à PlagniDeck"))
            : ClavierReserve ? (Voyant.Alerte, Tr("Clavier réservé, mais débranché"))
            : essai ? (Voyant.Essai, Tr("Mode essai : Windows reçoit aussi les touches"))
            : Reglages.Clavier != "" ? (Voyant.Eteint, normal ? Tr("Clavier choisi, pas encore réservé") : Tr("Clavier choisi, débranché"))
            : (Voyant.Eteint, Tr("Aucun clavier choisi"));
        Signaler(nameof(Voyant));
        Signaler(nameof(EtatClavier));
        Signaler(nameof(ClavierReserve));
        Signaler(nameof(NomClavier));
        // Tant que le clavier ne sert à rien, dire quoi faire, et où.
        ResteAFaire = Verification is not null || _capture is not null ? ""
            : Reglages.Clavier == "" ? Tr("Première étape : dites à PlagniDeck quel clavier servira de pavé d'actions.")
            : !PlanChoisi ? Tr("Il reste à choisir la forme de ce clavier.")
            : VerificationRequise && (ClavierLu || essai) ? Tr("Il reste à vérifier les touches de ce clavier, une seule fois.")
            : !ClavierReserve && !Reglages.ModeEssai && normal ? Tr("Ce clavier est choisi, mais ses touches ne déclenchent encore rien : réservez-le à PlagniDeck, ou passez en mode essai.")
            : "";
        Signaler(nameof(ResteAFaire));
    }

    /// <summary>Prochaine étape de la configuration du clavier ; vide quand il est en service.</summary>
    public string ResteAFaire { get; private set; } = "";

    /// <summary>Nom du clavier en service ; vide avant tout choix.</summary>
    public string NomClavier => Reglages.Actif == "" ? "" : Fiche.NomAffiche;

    /// <summary>Réglable pour les essais.</summary>
    internal Func<string, EtatInterface?> LireClavier { get; set; } = PiloteClavier.Lire;

    /// <summary>
    /// Mode essai, clavier pas encore branché (démarrage de Windows) ou débranché : on regarde de temps
    /// en temps s'il est là, sans rien dire. Le clavier réservé, lui, est guetté par <see cref="SourceWinUsb"/>.
    /// </summary>
    private void Guetter(bool oui)
    {
        if (_guet is null)
        {
            if (!oui) return;
            _guet = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _guet.Tick += (_, _) => { if (Reglages.Claviers.Values.Any(f => f.ModeEssai && LireClavier(f.Interface) is { Present: true, Normale: true })) ActualiserClavier(); };
        }
        if (_guet.IsEnabled != oui) _guet.IsEnabled = oui;
    }
    private DispatcherTimer? _guet;

    /// <summary>Lancement avec Windows ; remplaçable pour les essais et les images.</summary>
    public Demarrage Demarrage { get; set; } = new();

    private bool _essaiSuspendu;
    /// <summary>Windows n'admet qu'une écoute Raw Input par application : le choix du clavier prend la place.</summary>
    public void SuspendreEssai(bool oui) { _essaiSuspendu = oui; ActualiserClavier(); }

    /// <summary>Langue que le clavier annonce lui-même ; <c>null</c> pour la plupart des modèles.</summary>
    public string? VarianteLue => Reglages.Actif == "" ? PiloteClavier.VarianteBranchee() : PiloteClavier.VarianteDepuisNom(Fiche.Nom);

    /// <summary>Lettres à dessiner ; à défaut de clavier reconnu, AZERTY.</summary>
    public string Variante => Reglages.Legendes != "AUTO" ? Reglages.Legendes : VarianteLue ?? Disposition.ParDefaut;

    public void ActualiserLegendes()
    {
        var v = Variante;
        foreach (var t in Touches) t.Legende = Fiche.Etiquettes.GetValueOrDefault(t.Id) ?? Disposition.Legende(t.Id, v);
        LegendesPlanche();
        Signaler(nameof(ANommer));
    }

    // ---------- Touches imprévues et étiquettes ----------

    /// <summary>Première touche ajoutée au dessin qui attend encore un nom.</summary>
    public ToucheVue? ANommer => Touches.FirstOrDefault(t => EstAjoutee(t) && !Fiche.Etiquettes.ContainsKey(t.Id));
    public bool EstAjoutee(ToucheVue t) => Plan.Ajoutees.Contains(t.Physique.Usage);

    /// <summary>Touches dessinées qui n'ont pas répondu : l'une d'elles est peut-être la touche imprévue.</summary>
    public IReadOnlyList<ToucheVue> SansReponse() => [.. Touches.Where(t => t.Active && !EstAjoutee(t)
        && !(Verification?.EstVue(t.Id) ?? Fiche.Releve?.Vues.Contains(t.Id) == true))];

    /// <summary>Écrit ce qui est imprimé sur une touche ; vide = revenir à la légende du plan.</summary>
    public void Etiqueter(string id, string texte)
    {
        texte = texte.Trim();
        if (texte == "" || texte == Disposition.Legende(id, Variante) && !id.StartsWith('X')) Fiche.Etiquettes.Remove(id);
        else Fiche.Etiquettes[id] = texte;
        ActualiserLegendes();
        Verification?.Relire();
        Planifier();
    }

    /// <summary>La touche imprévue est en fait une touche dessinée, qui s'annonce avec un autre code.</summary>
    public void Associer(string ajoutee, string touche)
    {
        if (Touches.FirstOrDefault(t => t.Id == ajoutee) is not { } t || !EstAjoutee(t) || Plan.Touche(touche) is null) return;
        Fiche.Codes[t.Physique.Usage] = touche;
        Fiche.Releve?.Vues.Add(touche);
        DessinerPlan();
        Verification?.Changer(Plan, ajoutee, touche);
        MontrerVerification();
        Planifier();
    }

    // ---------- Journal et sauvegarde ----------

    public string Message => _message;
    public string MessageTouche => _messageTouche;
    public bool MessageErreur => _messageErreur;

    public void Dire(string touche, string texte, bool erreur)
    {
        (_messageTouche, _message, _messageErreur) = (touche, texte, erreur);
        Signaler(nameof(MessageTouche));
        Signaler(nameof(Message));
        Signaler(nameof(MessageErreur));
    }

    public void Planifier()
    {
        _sauvegarde.Stop();
        _sauvegarde.Start();
        AccorderSuivi();
        if (!PlancheActive) return;
        LegendesPlanche(); // une touche a pu gagner ou perdre un son
        ActualiserSons();
    }

    public void EnregistrerMaintenant() { if (_sauvegarde.IsEnabled) Enregistrer(); }

    private void Enregistrer()
    {
        _sauvegarde.Stop();
        try { _stockage.Ecrire(Reglages); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dire("", Tr("Réglages non enregistrés : ") + e.Message, true); }
    }

    public void Dispose()
    {
        if (_sauvegarde.IsEnabled) Enregistrer();
        Maj?.Dispose();
        _guet?.Stop();
        _raw?.Dispose();
        foreach (var s in _sources.Values) s.Dispose();
        Moteur.Dispose();
        FermerPlanche();
        Pont.Dispose();
        _gardien?.Dispose(); // il s'arrête seul dès que ce processus se termine
    }
}
