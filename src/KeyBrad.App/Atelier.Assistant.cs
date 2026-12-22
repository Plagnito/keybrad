using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>L'assistant de démarrage : ce qu'il lit avant de commencer, et ce qu'il enregistre à la fin, d'un seul coup.</summary>
public sealed partial class Atelier
{
    /// <summary>Faux dans les essais et les images : aucun vrai clavier n'y est écouté.</summary>
    internal bool Materiel => _materiel;

    public bool AssistantAOuvrir => Assistant.DoitSOuvrir(Reglages);

    /// <summary>Passé, fermé ou terminé : il ne s'ouvre plus de lui-même.</summary>
    public void RetenirAssistantVu()
    {
        if (Reglages.AssistantVu) return;
        Reglages.AssistantVu = true;
        Planifier();
    }

    public Assistant NouvelAssistant() => new(PiloteClavier.Refus, PiloteClavier.MemeAppareil, Decrire, new("", Plan, Variante) { Touches = _profil.Touches, Etiquettes = Fiche.Etiquettes })
    {
        Actuel = Reglages.Actif == "" ? null : (Reglages.Clavier, Decrire(Reglages.Actif, Fiche)),
    };

    /// <summary>Un clavier que l'on vient de montrer : sa fiche s'il en a une, sinon ce que son nom apprend.</summary>
    internal ClavierVu Decrire(string id)
    {
        var nom = PiloteClavier.NomUsb(id) ?? "";
        var cle = PiloteClavier.Cle(id, nom);
        if (Reglages.Claviers.TryGetValue(cle, out var f)) return Decrire(cle, f);
        var (raspberry, variante) = (PiloteClavier.EstRaspberry(nom), PiloteClavier.VarianteDepuisNom(nom));
        return new(nom, variante is null ? null : PlanClavier.Raspberry(variante), variante ?? Disposition.ParDefaut)
        {
            Grand = raspberry ? false : null,
            // Le premier clavier reçoit ce qui a été préparé à l'écran : voir Inscrire.
            Touches = Reglages.Actif == "" ? _profil.Touches : [],
            Etiquettes = Reglages.Actif == "" ? Fiche.Etiquettes : [],
        };
    }

    private ClavierVu Decrire(string cle, FicheClavier f) =>
        new(f.Nom, f.PlanNomme(f.Plan)?.Avec(f.Ajoutees, f.Codes), f.Legendes != "AUTO" ? f.Legendes : PiloteClavier.VarianteDepuisNom(f.Nom) ?? Disposition.ParDefaut)
        {
            Reserve = LireClavier(f.Interface) is { Reservee: true },
            Touches = f.Profils.First(p => p.Id == f.ProfilActif).Touches,
            Etiquettes = f.Etiquettes,
        };

    /// <summary>Enregistre les choix. Rien n'est remplacé : ni un profil, ni une touche réglée, ni le plan d'un clavier connu.</summary>
    public void Adopter(Assistant x)
    {
        if (x is not { Etape: EtapeAssistant.Touche, PeutAvancer: true, Action: { } action }) return;
        if (!x.SansClavier)
        {
            // Lu avant : une fois le clavier inscrit, sa forme n'est plus à demander.
            var (forme, lettres) = (x.DemanderForme, x.Lettres);
            if (!x.Garde) ChoisirClavier(x.Interface, x.Principal, x.Vu!.Nom);
            if (forme)
            {
                Reglages.Legendes = PiloteClavier.VarianteDepuisNom(Fiche.Nom) == lettres ? "AUTO" : lettres;
                ChoisirPlan(x.PlanId);
                ActualiserLegendes();
            }
            // Sans pilote changé : le clavier agit, et écrit encore dans Windows. Le réserver reste un autre geste, avec son accord.
            if (LireClavier(Reglages.Clavier) is { Present: true, Normale: true }) Reglages.ModeEssai = true;
            if (!VerificationFaite(ClavierReserve))
            {
                var r = Fiche.Releve ??= new() { Date = DateTime.Now };
                r.Vues = [.. r.Vues.Union(x.Vues)];
            }
        }
        _profil.Touches.TryAdd(x.Touche, action.Creer());
        ChargerProfil();
        Planifier();
        ActualiserClavier();
        x.Finir(aVerifier: !x.SansClavier && !VerificationFaite(ClavierReserve), modeEssai: !x.SansClavier && Reglages.ModeEssai && !ClavierReserve);
    }
}
