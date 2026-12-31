using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace KeyBrad.Core;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Poser<T>(ref T champ, T valeur, [CallerMemberName] string? nom = null)
    {
        if (EqualityComparer<T>.Default.Equals(champ, valeur)) return false;
        champ = valeur;
        Signaler(nom);
        return true;
    }

    protected void Signaler([CallerMemberName] string? nom = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nom));
}

[Flags]
public enum Modificateurs { Aucun = 0, Ctrl = 1, Alt = 2, Maj = 4, Win = 8 }

public enum CommandeMedia { LecturePause, Suivant, Precedent, Stop, VolumePlus, VolumeMoins, Muet }

public enum ModeSon { Recommencer, Superposer, MarcheArret }

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(EtapeRaccourci), "raccourci")]
[JsonDerivedType(typeof(EtapeTexte), "texte")]
[JsonDerivedType(typeof(EtapeImage), "image")]
[JsonDerivedType(typeof(EtapeSon), "son")]
[JsonDerivedType(typeof(EtapeOuvrir), "ouvrir")]
[JsonDerivedType(typeof(EtapeCommande), "commande")]
[JsonDerivedType(typeof(EtapeJeu), "jeu")]
[JsonDerivedType(typeof(EtapeExtension), "extension")]
[JsonDerivedType(typeof(EtapeMedia), "media")]
[JsonDerivedType(typeof(EtapePause), "pause")]
[JsonDerivedType(typeof(EtapeProfil), "profil")]
[JsonDerivedType(typeof(EtapeSilence), "silence")]
[JsonDerivedType(typeof(EtapeAntiseche), "antiseche")]
public abstract class Etape : Observable
{
    /// <summary>Phrase courte pour le journal et les infobulles.</summary>
    [JsonIgnore] public abstract string Resume { get; }
}

public sealed class EtapeRaccourci : Etape
{
    private Modificateurs _mods;
    private ushort _vk;
    private ushort[] _suite = [];
    private bool _maintenir;

    public Modificateurs Mods
    {
        get => _mods;
        set
        {
            if (!Poser(ref _mods, value)) return;
            Signaler(nameof(Ctrl)); Signaler(nameof(Alt)); Signaler(nameof(Maj)); Signaler(nameof(Win));
            Signaler(nameof(Resume)); Signaler(nameof(EnPlus));
        }
    }

    /// <summary>Code de touche virtuelle Windows ; 0 = pas encore choisi.</summary>
    public ushort Vk { get => _vk; set { if (Poser(ref _vk, value)) { Signaler(nameof(Resume)); Signaler(nameof(VkListe)); Signaler(nameof(EnPlus)); } } }

    /// <summary>Autres touches enfoncées après la première, dans l'ordre : « Maj + D + F ».</summary>
    public ushort[] Suite { get => _suite; set { _suite = value ?? []; Signaler(); Signaler(nameof(Resume)); Signaler(nameof(EnPlus)); } }

    /// <summary>La touche choisie dans la liste remplace tout le reste du raccourci.</summary>
    [JsonIgnore] public ushort VkListe { get => Vk; set { if (value == Vk) return; Suite = []; Vk = value; } }

    /// <summary>Vrai : la touche simulée reste enfoncée tant que celle du pavé l'est.</summary>
    public bool Maintenir { get => _maintenir; set { if (Poser(ref _maintenir, value)) Signaler(nameof(EnPlus)); } }

    /// <summary>Une touche tenue que le clavier habituel n'a pas : faite pour un jeu, qui peut la refuser.</summary>
    [JsonIgnore] public bool EnPlus => Maintenir && Mods == 0 && Suite.Length == 0 && TouchesEnPlus.En(Vk);

    [JsonIgnore] public bool Ctrl { get => Mods.HasFlag(Modificateurs.Ctrl); set => Basculer(Modificateurs.Ctrl, value); }
    [JsonIgnore] public bool Alt { get => Mods.HasFlag(Modificateurs.Alt); set => Basculer(Modificateurs.Alt, value); }
    [JsonIgnore] public bool Maj { get => Mods.HasFlag(Modificateurs.Maj); set => Basculer(Modificateurs.Maj, value); }
    [JsonIgnore] public bool Win { get => Mods.HasFlag(Modificateurs.Win); set => Basculer(Modificateurs.Win, value); }

    private void Basculer(Modificateurs m, bool v) => Mods = v ? Mods | m : Mods & ~m;

