namespace KeyBrad.Core;

public enum EtapeAssistant { Clavier, Forme, Action, Touche, Fin }

/// <summary>Ce que l'utilisateur veut faire en quittant le dernier écran.</summary>
public enum SuiteAssistant { Rien, Verifier, Presets }

/// <summary>Une action assez simple pour être essayée tout de suite, sans rien d'autre à régler.</summary>
/// <param name="Constat">Ce qu'il faut savoir une fois la touche essayée.</param>
public sealed record ActionProposee(string Nom, string Constat, Func<Affectation> Creer);

/// <summary>Ce que KeyBrad sait déjà d'un clavier. Sans plan, l'assistant demande sa forme.</summary>
public sealed record ClavierVu(string Nom, PlanClavier? Plan, string Lettres)
{
    /// <summary>Taille supposée d'après son nom ; null : à demander sans rien proposer.</summary>
    public bool? Grand { get; init; }
    /// <summary>Windows ne reçoit plus ses touches : même la touche Windows peut servir.</summary>
    public bool Reserve { get; init; }
    /// <summary>Actions déjà réglées dans son profil en service : l'assistant n'en remplace aucune.</summary>
    public IReadOnlyDictionary<string, Affectation> Touches { get; init; } = new Dictionary<string, Affectation>();
    public IReadOnlyDictionary<string, string> Etiquettes { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Premier lancement : du second clavier à une première touche qui répond. Tout reste ici, en mémoire ; rien n'est
/// changé dans KeyBrad avant le dernier écran, donc fermer en route n'a rien à défaire.
/// </summary>
public sealed class Assistant(Func<string, string?> refus, Func<string, string, bool> memeAppareil, Func<string, ClavierVu> decrire, ClavierVu ecran) : Observable
{
    /// <summary>
    /// S'ouvrir seul : jamais vu, et rien de réglé. Un clavier, un second profil, un nom de profil changé, une touche
    /// réglée, une extension ou un son : cette personne connaît déjà KeyBrad.
    /// </summary>
    public static bool DoitSOuvrir(Reglages r) =>
        !r.AssistantVu && r.Extensions.Count == 0 && r.Planche.Sons.Count == 0 && r.Claviers.All(c => c.Key == "")
        && r.Claviers.Values.All(f => f.Profils is [{ Touches.Count: 0, Programmes.Count: 0 } p] && EstNomDOrigine(p.Nom));

    private static bool EstNomDOrigine(string nom) => nom == "Principal" || nom == Langue.Anglais()["Principal"];

    public static IReadOnlyList<ActionProposee> Actions { get; } =
    [
        Media(CommandeMedia.Muet, Tr("Appuyez encore pour remettre le son.")),
        Media(CommandeMedia.LecturePause, Tr("Si aucune musique n'était ouverte, rien ne bouge : c'est normal.")),
        Media(CommandeMedia.Suivant, Tr("Si aucune musique n'était ouverte, rien ne bouge : c'est normal.")),
        Media(CommandeMedia.VolumePlus, ""),
        Media(CommandeMedia.VolumeMoins, ""),
        new(Tr("Ouvrir la calculatrice"), "", () => new() { Nom = Tr("Calculatrice"), Etapes = [new EtapeOuvrir { Cible = "calc.exe" }] }),
    ];

    private static ActionProposee Media(CommandeMedia c, string constat) => new(EtapeMedia.Nom(c), constat, () => new() { Etapes = [new EtapeMedia { Commande = c }] });

    /// <summary>Tenues, elles changent le sens des autres touches ; tant que Windows les reçoit, mieux vaut ne rien y mettre.</summary>
    private static readonly string[] Modificateurs = ["MajG", "MajD", "CtrlG", "CtrlD", "AltG", "AltD"];

    private readonly HashSet<(string, byte)> _tenues = [];
    private readonly HashSet<string> _vues = [];

    /// <summary>Clavier déjà en service, quand l'assistant est rouvert : on peut le garder d'un clic.</summary>
    public (string Id, ClavierVu Vu)? Actuel { get; init; }

    public EtapeAssistant Etape { get; private set; }
    /// <summary>L'explication « un seul clavier » est à l'écran.</summary>
    public bool Seul { get; private set; }
    /// <summary>On prépare la touche sur le clavier dessiné, en attendant un vrai second clavier.</summary>
    public bool SansClavier { get; private set; }
    /// <summary>Le clavier déjà en service est gardé : celui pour écrire n'a pas à être montré de nouveau.</summary>
    public bool Garde { get; private set; }
    public string Interface { get; private set; } = "";
    public string Principal { get; private set; } = "";
    public ClavierVu? Vu { get; private set; }
    public bool? Grand { get; private set; }
    public string Lettres { get; private set; } = Disposition.ParDefaut;
    public ActionProposee? Action { get; private set; }
    /// <summary>Touche choisie ; vide tant qu'il n'y en a pas.</summary>
    public string Touche { get; private set; } = "";
    public bool Essayee { get; private set; }
    /// <summary>Ce qui vient d'être refusé, et pourquoi.</summary>
    public string Avis { get; private set; } = "";
    /// <summary>Touches enfoncées pour de vrai sur le second clavier : elles n'auront pas à être vérifiées une seconde fois.</summary>
    public IReadOnlyCollection<string> Vues => _vues;
    public bool AVerifier { get; private set; }
    public bool ModeEssai { get; private set; }

    /// <summary>Écrans à parcourir, sans compter le dernier : la forme ne se demande que si KeyBrad ne la connaît pas.</summary>
    public IReadOnlyList<EtapeAssistant> Etapes => DemanderForme
        ? [EtapeAssistant.Clavier, EtapeAssistant.Forme, EtapeAssistant.Action, EtapeAssistant.Touche]
        : [EtapeAssistant.Clavier, EtapeAssistant.Action, EtapeAssistant.Touche];
    public bool DemanderForme => !SansClavier && Vu?.Plan is null;
    public string Progression => Etape == EtapeAssistant.Fin ? "" : TrF($"Étape {Rang + 1} sur {Etapes.Count}");
    private int Rang => Etapes.TakeWhile(e => e != Etape).Count();

    /// <summary>Les touches du second clavier sont attendues : la fenêtre ne doit pas les prendre pour des clics.</summary>
    public bool Ecoute => Etape == EtapeAssistant.Clavier && !Seul && !ClavierChoisi || Etape == EtapeAssistant.Touche && !SansClavier;
    private bool ClavierChoisi => Interface != "" && (Principal != "" || Garde);

    /// <summary>Des lettres américaines vont avec la forme américaine.</summary>
    public string PlanId => (Grand, Lettres == "US") switch
    {
        (true, false) => PlanClavier.Complet.Id,
        (true, true) => PlanClavier.CompletAnsi.Id,
        (false, false) => PlanClavier.Compact.Id,
        (false, true) => PlanClavier.CompactAnsi.Id,
        _ => "",
    };
    private ClavierVu Dessine => SansClavier ? ecran : Vu ?? ecran;
    public PlanClavier Plan => Dessine.Plan ?? PlanClavier.Trouver(PlanId) ?? PlanClavier.Complet;
    public IReadOnlyDictionary<string, Affectation> TouchesReglees => Dessine.Touches;
    public string Legende(string id) => Dessine.Etiquettes.GetValueOrDefault(id) ?? Disposition.Legende(id, DemanderForme ? Lettres : Dessine.Lettres);
    private string NomTouche(string id) => Dessine.Etiquettes.GetValueOrDefault(id) ?? Disposition.NomComplet(id, DemanderForme ? Lettres : Dessine.Lettres);

    // ---------- Textes ----------

    public string Titre => Etape switch
    {
        EtapeAssistant.Clavier when Seul => Tr("Un seul clavier ? C'est normal au début"),
        EtapeAssistant.Clavier => Tr("Quel clavier deviendra vos boutons ?"),
        EtapeAssistant.Forme => Tr("À quoi ressemble ce clavier ?"),
        EtapeAssistant.Action => Tr("Que fera votre première touche ?"),
        EtapeAssistant.Touche when Touche == "" => Tr("Sur quelle touche ?"),
        EtapeAssistant.Touche when Essayee => Tr("Votre touche répond"),
        EtapeAssistant.Touche => Tr("Essayez-la"),
        _ => Tr("Votre touche est prête"),
    };

    /// <summary>Un guillemet ou un deux-points ne commence jamais une ligne.</summary>
    private static string Lier(string s) => s.Replace("\u00AB ", "\u00AB\u00A0").Replace(" \u00BB", "\u00A0\u00BB").Replace(" :", "\u00A0:").Replace(" ?", "\u00A0?");

    public string Consigne => Lier(Dire());
    private string Dire() => Etape switch
    {
        EtapeAssistant.Clavier when Seul => Tr("Il vous faut un clavier de plus : celui qui devient des boutons ne servira plus à écrire. Un vieux clavier USB suffit. Sur un ordinateur portable, gardez le clavier intégré pour écrire.\n\nEn attendant, vous pouvez préparer une touche sur un clavier dessiné. Elle passera sur le vrai quand vous le brancherez."),
        EtapeAssistant.Clavier when ClavierChoisi => Tr("Les deux claviers sont reconnus."),
        EtapeAssistant.Clavier when Interface != "" => Tr("Bien reçu. Appuyez maintenant sur une lettre du clavier que vous gardez pour écrire. PlagniDeck ne le changera pas."),
        EtapeAssistant.Clavier => Tr("Branchez un second clavier, puis appuyez sur une de ses lettres. PlagniDeck le reconnaîtra."),
        EtapeAssistant.Forme => Tr("Prenez la forme la plus proche. Si la vôtre est différente, vous pourrez dessiner votre clavier plus tard."),
        EtapeAssistant.Action => Tr("Commencez par une action simple. Les sons, textes, raccourcis et jeux se règlent ensuite, en cliquant sur une touche."),
        EtapeAssistant.Touche when Touche == "" => SansClavier ? TrF($"Cliquez sur une touche du dessin pour lui donner l'action « {Action?.Nom} ».")
            : TrF($"Appuyez sur une touche de votre second clavier pour lui donner l'action « {Action?.Nom} »."),
        EtapeAssistant.Touche when Essayee => Action?.Constat is { Length: > 0 } c ? c : SansClavier ? Tr("Pour en prendre une autre, cliquez dessus.") : Tr("Pour en prendre une autre, appuyez dessus."),
        EtapeAssistant.Touche => SansClavier ? TrF($"Cliquez encore une fois sur « {NomTouche(Touche)} ». Pour en prendre une autre, cliquez dessus.")
            : TrF($"Appuyez encore une fois sur « {NomTouche(Touche)} ». Pour en prendre une autre, appuyez dessus."),
        _ when SansClavier => Tr("Quand vous aurez un second clavier, branchez-le et rouvrez cet assistant depuis le menu du clavier, en haut à droite."),
        _ when AVerifier => Tr("Il reste une chose à faire, une seule fois : appuyer sur chaque touche de ce clavier, pour que PlagniDeck les connaisse. Celles qui manquent se passent. Votre touche agira partout juste après."),
        _ => Tr("Elle agit dès que vous êtes dans une autre fenêtre que PlagniDeck. Pour en régler une autre, cliquez dessus sur le dessin."),
    };

    /// <summary>Dernier écran : ce que le mode essai veut dire, et comment en sortir.</summary>
    public string NoteEssai => Etape == EtapeAssistant.Fin && ModeEssai
        ? Lier(Tr("Pour l'instant, ce clavier écrit aussi dans Windows : c'est le mode essai. Pour qu'il n'écrive plus, ouvrez « Configurer le clavier », puis « Réserver ce clavier ».")) : "";

    // ---------- Aller et venir ----------

    public bool PeutAvancer => Etape switch
    {
        EtapeAssistant.Clavier => !Seul && ClavierChoisi,
        EtapeAssistant.Forme => PlanId != "",
        EtapeAssistant.Action => Action is not null,
        EtapeAssistant.Touche => Touche != "",
        _ => false,
    };
    /// <summary>Le dernier écran ne se remonte pas : tout y est enregistré.</summary>
    public bool PeutReculer => Etape is EtapeAssistant.Forme or EtapeAssistant.Action or EtapeAssistant.Touche || Etape == EtapeAssistant.Clavier && (Seul || Interface != "");

    /// <summary>Écran suivant. Depuis la touche, c'est <see cref="Finir"/> qu'il faut, une fois les choix enregistrés.</summary>
    public void Avancer()
    {
        if (!PeutAvancer || Etape == EtapeAssistant.Touche) return;
        Aller(Etapes[Rang + 1]);
    }

    public void Reculer()
    {
        if (!PeutReculer) return;
        if (Etape == EtapeAssistant.Clavier || Rang == 1) { Recommencer(); return; }
        Aller(Etapes[Rang - 1]);
    }

    private void Recommencer()
    {
        (Seul, SansClavier, Garde, Interface, Principal, Vu, Grand) = (false, false, false, "", "", null, null);
        Aller(EtapeAssistant.Clavier);
    }

    private void Aller(EtapeAssistant e)
    {
        (Etape, Avis, Touche, Essayee) = (e, "", "", false);
        _tenues.Clear();
        _vues.Clear();
        Signaler(null);
    }

    /// <summary>Les choix viennent d'être enregistrés.</summary>
    public void Finir(bool aVerifier, bool modeEssai)
    {
        if (Etape != EtapeAssistant.Touche || !PeutAvancer) return;
        (Etape, Avis, AVerifier, ModeEssai) = (EtapeAssistant.Fin, "", aVerifier, modeEssai);
        Signaler(null);
    }

    // ---------- Le clavier ----------

    public void ExpliquerSeul()
    {
        if (Etape != EtapeAssistant.Clavier) return;
        Recommencer();
        Seul = true;
        Signaler(null);
    }

    public void ContinuerSansClavier()
    {
        if (!Seul) return;
        (Seul, SansClavier) = (false, true);
        Aller(EtapeAssistant.Action);
    }

    public void GarderActuel()
    {
        if (Etape != EtapeAssistant.Clavier || Actuel is not { } a) return;
        (Seul, Garde, Principal) = (false, true, "");
        Retenir(a.Id, a.Vu);
        Avancer();
    }

    private void Retenir(string id, ClavierVu vu) => (Interface, Vu, Grand, Lettres) = (id, vu, vu.Grand, vu.Lettres);

    /// <summary>Une touche d'un vrai clavier. Vrai : lancer l'action choisie.</summary>
    public bool Recevoir(FrappeBrute f)
    {
        if (!f.Enfonce)
        {
            // Au relâchement, et seulement d'un appui vu ici : la touche Entrée qui a ouvert l'assistant ne désigne pas un clavier.
            if (_tenues.Remove((f.Interface, f.Usage)) && Etape == EtapeAssistant.Clavier && Ecoute) Designer(f.Interface);
            return false;
        }
        if (!_tenues.Add((f.Interface, f.Usage)) || Etape != EtapeAssistant.Touche || SansClavier) return false; // tenue, Windows la répète
        if (!f.Interface.Equals(Interface, StringComparison.OrdinalIgnoreCase))
        {
            if (f.Interface.Equals(Principal, StringComparison.OrdinalIgnoreCase)) Refuser(Tr("Cette touche vient du clavier que vous gardez pour écrire. Appuyez sur l'autre."));
            return false;
        }
        if (Plan.DepuisUsage(f.Usage) is not { } p)
        {
            Refuser(Tr("Cette touche n'est pas sur le dessin. Prenez-en une autre, ou revenez en arrière si la forme ne va pas."));
            return false;
        }
        _vues.Add(p.Id);
        return Toucher(p.Id, vraie: true);
    }

    private void Designer(string id)
    {
        if (Interface == "")
        {
            if (refus(id) is { } raison) { Refuser(raison); return; }
            Retenir(id, decrire(id));
        }
        else if (memeAppareil(id, Interface)) { Refuser(Tr("C'est encore le même clavier. Appuyez sur l'autre, celui que vous gardez pour écrire.")); return; }
        else Principal = id;
        Avis = "";
        Signaler(null);
    }

    public void Debrancher(string id)
    {
        if (!id.Equals(Interface, StringComparison.OrdinalIgnoreCase) || Etape == EtapeAssistant.Fin) return;
        _tenues.Clear();
        Refuser(Tr("Ce clavier vient d'être débranché. Rebranchez-le sur la même prise."));
    }

    // ---------- Forme, action, touche ----------

    public void ChoisirForme(bool grand) { Grand = grand; Signaler(null); }
    public void ChoisirLettres(string lettres) { if (Disposition.Legendes.ContainsKey(lettres)) { Lettres = lettres; Signaler(null); } }
    public void ChoisirAction(ActionProposee a) { Action = a; Signaler(null); }

    /// <summary>Un clic sur le clavier dessiné. Vrai : lancer l'action choisie.</summary>
    public bool Cliquer(string id) => Etape == EtapeAssistant.Touche && Toucher(id, vraie: false);

    private bool Toucher(string id, bool vraie)
    {
        // Cliquer choisit, mais ne prouve pas que le vrai clavier répond.
        if (id == Touche) return vraie || SansClavier;
        if (Plan.Touche(id) is not { Muette: false }) return false;
        if (TouchesReglees.ContainsKey(id)) { Refuser(TrF($"« {NomTouche(id)} » a déjà une action. Prenez-en une autre.")); return false; }
        if (!Dessine.Reserve && (Disposition.Remuantes.Contains(id) || Modificateurs.Contains(id))) { Refuser(TrF($"« {NomTouche(id)} » sert à Windows. Prenez plutôt une lettre ou un chiffre.")); return false; }
        (Touche, Essayee, Avis) = (id, false, "");
        Signaler(null);
        return false;
    }

    /// <summary>L'action lancée depuis la touche choisie a marché, ou pas.</summary>
    public void Constater(string? echec)
    {
        if (Etape != EtapeAssistant.Touche || Touche == "") return;
        (Essayee, Avis) = (echec is null, echec ?? "");
        Signaler(null);
    }

    private void Refuser(string pourquoi) { Avis = pourquoi; Signaler(null); }
}
