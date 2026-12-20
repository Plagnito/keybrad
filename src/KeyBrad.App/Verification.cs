using KeyBrad.Core;

namespace KeyBrad.App;

public enum EtatVerif { Aucun, Attente, Cible, Vue, Passee }

/// <summary>
/// Relevé des touches d'un clavier : un clavier USB n'annonce pas la liste de ses touches,
/// on ne la connaît qu'en les enfonçant. Rien n'agit pendant ce temps.
/// </summary>
public sealed class Verification : Observable
{
    /// <summary>
    /// Tant que Windows reçoit aussi le clavier, ces touches ouvriraient un menu, une capture d'écran,
    /// ou changeraient un verrou : on les met de côté jusqu'à la réservation.
    /// </summary>
    public static IReadOnlyList<string> Remuantes { get; } = ["Framboise", "LogoD", "Menu", "ImprEcran", "VerrMaj", "VerrNum", "ArretDefil"];

    private readonly string _variante;
    private readonly bool _planSur;
    private readonly Func<string, string?>? _etiquette;
    /// <summary>Plan choisi, plus les touches découvertes en route : une touche inconnue est ajoutée au dessin.</summary>
    public PlanClavier Plan { get; private set; }
    private readonly HashSet<string> _vues, _passees, _aRevoir;
    private readonly HashSet<byte> _tenues = [];
    private readonly SortedSet<string> _fn = [];
    private readonly SortedSet<byte> _inconnues = [];
    private int _max;
    private string _derniere = Tr("aucune pour l'instant");

    /// <param name="planSur">Le modèle est reconnu : inutile de douter du plan.</param>
    public Verification(PlanClavier plan, string variante, bool reserve, ReleveClavier? avant = null, bool planSur = false, Func<string, string?>? etiquette = null)
    {
        _etiquette = etiquette;
        Plan = plan;
        _planSur = planSur;
        _variante = variante;
        Reserve = reserve;
        _vues = [.. avant?.Vues ?? []];
        _passees = [.. avant?.Passees ?? []];
        _aRevoir = reserve ? [] : [.. Remuantes.Where(r => plan.Touche(r) is not null && !_vues.Contains(r) && !_passees.Contains(r))];
    }

    private IEnumerable<string> Exigees => Plan.Touches.Where(t => !t.Muette).Select(t => t.Id);
    private bool Traitee(string id) => _vues.Contains(id) || _passees.Contains(id) || _aRevoir.Contains(id);
    private string Nom(string id) => _etiquette?.Invoke(id) ?? Disposition.NomComplet(id, _variante);
    public bool EstVue(string id) => _vues.Contains(id);

    public bool Reserve { get; }
    public int Total => Exigees.Count() - _aRevoir.Count;
    public int Vues => _vues.Count;
    public string Compte => TrF($"{Vues} sur {Total}");
    public string? Cible => Exigees.FirstOrDefault(t => !Traitee(t));
    public int Reste => Exigees.Count(t => !Traitee(t));
    public bool Terminee => Reste == 0;
    public bool EnCours => !Terminee;
    public string Consigne => Terminee ? (_passees.Count == 0 ? Tr("Toutes les touches répondent") : TrF($"Terminé, {_passees.Count} touche(s) passée(s)"))
        : TrF($"Enfoncez la touche {Nom(Cible!)}, ou une autre");
    /// <summary>Le relevé contredit le plan choisi : on le dit, sans trancher à la place de l'utilisateur.</summary>
    public string? Doute => _planSur ? null
        : Plan.Id == PlanClavier.Compact.Id && _fn.Count >= 4 ? Tr("Ces touches font penser à un clavier complet : changez le plan dans les réglages du clavier si c'est le cas.")
        : Plan.Id == PlanClavier.Complet.Id && Plan.Touches.Count(t => _passees.Contains(t.Id)) >= 12 ? Tr("Beaucoup de touches sont absentes : un plan plus petit conviendrait peut-être mieux.")
        : null;
    public string Avis => Doute ?? (Reserve
        ? Tr("Une touche absente ou cassée ? Passez-la, ou cliquez-la sur le dessin. Rien n'agit pendant la vérification.")
        : Tr("Windows reçoit encore ces touches : enfoncez-les une par une, sans les combiner. ")
          + (_aRevoir.Count == 0 ? "" : string.Join(", ", _aRevoir.Select(Nom)) + Tr(" sont mises de côté, car elles agiraient pour de vrai ; elles seront vérifiées une fois le clavier réservé.")));
    public string LibellePasser => Cible is { } c ? TrF($"Passer {Nom(c)}") : Tr("Passer");
    public string LibelleFinir => Terminee ? Tr("Terminer") : Tr("Continuer plus tard");
    public string Derniere => _derniere;
    public string Ensemble => _max < 2 ? Tr("à mesurer") : TrF($"{_max} au plus");
    public string AvecFn => _fn.Count == 0 ? Tr("rien de particulier") : string.Join(", ", _fn);
    public string Ajoutees => Plan.Ajoutees.Count == 0 ? Tr("aucune") : string.Join(", ", Plan.Ajoutees.Select(u => Nom($"X{u:X2}")));
    public string Inconnues => _inconnues.Count == 0 ? Tr("aucun") : string.Join(", ", _inconnues.Select(u => u.ToString("X2")));

