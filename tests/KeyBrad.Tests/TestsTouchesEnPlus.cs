using KeyBrad.Core;
using Xunit;

namespace KeyBrad.Tests;

public class TestsTouchesEnPlus
{
    private static readonly HashSet<ushort> Rien = [];
    private static List<ushort> Vks(Dictionary<string, Affectation> d) => [.. d.Values.Select(a => ((EtapeRaccourci)a.Etapes.Single()).Vk)];

    [Fact]
    public void ChacuneLaSienneSansModificateur()
    {
        var d = TouchesEnPlus.Repartir(PlanClavier.Complet, true, Rien);
        Assert.Equal(41, d.Count);
        Assert.Equal(41, Vks(d).Distinct().Count());
        Assert.All(d.Values, a => Assert.True(a.Etapes.Single() is EtapeRaccourci { EnPlus: true, Mods: 0 }));
        Assert.Equal(26, TouchesEnPlus.Repartir(PlanClavier.Complet, false, Rien).Count);
        // Les mieux acceptées d'abord, et les lettres avant Échap ou Maj quand il en manque.
        Assert.Equal(TouchesEnPlus.Pave, Vks(d).Take(15));
        Assert.DoesNotContain(d.Keys, Presets.EstReservee);
        Assert.DoesNotContain(d.Keys, id => PlanClavier.Complet.Touche(id) is not { Muette: false });
    }

    [Fact]
    public void UnDemiClavierEnAPourToutesSesTouches()
    {
        var e = new EditeurDessin();
        KeyBrad.App.ExemplesDessin.Demi(e);
        var plan = PlanClavier.Dessine(e.Dessin);
        Assert.Equal(plan.Touches.Count(t => !t.Muette), TouchesEnPlus.Repartir(plan, true, Rien).Count);
    }

    [Fact]
    public void DeuxClaviersNePartagentRien()
    {
        var un = TouchesEnPlus.Repartir(PlanClavier.Compact, false, Rien);
        var p = new Profil();
        foreach (var (id, a) in un.Take(10)) p.Touches[id] = a;
        var deux = TouchesEnPlus.Repartir(PlanClavier.Complet, false, TouchesEnPlus.Prises([p]));
        Assert.Equal(16, deux.Count);
        Assert.Empty(Vks(deux).Intersect(Vks(un).Take(10)));
    }

    [Fact]
    public void RefuseeParLeJeuUneAutreSorte()
    {
        static string Sorte(ushort? v) => v is not { } x ? "" : TouchesEnPlus.Pave.Contains(x) ? "pavé" : TouchesEnPlus.Fonctions.Contains(x) ? "F" : "rare";
        Assert.Equal("pavé", Sorte(TouchesEnPlus.Autre(0x7C, Rien, true)));
        // Pavé pas coché : le clavier habituel s'en sert peut-être, il vient en dernier.
        Assert.Equal("rare", Sorte(TouchesEnPlus.Autre(0x7C, Rien, false)));
        Assert.Equal("pavé", Sorte(TouchesEnPlus.Autre(0x0C, Rien, false)));
        Assert.Equal("rare", Sorte(TouchesEnPlus.Autre(0x60, Rien, true)));
        Assert.Null(TouchesEnPlus.Autre(0x7C, TouchesEnPlus.Reserve(true).ToHashSet(), true));
    }

    /// <summary>Tout est distribué : c'est le cas ordinaire, et il faut pouvoir changer quand même.</summary>
    [Fact]
    public void ToutDistribueOnEchange()
    {
        var p = new Profil();
        foreach (var (id, a) in TouchesEnPlus.Repartir(PlanClavier.Complet, true, Rien)) p.Touches[id] = a;
        var r = p.Touches.Values.Select(a => (EtapeRaccourci)a.Etapes[0]).First(e => e.Vk == 0x7C);
        var x = TouchesEnPlus.Echange(r, p, PlanClavier.Complet)!.Value;
        Assert.Contains(x.Etape.Vk, TouchesEnPlus.Pave);
        Assert.Same(p.Touches[x.Id].Etapes[0], x.Etape);
        Assert.Null(TouchesEnPlus.Echange(r, new Profil { Touches = { ["L1"] = new() { Etapes = [r] } } }, PlanClavier.Complet));
    }

    [Fact]
    public void LesRaresOntUnNomEtSePartagent()
    {
        Assert.All(TouchesEnPlus.Reserve(true), v => Assert.Contains(TouchesWindows.Toutes, t => t.Vk == v));
        Assert.Equal(TouchesWindows.Toutes.Count, TouchesWindows.Toutes.Select(t => t.Vk).Distinct().Count());
        Assert.Equal("Rare 1", TouchesWindows.Nom(0x0C));
        var p = new Profil { Nom = "x" };
        foreach (var (id, a) in TouchesEnPlus.Repartir(PlanClavier.Complet, true, Rien)) p.Touches[id] = a;
        var lu = Presets.AnalyserEnLigne(Stockage.Serialiser(Presets.Creer(p, new FicheClavier { Plan = PlanClavier.Complet.Id }, "FR", "x", "", false, out var ecartees)));
        Assert.Equal((0, 41), (ecartees, lu.Touches.Count));
    }
}
