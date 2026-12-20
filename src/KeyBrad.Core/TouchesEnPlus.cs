namespace KeyBrad.Core;

/// <summary>
/// Un clavier dont chaque touche en envoie une que le clavier habituel n'a pas : un jeu la retient comme n'importe quelle autre.
/// Jamais de combinaison avec Ctrl, Alt ou Maj : un jeu les verrait enfoncés, et s'accroupirait ou courrait.
/// </summary>
public static class TouchesEnPlus
{
    /// <summary>
    /// Absentes des claviers sans pavé numérique, et acceptées par presque tous les jeux. Les quatre opérations d'abord : quand Maj est
    /// tenue, Windows la relâche le temps d'un chiffre du pavé (mesuré le 20/12/2026 avec des touches simulées ; comportement connu d'un vrai pavé), et le joueur cesse de courir.
    /// </summary>
    public static IReadOnlyList<ushort> Pave { get; } = [0x6F, 0x6A, 0x6D, 0x6B, 0x67, 0x68, 0x69, 0x64, 0x65, 0x66, 0x61, 0x62, 0x63, 0x60, 0x6E];
    public static IReadOnlyList<ushort> Fonctions { get; } = [.. Enumerable.Range(0x7C, 12).Select(i => (ushort)i)];
    /// <summary>
    /// Touches d'anciens claviers professionnels : Windows les connaît toutes encore, avec leur code de clavier, quelle que soit la
    /// langue. Les jeux les montrent souvent sans nom. « Aide » vient en dernier : un logiciel pourrait l'ouvrir.
    /// </summary>
    public static IReadOnlyList<(ushort Vk, ushort Code)> Rares { get; } =
        [(0x0C, 0x59), (0xC1, 0x73), (0xC2, 0x7E), (0xEA, 0x5C), (0xEB, 0x7B), (0xE9, 0x71), (0xEE, 0x5A), (0xF1, 0x5B), (0xF9, 0x5D), (0xF5, 0x5E), (0xF3, 0x5F), (0xFB, 0x62), (0xED, 0x6F), (0x2F, 0x63)];

    private static readonly IReadOnlyList<ushort>[] Familles = [Fonctions, Pave, [.. Rares.Select(r => r.Vk)]];
    public static bool En(ushort vk) => Familles.Any(f => f.Contains(vk));

    /// <summary>À donner, la mieux acceptée d'abord.</summary>
    public static IEnumerable<ushort> Reserve(bool pave) => (pave ? Pave : []).Concat(Fonctions).Concat(Familles[2]);

    /// <summary>Ce qu'un profil envoie déjà : deux touches pareilles feraient la même chose dans le jeu.</summary>
    public static HashSet<ushort> Prises(IEnumerable<Profil> profils) =>
        [.. profils.SelectMany(p => p.Touches.Values).SelectMany(a => a.Etapes).OfType<EtapeRaccourci>().Select(r => r.Vk).Where(En)];

    /// <summary>Rangée par rangée. S'il en manque, Échap, Maj, Ctrl et les autres touches de ce genre attendent en dernier.</summary>
    public static Dictionary<string, Affectation> Repartir(PlanClavier plan, bool pave, IReadOnlySet<ushort> prises)
    {
        var reserve = new Queue<ushort>(Reserve(pave).Where(v => !prises.Contains(v)));
        var r = new Dictionary<string, Affectation>();
        foreach (var t in plan.Touches.Where(t => !t.Muette).OrderBy(t => Presets.EstReservee(t.Id)).ThenBy(t => Math.Round(t.Y / PlanClavier.U)).ThenBy(t => t.X))
        {
            if (!reserve.TryDequeue(out var vk)) break;
            r[t.Id] = new() { Etapes = [new EtapeRaccourci { Vk = vk, Maintenir = true }] };
        }
        return r;
    }

    /// <summary>Une autre, d'une autre sorte si possible : un jeu qui refuse F13 refuse sans doute aussi F14.</summary>
    /// <param name="pave">Le pavé numérique fait partie de la réserve : c'est le meilleur recours. Sinon, il vient en dernier.</param>
    public static ushort? Autre(ushort vk, IReadOnlySet<ushort> prises, bool pave)
    {
        foreach (var f in Suivantes(vk, pave)) foreach (var v in f) if (v != vk && !prises.Contains(v)) return v;
        return null;
    }

    /// <summary>Plus rien de libre : la touche du profil avec laquelle échanger, la plus loin possible de celles que l'on règle en premier.</summary>
    public static (string Id, EtapeRaccourci Etape)? Echange(EtapeRaccourci r, Profil p, PlanClavier plan)
    {
        var l = p.Touches.Where(t => plan.Touche(t.Key) is not null).SelectMany(t => t.Value.Etapes.OfType<EtapeRaccourci>().Where(e => e != r && e.EnPlus).Select(e => (t.Key, Etape: e)))
            .OrderByDescending(x => plan.Touche(x.Key)!.Y).ThenByDescending(x => plan.Touche(x.Key)!.X).ToList();
        foreach (var f in Suivantes(r.Vk, p.Touches.Values.SelectMany(a => a.Etapes).OfType<EtapeRaccourci>().Any(e => Pave.Contains(e.Vk))).SkipLast(1))
            if (l.FirstOrDefault(x => f.Contains(x.Etape.Vk)) is { Etape: not null } x) return x;
        return null;
    }

    private static IEnumerable<IReadOnlyList<ushort>> Suivantes(ushort vk, bool pave)
    {
        IReadOnlyList<ushort>[] ordre = pave ? [Familles[0], Familles[1], Familles[2]] : [Familles[0], Familles[2], Familles[1]];
        var ici = Math.Max(0, Array.FindIndex(ordre, f => f.Contains(vk)));
        return Enumerable.Range(1, ordre.Length).Select(i => ordre[(ici + i) % ordre.Length]);
    }
}
