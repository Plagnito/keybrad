using System.IO;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>La soundboard : les touches des profils jouent ses sons, qu'elle soit à l'écran ou non, et le câble les porte aux autres.</summary>
public sealed partial class Atelier
{
    public const string IdPlanche = "soundboard";

    private readonly MixeurPlanche _sonsPlanche;
    private TableMicro? _table;
    private SonPlanche? _aPoser;

    public ReglagePlanche Planche => Reglages.Planche;
    public string DossierSons => Path.Combine(Dossier, "sons");
    public bool PlancheActive => ExtensionsActives.Contains(IdPlanche);

    /// <summary>La fenêtre montre la soundboard au lieu du clavier. Les touches, elles, ne changent pas de rôle.</summary>
    public bool ModePlanche
    {
        get => PlancheActive && Planche.Ouverte;
        set
        {
            if (value == ModePlanche || value && !PlancheActive) return;
            Planche.Ouverte = value;
            if (value) Selection = null;
            SonAPoser = null;
            Signaler();
            Planifier();
        }
    }

    // ---------- Micro et câble ----------

    public IReadOnlyList<string> Micros { get; private set; } = [];
    public IReadOnlyList<string> Cables { get; private set; } = [];
    /// <summary>Phrase qui dit où partent la voix et les sons.</summary>
    public string EtatMicro { get; private set; } = "";
    public bool CableAbsent { get; private set; }
    public bool MicroEnService => _table is not null;

    public string MicroChoisi
    {
        get => Planche.Micro == "" ? MicroWindows : Planche.Micro;
        // Null : la liste vient d'être remplacée, ce n'est pas un choix de l'utilisateur.
        set { if (value is null || value == MicroChoisi) return; Planche.Micro = value == MicroWindows ? "" : value; AccorderPlanche(); Planifier(); }
    }

    public string CableChoisi
    {
        get => Planche.Cable == "" ? TableMicro.TrouverCable(Cables) ?? "" : Planche.Cable;
        set { if (value is null || value == CableChoisi) return; Planche.Cable = value == TableMicro.TrouverCable(Cables) ? "" : value; AccorderPlanche(); Planifier(); }
    }

    private static string MicroWindows => Tr("Micro de Windows");

    public bool MicroCoupe
    {
        get => Planche.MicroCoupe;
        set { Planche.MicroCoupe = value; if (_table is { } t) t.Melangeur.MicroCoupe = value; DireEtatMicro(); Signaler(); Planifier(); }
    }

    public int VolumeMicro
    {
        get => Planche.VolumeMicro;
        set { Planche.VolumeMicro = Math.Clamp(value, 0, 100); if (_table is { } t) t.Melangeur.GainMicro = ReglagePlanche.Gain(Planche.VolumeMicro); Planifier(); }
    }

    public int VolumeSons
    {
        get => Planche.VolumeSons;
        set { Planche.VolumeSons = Math.Clamp(value, 0, 100); _sonsPlanche.GainSons = ReglagePlanche.Gain(Planche.VolumeSons); Planifier(); }
    }

    public bool EcouterSons
    {
        get => Planche.Ecouter;
        set { Planche.Ecouter = _sonsPlanche.Ecouter = value; Planifier(); }
    }