    public EtatVerif Etat(string id) => _vues.Contains(id) ? EtatVerif.Vue : _passees.Contains(id) || _aRevoir.Contains(id) ? EtatVerif.Passee
        : id == Cible ? EtatVerif.Cible : EtatVerif.Attente;

    public void Noter(byte usage, bool enfonce)
    {
        if (!enfonce) { _tenues.Remove(usage); return; }
        _tenues.Add(usage);
        _max = Math.Max(_max, _tenues.Count);
        if (Plan.DepuisUsage(usage) is null && PlanClavier.EstTouche(usage)) Plan = Plan.Avec([.. Plan.Ajoutees, usage]);
        if (Plan.DepuisUsage(usage) is { } p)
        {
            _derniere = TrF($"{Nom(p.Id)} (code {usage:X2})");
            // Même avec Fn ou le pavé intégré, c'est bien cette touche qui répond, et elle agira.
            _vues.Add(p.Id);
            _passees.Remove(p.Id);
            _aRevoir.Remove(p.Id);
            if (!Plan.EstOrdinaire(usage)) _fn.Add($"{Nom(p.Id)} → {usage:X2}");
        }
        else
        {
            _inconnues.Add(usage);
            _derniere = TrF($"touche inconnue (code {usage:X2})");
        }
        Signaler(null);
    }

    /// <summary>Une étiquette a changé : les textes qui la citent aussi.</summary>
    public void Relire() => Signaler(null);

    /// <summary>Le plan a changé en route : un code vient d'être reconnu comme celui d'une touche dessinée.</summary>
    public void Changer(PlanClavier plan, string ajoutee, string touche)
    {
        Plan = plan;
        _vues.Remove(ajoutee);
        _vues.Add(touche);
        _passees.Remove(touche);
        _aRevoir.Remove(touche);
        Signaler(null);
    }

    /// <summary>Passe une touche, ou la redemande si elle l'était déjà.</summary>
    public void Passer(string id)
    {
        if (_vues.Contains(id) || _aRevoir.Contains(id) || Plan.Touche(id) is not { Muette: false }) return;
        if (!_passees.Remove(id)) _passees.Add(id);
        Signaler(null);
    }

    public void PasserLeReste()
    {
        foreach (var t in Exigees.Where(t => !Traitee(t)).ToList()) _passees.Add(t);
        Signaler(null);
    }

    public ReleveClavier Enregistrer() => new()
    {
        Date = DateTime.Now, Terminee = Terminee, Vues = [.. _vues], Passees = [.. _passees], ARevoir = [.. _aRevoir],
    };

    public string Releve() =>
        string.Join(Environment.NewLine,
            Tr("Plan") + Tr(" : ") + $"{Plan.Nom}, {Disposition.Legendes[_variante].Nom}, {(Reserve ? Tr("réservé") : Tr("mode essai"))}",
            Tr("Touches reconnues") + Tr(" : ") + Compte,
            Tr("Passées") + Tr(" : ") + Liste(_passees),
            Tr("Mises de côté") + Tr(" : ") + Liste(_aRevoir),
            Tr("Pas encore vues") + Tr(" : ") + Liste(Exigees.Where(t => !Traitee(t))),
            Tr("Tenues ensemble") + Tr(" : ") + Ensemble,
            Tr("Avec Fn ou le pavé intégré") + Tr(" : ") + AvecFn,
            Tr("Ajoutées au plan") + Tr(" : ") + Ajoutees,
            Tr("Codes hors clavier") + Tr(" : ") + Inconnues);

    private string Liste(IEnumerable<string> ids) => string.Join(", ", ids.Select(Nom)) is { Length: > 0 } s ? s : Tr("aucune");
}