    public override string Resume => Vk == 0 && Mods == 0 ? Tr("Raccourci à choisir") : TouchesWindows.Decrire(Mods, Vk, Suite);
}

/// <summary>Une suite de lettres écrite d'un coup. Enregistrée en clair : pas pour un mot de passe.</summary>
public sealed class EtapeTexte : Etape
{
    private string _texte = "";
    private bool _valider;
    public string Texte { get => _texte; set { if (Poser(ref _texte, value ?? "")) Signaler(nameof(Resume)); } }
    /// <summary>Finir par Entrée, pour envoyer un message.</summary>
    public bool Valider { get => _valider; set => Poser(ref _valider, value); }
    public override string Resume
    {
        get
        {
            var t = Texte.ReplaceLineEndings(" ").Trim();
            return Texte == "" ? Tr("Texte à écrire") : TrF($"Écrire « {(t.Length > 40 ? t[..40] + "…" : t)} »");
        }
    }
}

/// <summary>Colle un fichier image là où l'on écrit, comme un fichier joint.</summary>
public sealed class EtapeImage : Etape
{
    private string _fichier = "";
    private bool _valider = true;
    public string Fichier { get => _fichier; set { if (Poser(ref _fichier, value ?? "")) Signaler(nameof(Resume)); } }
    /// <summary>Finir par Entrée ; sinon l'image attend dans le message.</summary>
    public bool Valider { get => _valider; set => Poser(ref _valider, value); }
    public override string Resume => Fichier == "" ? Tr("Image à choisir") : TrF($"Image « {Path.GetFileNameWithoutExtension(Fichier)} »");
}

public sealed class EtapeSon : Etape
{
    private string _fichier = "";
    private int _volume = 80;
    private ModeSon _mode = ModeSon.Recommencer;

    public string Fichier { get => _fichier; set { if (Poser(ref _fichier, value ?? "")) Signaler(nameof(Resume)); } }
    public int Volume { get => _volume; set => Poser(ref _volume, Math.Clamp(value, 0, 100)); }
    public ModeSon Mode { get => _mode; set => Poser(ref _mode, value); }

    public override string Resume => Fichier == "" ? Tr("Son à choisir") : TrF($"Son « {Path.GetFileNameWithoutExtension(Fichier)} »");
}

public sealed class EtapeOuvrir : Etape
{
    private string _cible = "";
    private string _arguments = "";

    public string Cible { get => _cible; set { if (Poser(ref _cible, value ?? "")) { Signaler(nameof(Resume)); Signaler(nameof(EstProgramme)); } } }
    /// <summary>Un programme accepte des arguments ; un site ou un document, non.</summary>
    [JsonIgnore] public bool EstProgramme => Cible.Trim().Trim('"').EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    public string Arguments { get => _arguments; set => Poser(ref _arguments, value ?? ""); }

    public override string Resume => Cible == "" ? Tr("Cible à choisir") : Tr("Ouvrir ") + Ouverture.NomCourt(Cible);
}

public sealed class EtapeCommande : Etape
{
    private string _ligne = "";
    private bool _montrer;
    public string Ligne { get => _ligne; set { if (Poser(ref _ligne, value ?? "")) Signaler(nameof(Resume)); } }
    /// <summary>Ouvrir une fenêtre de terminal qui reste affichée, pour lire le résultat.</summary>
    public bool Montrer { get => _montrer; set => Poser(ref _montrer, value); }
    public override string Resume => Ligne.Trim() == "" ? Tr("Commande à écrire") : TrF($"Commande « {(Ligne.Length > 40 ? Ligne[..40] + "…" : Ligne)} »");
}

/// <summary>
/// Commande d'un logiciel, désignée par son rôle : la touche est cherchée au moment de l'appui, dans les
/// réglages du jeu ou dans la liste de ce logiciel.
/// </summary>
public sealed class EtapeJeu : Etape
{
    private string _jeu = "ets2", _commande = "";
    private Modificateurs _mods;
    private ushort _vk = 0x7C;
    /// <summary>Identifiant du logiciel.</summary>
    public string Jeu { get => _jeu; set => Poser(ref _jeu, value ?? "ets2"); }
    public string Commande { get => _commande; set { if (Poser(ref _commande, value ?? "")) Signaler(nameof(Resume)); } }
    /// <summary>Touche envoyée tant que le jeu n'en a aucune pour cette commande, pour qu'il l'apprenne.</summary>
    public ushort ApprendreVk { get => _vk; set => Poser(ref _vk, value); }
    public Modificateurs ApprendreMods { get => _mods; set => Poser(ref _mods, value); }
    public override string Resume => Logiciels.Trouver(Jeu) is not { } x ? TrF($"Commande « {Commande} » inconnue de PlagniDeck") : x.Trouver(Commande)?.Nom ?? Tr("Commande à choisir");
}