    /// <summary>Ouvre ou referme le passage de la voix vers le câble, selon l'extension et les appareils présents.</summary>
    public void AccorderPlanche()
    {
        FermerPlanche();
        _sonsPlanche.Ecouter = Planche.Ecouter;
        _sonsPlanche.GainSons = ReglagePlanche.Gain(Planche.VolumeSons);
        if (!PlancheActive)
        {
            (EtatMicro, CableAbsent) = ("", false);
            SonAPoser = null;
            Signaler(null);
            return;
        }
        // Remplacer une liste égale ferait perdre son choix à la liste déroulante.
        if (new List<string> { MicroWindows }.Concat(TableMicro.Micros()).ToList() is var m && !m.SequenceEqual(Micros)) Micros = m;
        if (TableMicro.Sorties() is var c && !c.SequenceEqual(Cables)) Cables = c;
        // Avant la 0.26.1, les noms étaient coupés à 31 caractères.
        if (Planche.Micro != "" && TableMicro.Retrouver(Micros, Planche.Micro) is { } m2) Planche.Micro = m2;
        if (Planche.Cable != "" && TableMicro.Retrouver(Cables, Planche.Cable) is { } c2) Planche.Cable = c2;
        var cable = CableChoisi;
        CableAbsent = TableMicro.TrouverCable(Cables) is null && Planche.Cable == "";
        if (cable == "" || !Cables.Contains(cable))
        {
            EtatMicro = CableAbsent
                ? Tr("VB-CABLE n'est pas installé : les sons ne vont que dans votre casque. Installez-le pour que les autres les entendent.")
                : TrF($"La sortie « {Planche.Cable} » est absente : les sons ne vont que dans votre casque.");
        }
        else
        {
            try
            {
                _table = new TableMicro(Planche.Micro, cable);
                _table.Melangeur.MicroCoupe = Planche.MicroCoupe;
                _table.Melangeur.GainMicro = ReglagePlanche.Gain(Planche.VolumeMicro);
                _sonsPlanche.Table = _table;
                DireEtatMicro();
            }
            catch (InvalidOperationException e) { EtatMicro = Tr("Le micro des autres ne marche pas : ") + e.Message + "."; }
        }
        LegendesPlanche();
        ActualiserSons();
        Signaler(null);
    }

    private void DireEtatMicro()
    {
        if (_table is null) return;
        EtatMicro = (Planche.MicroCoupe ? Tr("Votre voix est coupée ; les sons partent") : Tr("Votre voix et les sons partent"))
            + TrF($" dans « {CableChoisi} ». Dans Discord ou votre jeu, choisissez le micro « CABLE Output ».");
        Signaler(nameof(EtatMicro));
    }

    private void FermerPlanche()
    {
        _sonsPlanche.Table = null;
        _table?.Dispose();
        _table = null;
    }

    // ---------- Sons ----------

    public void LegendesPlanche()
    {
        var touches = new Dictionary<string, List<string>>(StringComparer.CurrentCultureIgnoreCase);
        // Le profil en service d'abord : ce sont les touches qui répondent maintenant.
        foreach (var p in Profils.OrderBy(p => p != _profil))
            foreach (var (id, a) in p.Touches)
                foreach (var nom in a.Toutes.Where(SonsDesProfils.Joue).Select(e => ((EtapeExtension)e).Valeur.Trim()).Distinct(StringComparer.CurrentCultureIgnoreCase))
                {
                    if (!touches.TryGetValue(nom, out var l)) touches[nom] = l = [];
                    l.Add(LegendeDe(id) + (p == _profil ? "" : $" ({p.Nom})"));
                }
        foreach (var s in Planche.Sons)
            s.Legende = string.Join(", ", touches.GetValueOrDefault(s.Nom.Trim(), []).Concat(s.Touche == "" ? [] : [LegendeDe(s.Touche)]));
    }

    private string LegendeDe(string id) => Touches.FirstOrDefault(t => t.Id == id)?.Legende is { Length: > 0 } l ? l : id;

    /// <summary>La touche joue un son de la soundboard : l'entendre ne dérange rien, même KeyBrad devant.</summary>
    private bool JoueUnSon(ToucheVue t) => PlancheActive && t.Affectation is { } a && a.Toutes.Any() && a.Toutes.All(SonsDesProfils.Joue);

    // ---------- Rangement ----------

    private FiltreSons _filtre = FiltreSons.Tous;
    private string _recherche = "";

    /// <summary>Tous, Favoris, puis une entrée par catégorie.</summary>
    public IReadOnlyList<FiltreSons> Filtres { get; private set; } = [FiltreSons.Tous, FiltreSons.Favoris];
    public IReadOnlyList<SonPlanche> SonsMontres { get; private set; } = [];
    /// <summary>Pourquoi aucun son n'est à l'écran ; vide s'il y en a.</summary>
    public string AucunSon { get; private set; } = "";