/// <summary>Commande d'une application reliée par une <see cref="KeyBrad.Core.Extension"/>.</summary>
public sealed class EtapeExtension : Etape
{
    private string _extension = "", _commande = "", _valeur = "", _saisie = "";
    private bool _recule;
    public string Extension { get => _extension; set { if (Poser(ref _extension, value ?? "")) Redire(); } }
    public string Commande { get => _commande; set { if (Poser(ref _commande, value ?? "")) { _saisie = ""; Redire(); } } }
    /// <summary>La scène, la source… selon la commande.</summary>
    public string Valeur { get => _valeur; set { if (Poser(ref _valeur, value ?? "")) Redire(); } }

    private CommandeExtension? Connue => Extensions.Trouver(Extension)?.Trouver(Commande);
    [JsonIgnore] public string Choix => Connue?.Choix ?? "";
    /// <summary>Le son se choisit dans une fenêtre où l'on cherche, pas dans une liste.</summary>
    [JsonIgnore] public bool JoueUnSon => SonsDesProfils.Joue(this);
    [JsonIgnore] public bool ChoixEnListe => Choix != "" && !JoueUnSon && !Saute;
    [JsonIgnore] public bool Saute => Connue?.Saute == true;

    /// <summary>Le sens du saut. Sans durée, il attend dans l'éditeur : la touche n'a encore rien à faire.</summary>
    [JsonIgnore] public bool Recule
    {
        get => Saut.Lire(Valeur) is { } n ? n < 0 : _recule;
        set
        {
            _recule = value;
            if (Saut.Lire(Valeur) is { } n) Valeur = Saut.Ecrire(value ? -Math.Abs(n) : Math.Abs(n));
            Redire();
        }
    }

    /// <summary>La durée du saut, telle qu'écrite tant qu'elle correspond au réglage : « 8 » ne devient pas « 8 s » sous les doigts.</summary>
    [JsonIgnore] public string Duree
    {
        get => _saisie != "" && EnSaut(_saisie) == Valeur ? _saisie : Saut.Lire(Valeur) is { } n ? Saut.Duree(n) : "";
        set
        {
            _recule = Recule;
            _saisie = value ?? "";
            Valeur = EnSaut(_saisie);
            Redire();
        }
    }
    [JsonIgnore] public bool DureeFausse => Saute && Duree.Trim() != "" && Saut.Lire(Duree) is null;

    /// <summary>Un signe écrit l'emporte sur le sens choisi.</summary>
    private string EnSaut(string texte) => Saut.Lire(texte) is not { } n ? "" : Saut.Ecrire(Recule && !Saut.ASigne(texte) ? -n : n);

    [JsonIgnore] public string Aide => Connue?.Aide ?? Tr("Cette version de PlagniDeck ne connaît pas cette commande.");
    public override string Resume => Connue is not { } c ? TrF($"Commande « {Commande} » inconnue de PlagniDeck")
        : c.Choix == "" ? c.Nom : Valeur == "" ? c.Nom + Tr(" (à choisir)") : TrF($"{c.Choix} « {Valeur} »");

    private void Redire() { Signaler(nameof(Resume)); Signaler(nameof(Choix)); Signaler(nameof(JoueUnSon)); Signaler(nameof(ChoixEnListe)); Signaler(nameof(Saute)); Signaler(nameof(Recule)); Signaler(nameof(Duree)); Signaler(nameof(DureeFausse)); Signaler(nameof(Aide)); }
}

public sealed class EtapeMedia : Etape
{
    private CommandeMedia _commande;
    public CommandeMedia Commande { get => _commande; set { if (Poser(ref _commande, value)) Signaler(nameof(Resume)); } }