    public FiltreSons Filtre
    {
        get => _filtre;
        // Null : la liste vient d'être remplacée, ce n'est pas un choix de l'utilisateur.
        set { if (value is null || value == _filtre) return; _filtre = value; Signaler(); ActualiserSons(); }
    }

    public string RechercheSons
    {
        get => _recherche;
        set { if (Poser(ref _recherche, value ?? "")) ActualiserSons(); }
    }

    /// <summary>Refait les listes seulement si elles changent : redessiner des centaines de tuiles se verrait.</summary>
    private void ActualiserSons()
    {
        List<FiltreSons> filtres = [FiltreSons.Tous, FiltreSons.Favoris, .. Planche.Categories().Select(c => new FiltreSons(GenreFiltre.Categorie, c))];
        if (!filtres.SequenceEqual(Filtres))
        {
            Filtres = filtres;
            Signaler(nameof(Filtres));
            // Catégorie renommée d'une majuscule, ou disparue avec son dernier son.
            _filtre = filtres.Find(f => f.Genre == _filtre.Genre && ReglagePlanche.MemeNom(f.Nom, _filtre.Nom)) ?? FiltreSons.Tous;
            Signaler(nameof(Filtre));
        }
        var sons = Planche.Montrer(_filtre, _recherche);
        if (!sons.SequenceEqual(SonsMontres)) { SonsMontres = sons; Signaler(nameof(SonsMontres)); }
        var dit = sons.Count > 0 ? ""
            : Planche.Sons.Count == 0 ? Tr("Aucun son pour l'instant. Ajoutez des fichiers audio, glissez-les ici, ou importez ceux de Voicemod.")
            : _recherche.Trim() != "" ? TrF($"Aucun son ne s'appelle « {_recherche.Trim()} ».")
            : Tr("Aucun favori. Cliquez sur l'étoile d'un son pour le retrouver ici.");
        if (dit != AucunSon) { AucunSon = dit; Signaler(nameof(AucunSon)); }
    }

    public void BasculerFavori(SonPlanche s) { s.Favori = !s.Favori; Planifier(); }

    public void RangerSon(SonPlanche s, string categorie)
    {
        Planche.Ranger(s, categorie);
        Planifier();
        Dire(s.Nom, s.Categorie == "" ? Tr("n'a plus de catégorie.") : TrF($"rangé dans « {s.Categorie} »."), false);
    }

    public void RenommerCategorie(string ancienne, string nouvelle)
    {
        var montree = _filtre.EstCategorie && ReglagePlanche.MemeNom(_filtre.Nom, ancienne);
        Planche.RenommerCategorie(ancienne, nouvelle);
        if (montree && nouvelle.Trim() != "") _filtre = new(GenreFiltre.Categorie, Planche.Categories().Find(c => ReglagePlanche.MemeNom(c, nouvelle)) ?? "");
        Planifier();
        Signaler(nameof(Filtre));
    }

    /// <summary>Copie les fichiers dans le dossier de KeyBrad. Rend le nombre de sons ajoutés.</summary>
    /// <param name="categorie">Où les ranger ; sinon dans la catégorie à l'écran.</param>
    public int AjouterSons(IEnumerable<(string Fichier, string Nom)> sons, string categorie = "")
    {
        if (categorie == "" && _filtre.EstCategorie) categorie = _filtre.Nom;
        Directory.CreateDirectory(DossierSons);
        var n = 0;
        string? panne = null;
        foreach (var (fichier, nom) in sons)
        {
            try
            {
                if (new FileInfo(fichier).Length > 100L << 20) { panne = TrF($"« {Path.GetFileName(fichier)} » est trop gros pour un son"); continue; }
                var s = new SonPlanche { Nom = nom.Trim() is { Length: > 0 } x ? x : Path.GetFileNameWithoutExtension(fichier) };
                var copie = Path.Combine(DossierSons, s.Id + Path.GetExtension(fichier).ToLowerInvariant());
                File.Copy(fichier, copie, true);
                s.Fichier = copie;
                Planche.Sons.Add(s);
                Planche.NommerSeul(s);
                Planche.Ranger(s, categorie);
                n++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { panne = e.Message; }
        }
        // Un son qu'on vient d'ajouter doit se voir.
        if (n > 0) { RechercheSons = ""; if (_filtre.EstFavoris) Filtre = FiltreSons.Tous; }
        Planifier();
        if (panne is not null) Dire("", Tr("Un son n'a pas pu être ajouté : ") + panne, true);
        else if (n > 0) Dire("", n == 1 ? Tr("Son ajouté. Cliquez sur « Choisir une touche » pour le jouer depuis votre clavier.") : TrF($"{n} sons ajoutés. Cliquez sur « Choisir une touche » pour en jouer un depuis votre clavier."), false);
        return n;
    }

    public void JouerSon(SonPlanche s)
    {
        try { _sonsPlanche.Jouer("planche|" + s.Id, EtapeDe(s)); }
        catch (Exception e) when (e is InvalidOperationException or IOException) { Dire(s.Nom, e.Message, true); }
    }

    public void ArreterSons() => _sonsPlanche.ToutArreter();

    public void SupprimerSon(SonPlanche s)
    {
        Planche.Sons.Remove(s);
        // Un autre son du même nom répondrait encore à ces touches.
        if (Planche.Trouver(s.Nom) is null) SonsDesProfils.Retirer(Reglages.Claviers.Values.SelectMany(f => f.Profils), s.Nom);
        ChargerProfil();
        // Seulement notre copie, jamais un fichier de l'utilisateur.
        if (Path.GetDirectoryName(s.Fichier) is { } d && string.Equals(Path.GetFullPath(d), Path.GetFullPath(DossierSons), StringComparison.OrdinalIgnoreCase))
            try { File.Delete(s.Fichier); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Planifier();
    }

    public void RenommerSon(SonPlanche s, string nom)
    {
        var ancien = s.Nom;
        s.Nom = nom;
        Planche.NommerSeul(s);
        SonsDesProfils.Renommer(Reglages, ancien, s.Nom);
        Planifier();
    }

    /// <summary>Nombre de touches qui jouent ce son, sur tous les claviers.</summary>
    public int TouchesDe(SonPlanche s) => Reglages.Claviers.Values.SelectMany(f => f.Profils).SelectMany(p => p.Touches.Values).Count(a => a.Toutes.Any(e => SonsDesProfils.Joue(e, s.Nom)));

    /// <summary>Retire ce son de toutes les touches de ce clavier.</summary>
    public void RetirerTouches(SonPlanche s)
    {
        var avant = s.Legende;
        SonsDesProfils.Retirer(Profils, s.Nom);
        s.Touche = "";
        ChargerProfil();
        Planifier();
        Dire(avant, TrF($"ne joue plus « {s.Nom} »."), false);
    }

    // ---------- Donner une touche à un son ----------

    /// <summary>Son qui attend sa touche : la prochaine cliquée à l'écran, ou enfoncée sur le second clavier, le jouera.</summary>
    public SonPlanche? SonAPoser
    {
        get => _aPoser;
        private set
        {
            if (_aPoser == value) return;
            _aPoser = value;
            Signaler();
            Signaler(nameof(ConsignePoser));
        }
    }

    public string ConsignePoser => _aPoser is null ? "" : TrF($"Quelle touche jouera « {_aPoser.Nom} » dans le profil « {_profil.Nom} » ?");

    /// <summary>Montre le clavier dans ce profil et attend la touche.</summary>
    public void ChoisirToucheDe(SonPlanche s, Profil p)
    {
        if (Verification is not null) { Dire("", Tr("Terminez d'abord la vérification en cours."), true); return; }
        if (!Profils.Contains(p)) return;
        ModePlanche = false;
        Selection = null;
        ProfilActif = p;
        SonAPoser = s;
    }

    public void AbandonnerPose()
    {
        if (SonAPoser is null) return;
        SonAPoser = null;
        ModePlanche = true;
    }

    /// <summary>Pose le son sur cette touche du profil en service, puis revient aux sons pour régler le suivant.</summary>
    public void PoserSon(ToucheVue t)
    {
        if (_aPoser is not { } s || !t.Active) return;
        // Une touche désigne son son par son nom : il doit n'en désigner qu'un.
        if (Planche.Trouver(s.Nom) != s || s.Nom.Trim() == "") Planche.NommerSeul(s);
        var avant = _profil.Touches.GetValueOrDefault(t.Id);
        _retour = (_profil, t.Id, avant);
        t.Affectation = _profil.Touches[t.Id] = SonsDesProfils.Pour(s);
        s.Touche = "";
        SonAPoser = null;
        ModePlanche = true;
        Planifier();
        Dire(t.Legende, avant is { EstVide: false }
            ? TrF($"jouera « {s.Nom} » dans le profil « {_profil.Nom} », à la place de son ancienne action. Ctrl + Z pour revenir.")
            : TrF($"jouera « {s.Nom} » dans le profil « {_profil.Nom} », soundboard ouverte ou non."), false);
    }

    private static EtapeSon EtapeDe(SonPlanche s) => new() { Fichier = s.Fichier, Volume = s.Volume, Mode = s.Mode };

    /// <summary>Vrai si la touche a servi à la soundboard, en dehors des profils.</summary>
    private bool RecevoirPlanche(ToucheVue t)
    {
        if (_aPoser is not null && Devant) { PoserSon(t); return true; }
        // Touches d'avant la 0.29, quand le profil avait déjà une action au même endroit.
        if (!ModePlanche || Planche.Sons.FirstOrDefault(x => x.Touche == t.Id) is not { } s) return false;
        if (!File.Exists(s.Fichier)) { Dire(t.Legende, Tr("le fichier de ce son a disparu"), true); return true; }
        Moteur.Enfoncer(t.Id, new Affectation { Nom = s.Nom, Etapes = { EtapeDe(s) } }, t.Legende);
        return true;
    }

    /// <summary>Commandes que les touches d'un profil envoient à la soundboard.</summary>
    private Task<string> CommandePlanche(string commande, string valeur)
    {
        if (!PlancheActive) throw new ExtensionEnEchec(Tr("l'extension Soundboard n'est pas activée. Bouton « + » des profils, puis « Extensions… »"));
        return _ui.InvokeAsync(() => commande switch
        {
            "jouer" => JouerNomme(valeur),
            "mode" => (ModePlanche = !ModePlanche) ? Tr("Soundboard ouverte") : Tr("Soundboard fermée"),
            "silence" => Faire(ArreterSons, Tr("Sons arrêtés")),
            "micro" => (MicroCoupe = !MicroCoupe) ? Tr("Voix coupée") : Tr("Voix rouverte"),
            _ => throw new ExtensionEnEchec(Tr("commande inconnue")),
        }).Task;

        static string Faire(Action a, string dit) { a(); return dit; }
    }

    /// <summary>Une touche d'un profil joue un son de la soundboard, ouverte ou non.</summary>
    private string JouerNomme(string nom)
    {
        if (Planche.Trouver(nom) is not { } s)
            throw new ExtensionEnEchec(nom.Trim() == "" ? Tr("aucun son choisi") : TrF($"aucun son « {nom.Trim()} » dans la soundboard"));
        if (!File.Exists(s.Fichier)) throw new ExtensionEnEchec(Tr("le fichier de ce son a disparu"));
        try { _sonsPlanche.Jouer("planche|" + s.Id, EtapeDe(s)); }
        catch (Exception e) when (e is InvalidOperationException or IOException) { throw new ExtensionEnEchec(e.Message); }
        return s.Nom;
    }

    public string EtatPlanche() => EtatMicro;
}