    public static string Nom(CommandeMedia c) => c switch
    {
        CommandeMedia.LecturePause => Tr("Lecture / pause"),
        CommandeMedia.Suivant => Tr("Morceau suivant"),
        CommandeMedia.Precedent => Tr("Morceau précédent"),
        CommandeMedia.Stop => Tr("Arrêter la lecture"),
        CommandeMedia.VolumePlus => Tr("Monter le volume"),
        CommandeMedia.VolumeMoins => Tr("Baisser le volume"),
        _ => Tr("Couper le son"),
    };
    public override string Resume => Nom(Commande);
}

public sealed class EtapePause : Etape
{
    private int _ms = 200;
    public int Millisecondes { get => _ms; set { if (Poser(ref _ms, Math.Clamp(value, 0, 60_000))) Signaler(nameof(Resume)); } }
    public override string Resume => TrF($"Attendre {Millisecondes} ms");
}

public sealed class EtapeProfil : Etape
{
    private string _profil = "";
    /// <summary>Identifiant du profil (pas son nom : on peut le renommer).</summary>
    public string Profil { get => _profil; set => Poser(ref _profil, value ?? ""); }
    public override string Resume => Tr("Changer de profil");
}

public sealed class EtapeSilence : Etape
{
    public override string Resume => Tr("Arrêter tous les sons");
}

/// <summary>Montre le clavier et ses actions par-dessus le jeu : le temps de l'appui, ou jusqu'au suivant après un appui bref.</summary>
public sealed class EtapeAntiseche : Etape
{
    public override string Resume => Tr("Antisèche à l'écran");
}

/// <summary>Les trois façons d'appuyer sur une touche.</summary>
public enum Geste { Court, Long, Double }

public sealed class Affectation : Observable
{
    private string _nom = "";
    private string _icone = "";
    private string _couleur = "";

    public string Nom { get => _nom; set => Poser(ref _nom, value ?? ""); }
    /// <summary>Caractère de la police Segoe Fluent Icons ; vide = icône déduite de la première action.</summary>
    public string Icone { get => _icone; set => Poser(ref _icone, value ?? ""); }
    /// <summary>« #RRGGBB » ; vide = teinte neutre.</summary>
    public string Couleur { get => _couleur; set => Poser(ref _couleur, value ?? ""); }
    /// <summary>Appui court ; le seul, sur la plupart des touches.</summary>
    public ObservableCollection<Etape> Etapes { get; set; } = [];
    [JsonIgnore] public ObservableCollection<Etape> Longues { get; private set; } = [];
    [JsonIgnore] public ObservableCollection<Etape> Doubles { get; private set; } = [];

    // Absents du fichier quand ils sont vides : un preset ordinaire ne change pas, et les versions d'avant la 0.31 les ignorent.
    [JsonPropertyName("longues"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ObservableCollection<Etape>? LonguesEcrites { get => Longues.Count == 0 ? null : Longues; set => Longues = value ?? []; }
    [JsonPropertyName("doubles"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ObservableCollection<Etape>? DoublesEcrites { get => Doubles.Count == 0 ? null : Doubles; set => Doubles = value ?? []; }

    public ObservableCollection<Etape> Pour(Geste g) => g switch { Geste.Long => Longues, Geste.Double => Doubles, _ => Etapes };
    [JsonIgnore] public IEnumerable<ObservableCollection<Etape>> Listes => [Etapes, Longues, Doubles];
    /// <summary>Les actions des trois appuis : ce qu'il faut lire pour savoir tout ce que la touche peut faire.</summary>
    [JsonIgnore] public IEnumerable<Etape> Toutes => Etapes.Concat(Longues).Concat(Doubles);
    /// <summary>La touche distingue plusieurs appuis : l'appui court attend alors de savoir.</summary>
    [JsonIgnore] public bool AvecGestes => Longues.Count > 0 || Doubles.Count > 0;

    /// <summary>Retire les actions désignées, dans les trois appuis. Rend leur nombre.</summary>
    public int Retirer(Func<Etape, bool> quoi)
    {
        var n = 0;
        foreach (var l in Listes)
            foreach (var e in l.Where(quoi).ToList()) { l.Remove(e); n++; }
        return n;
    }

    [JsonIgnore] public bool EstVide => Nom == "" && Icone == "" && Couleur == "" && !Toutes.Any();
}

public sealed class Profil : Observable
{
    private string _nom = "";
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Nom { get => _nom; set => Poser(ref _nom, value ?? ""); }
    /// <summary>Clé : identifiant de touche de <see cref="Disposition"/>.</summary>
    public Dictionary<string, Affectation> Touches { get; set; } = [];
    private List<string> _programmes = [];
    /// <summary>Programmes, sans « .exe », qui mettent ce profil en service quand ils passent devant.</summary>
    public List<string> Programmes { get => _programmes; set { if (Poser(ref _programmes, value ?? [])) Signaler(nameof(SuiviPar)); } }
    /// <summary>Nom lisible du jeu auquel il est lié.</summary>
    public string Jeu { get; set; } = "";
    public bool Suit(string programme) => Programmes.Contains(programme, StringComparer.OrdinalIgnoreCase);
    [JsonIgnore] public string SuiviPar => Programmes.Count == 0 ? "" : Tr("S'active avec ") + (Jeu is { Length: > 0 } j ? j : string.Join(", ", Programmes));
    public override string ToString() => Nom;
    [JsonIgnore] public bool AvecJeu => Touches.Values.SelectMany(a => a.Toutes).Any(e => e is EtapeJeu);
}

/// <summary>Ce que la vérification a appris d'un clavier.</summary>
public sealed class ReleveClavier
{
    public DateTime Date { get; set; }
    public bool Terminee { get; set; }
    public List<string> Vues { get; set; } = [];
    public List<string> Passees { get; set; } = [];
    /// <summary>Mises de côté en mode essai : à vérifier une fois le clavier réservé.</summary>
    public List<string> ARevoir { get; set; } = [];
}

/// <summary>Tout ce qui appartient à un clavier : son plan, ses lettres, son relevé et ses actions.</summary>
public sealed class FicheClavier
{
    /// <summary>Nom que le clavier donne de lui-même par USB.</summary>
    public string Nom { get; set; } = "";
    /// <summary>Nom donné par l'utilisateur ; vide = celui du clavier.</summary>
    public string Surnom { get; set; } = "";
    [JsonIgnore] public string NomAffiche => Surnom != "" ? Surnom : PiloteClavier.EstRaspberry(Nom) ? "Raspberry Pi" : Nom != "" ? Nom : Tr("Clavier sans nom");
    /// <summary>Écouter ce clavier sans le réserver : Windows reçoit encore ses touches.</summary>
    public bool ModeEssai { get; set; }
    /// <summary>Interface USB (USB\VID…&amp;MI_00\…) vue la dernière fois ; elle change avec la prise. Vide = clavier à l'écran.</summary>
    public string Interface { get; set; } = "";
    /// <summary>Identifiant de <see cref="PlanClavier"/> ; vide = à choisir. Jamais déduit des numéros USB, que des claviers différents partagent.</summary>
    public string Plan { get; set; } = "";
    /// <summary>Forme du clavier quand l'utilisateur l'a dessinée lui-même ; gardée même si un autre plan est choisi.</summary>
    public DessinClavier? Dessin { get; set; }
    /// <summary>Le plan demandé, ou null s'il n'existe pas pour ce clavier.</summary>
    public PlanClavier? PlanNomme(string? id) => id == PlanClavier.IdPersonnel ? Dessin is { } d ? PlanClavier.Dessine(d) : null : PlanClavier.Trouver(id);
    /// <summary>Lettres imprimées : clé de <see cref="Disposition.Legendes"/>, ou « AUTO » = lues dans le nom du clavier.</summary>
    public string Legendes { get; set; } = "AUTO";
    /// <summary>Codes de touches absentes du plan, découvertes pendant la vérification.</summary>
    public List<byte> Ajoutees { get; set; } = [];
    /// <summary>Codes reconnus par l'utilisateur comme ceux d'une touche dessinée.</summary>
    public Dictionary<byte, string> Codes { get; set; } = [];
    /// <summary>Ce qui est imprimé sur une touche, écrit par l'utilisateur ; sinon, la légende du plan.</summary>
    public Dictionary<string, string> Etiquettes { get; set; } = [];
    public ReleveClavier? Releve { get; set; }
    public string ProfilActif { get; set; } = "";
    /// <summary>Profil à reprendre quand on quittera le jeu qui en a mis un autre en service ; vide le reste du temps.</summary>
    public string ProfilAvant { get; set; } = "";
    public List<Profil> Profils { get; set; } = [];

    /// <summary>
    /// Une touche ajoutée que le plan sait maintenant placer rejoint la touche dessinée, avec ses
    /// actions, sauf si celle-ci en a déjà.
    /// </summary>
    public void Rattacher(PlanClavier plan)
    {
        string? Place(string id) => id.StartsWith('X') && plan.Touche(id) is null ? plan.DepuisUsage(Convert.ToByte(id[1..], 16))?.Id : null;
        void Deplacer<T>(Dictionary<string, T> d)
        {
            foreach (var id in d.Keys.ToList()) if (Place(id) is { } vers && d.Remove(id, out var v)) d.TryAdd(vers, v);
        }
        foreach (var p in Profils) Deplacer(p.Touches);
        Deplacer(Etiquettes);
        if (Releve is { } r) r.Vues = [.. r.Vues.Select(id => Place(id) ?? id).Distinct()];
        if (Releve is { } r2)
        {
            r2.Passees.RemoveAll(r2.Vues.Contains);
            // La touche rattachée était peut-être la dernière attendue : ne pas redemander toute la vérification.
            r2.Terminee |= plan.Touches.Where(t => !t.Muette).All(t => r2.Vues.Contains(t.Id) || r2.Passees.Contains(t.Id) || r2.ARevoir.Contains(t.Id));
        }
        Ajoutees = [.. plan.Ajoutees];
    }

    public FicheClavier Reparer()
    {
        Nom ??= "";
        Surnom ??= "";
        Interface ??= "";
        Dessin = Dessin?.Reparer();
        if (PlanNomme(Plan) is null) Plan = "";
        if (!Disposition.Legendes.ContainsKey(Legendes ?? "")) Legendes = "AUTO";
        Ajoutees ??= [];
        Codes ??= [];
        Etiquettes ??= [];
        if (Releve is { } v) { v.Vues ??= []; v.Passees ??= []; v.ARevoir ??= []; }
        Profils ??= [];
        Profils.RemoveAll(p => p is null);
        if (Profils.Count == 0) Profils.Add(new Profil { Nom = Tr("Principal") });
        foreach (var p in Profils)
        {
            p.Touches ??= [];
            p.Programmes.RemoveAll(string.IsNullOrWhiteSpace);
            p.Jeu ??= "";
            foreach (var cle in p.Touches.Where(t => t.Value is null).Select(t => t.Key).ToList()) p.Touches.Remove(cle);
            foreach (var a in p.Touches.Values)
            {
                a.Etapes ??= [];
                a.Retirer(e => e is null);
            }
        }
        if (Profils.All(p => p.Id != ProfilActif)) ProfilActif = Profils[0].Id;
        if (Profils.All(p => p.Id != ProfilAvant)) ProfilAvant = "";
        return this;
    }
}

public sealed class Reglages
{
    public const int VersionActuelle = 3;
    public int Version { get; set; } = VersionActuelle;

    /// <summary>Une fiche par modèle de clavier ; la clé vide est celle du clavier à l'écran, avant tout choix.</summary>
    public Dictionary<string, FicheClavier> Claviers { get; set; } = [];
    /// <summary>Clé de la fiche en service.</summary>
    public string Actif { get; set; } = "";
    /// <summary>Interface du clavier gardé pour écrire, montré par l'utilisateur : jamais réservé.</summary>
    public string ClavierPrincipal { get; set; } = "";

    /// <summary>Déclencher aussi les actions quand la fenêtre de KeyBrad est devant.</summary>
    public bool AgirDevant { get; set; }
    /// <summary>Nom de la sortie audio ; vide = celle de Windows.</summary>
    public string SortieAudio { get; set; } = "";
    /// <summary>Derniers caractères choisis dans la grille, le plus récent d'abord.</summary>
    public List<string> CaracteresRecents { get; set; } = [];
    /// <summary>Chercher et télécharger seul les nouvelles versions.</summary>
    public bool MisesAJour { get; set; } = true;
    /// <summary>Relancer KeyBrad en administrateur, pour atteindre les jeux qui le sont.</summary>
    public bool Administrateur { get; set; }

    /// <summary>Avant la 0.19, Euro Truck était dans le programme. Vrai : ses commandes restent à reprendre pour que tout continue de marcher.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? EuroTruck { get; set; }
    /// <summary>Extensions que l'utilisateur a acceptées au moins une fois, par identifiant.</summary>
    public Dictionary<string, ReglageExtension> Extensions { get; set; } = [];
    /// <summary>« fr », « en », ou vide pour suivre Windows. Lue au démarrage seulement.</summary>
    public string Langue { get; set; } = "";
    /// <summary>Faux dans un fichier d'avant la 0.19.</summary>
    public bool AvecExtensions { get; set; }
    /// <summary>L'assistant de démarrage a été ouvert une fois, puis terminé ou passé.</summary>
    public bool AssistantVu { get; set; }
    /// <summary>La soundboard, quand son extension est active.</summary>
    public ReglagePlanche Planche { get; set; } = new();

    // ---------- Raccourcis vers la fiche en service ----------

    [JsonIgnore] public FicheClavier Fiche => Claviers[Actif];
    [JsonIgnore] public List<Profil> Profils => Fiche.Profils;
    [JsonIgnore] public string ProfilActif { get => Fiche.ProfilActif; set => Fiche.ProfilActif = value; }
    [JsonIgnore] public string Legendes { get => Fiche.Legendes; set => Fiche.Legendes = value; }
    [JsonIgnore] public string Clavier { get => Fiche.Interface; set => Fiche.Interface = value; }

    [JsonIgnore] public bool ModeEssai { get => Fiche.ModeEssai; set => Fiche.ModeEssai = value; }

    /// <summary>Avant la 0.11, le mode essai valait pour toute l'application.</summary>
    [JsonPropertyName("modeEssai"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? AncienModeEssai { get; set; }

    // ---------- Versions 1 et 2 : un seul clavier, tout à la racine ----------

    [JsonPropertyName("profils"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<Profil>? AnciensProfils { get; set; }
    [JsonPropertyName("profilActif"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AncienProfilActif { get; set; }
    [JsonPropertyName("legendes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AnciennesLegendes { get; set; }
    [JsonPropertyName("clavier"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AncienClavier { get; set; }
    [JsonPropertyName("verifications"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, ReleveClavier>? AnciennesVerifications { get; set; }

    public static Reglages Initiaux() => new Reglages().Reparer();

    private static FicheClavier FicheEcran() => new() { Plan = PlanClavier.Compact.Id };

    private void Migrer()
    {
        if (Claviers.Count > 0 || AnciensProfils is null && AncienClavier is null && AnciennesLegendes is null) return;
        // Seul le clavier Raspberry Pi existait : son plan est connu.
        var f = FicheEcran();
        (f.Profils, f.ProfilActif, f.Interface) = (AnciensProfils ?? [], AncienProfilActif ?? "", AncienClavier ?? "");
        // Version 1 : « FR » y était une supposition, pas un choix.
        f.Legendes = Version < 2 && AnciennesLegendes == "FR" ? "AUTO" : AnciennesLegendes ?? "AUTO";
        if (AnciennesVerifications?.FirstOrDefault(v => v.Value is not null) is { Value: { } r } v) (f.Nom, f.Releve) = (v.Key == "Clavier" ? "" : v.Key, r);
        Actif = f.Interface == "" ? "" : PiloteClavier.Cle(f.Interface, f.Nom);
        Claviers[Actif] = f;
    }

    /// <summary>Remet d'aplomb un fichier modifié à la main, incomplet ou ancien.</summary>
    public Reglages Reparer()
    {
        Claviers ??= [];
        Migrer();
        (AnciensProfils, AncienProfilActif, AnciennesLegendes, AncienClavier, AnciennesVerifications) = (null, null, null, null, null);
        foreach (var cle in Claviers.Where(v => v.Value is null).Select(v => v.Key).ToList()) Claviers.Remove(cle);
        Actif ??= "";
        if (!Claviers.ContainsKey(Actif))
        {
            Actif = Claviers.Keys.FirstOrDefault() ?? "";
            Claviers.TryAdd(Actif, FicheEcran());
        }
        foreach (var f in Claviers.Values) f.Reparer();
        if (AncienModeEssai == true) ModeEssai = true;
        AncienModeEssai = null;
        Extensions = (Extensions ?? []).Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value);
        ClavierPrincipal ??= "";
        SortieAudio ??= "";
        CaracteresRecents = [.. (CaracteresRecents ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct()];
        if (!AvecExtensions && (EuroTruck == true || Claviers.Values.SelectMany(f => f.Profils).Any(p => p.AvecJeu))) EuroTruck = true;
        else if (EuroTruck == false) EuroTruck = null;
        AvecExtensions = true;
        Planche = (Planche ?? new()).Reparer();
        SonsDesProfils.Reprendre(this);
        Version = VersionActuelle;
        return this;
    }
}
