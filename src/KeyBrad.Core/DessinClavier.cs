namespace KeyBrad.Core;

/// <summary>Une touche d'un clavier dessiné par l'utilisateur. Les mesures sont en largeurs de touche ordinaire.</summary>
public sealed class ToucheDessin
{
    /// <summary>Nom stable : celui des plans fournis pour une touche courante, « X.. » pour une autre, « Z.. » sans code.</summary>
    public string Id { get; set; } = "";
    /// <summary>Code envoyé ; 0 pour une touche qui n'arrive pas jusqu'à KeyBrad, comme Fn.</summary>
    public byte Code { get; set; }
    public double Largeur { get; set; } = 1;
    /// <summary>Vide laissé avant elle.</summary>
    public double Avant { get; set; }
    /// <summary>2 pour une touche sur deux rangées, comme le + du pavé numérique.</summary>
    public double Hauteur { get; set; } = 1;
    /// <summary>Ancienne écriture (0.15.0), lue et jamais réécrite.</summary>
    public bool Haute { set { if (value) Hauteur = 2; } }
    /// <summary>Entrée en équerre des claviers européens.</summary>
    public bool Equerre { get; set; }
}

public sealed class RangeeDessin
{
    /// <summary>Vide laissé au-dessus.</summary>
    public double Ecart { get; set; }
    public List<ToucheDessin> Touches { get; set; } = [];

    /// <summary>Place prise vers le bas : une rangée de petites touches est plus basse, une seule touche haute ne pousse rien.</summary>
    internal double Profondeur
    {
        get
        {
            var h = Touches.Select(t => t.Equerre ? 2 : t.Hauteur).DefaultIfEmpty(1).ToList();
            return h.Max() <= 1 ? h.Max() : Math.Max(1, h.Min());
        }
    }
}

/// <summary>Un clavier décrit rangée par rangée.</summary>
public sealed class DessinClavier
{
    public const int RangeesMax = 12, TouchesMax = 40;
    internal const double TailleMin = .5, LargeurMax = 12, HauteurMax = 4;
    public List<RangeeDessin> Rangees { get; set; } = [];

    public static bool EstSansCode(string id) => id.Length > 1 && id[0] == 'Z' && id[1..].All(char.IsAsciiDigit);

    private static double Borner(double v, double min, double max) => double.IsFinite(v) ? Math.Clamp(Math.Round(v, 2), min, max) : min;

    /// <summary>Remet d'aplomb un dessin abîmé ; null s'il n'a aucune touche qui serve.</summary>
    public DessinClavier? Reparer()
    {
        var ids = new HashSet<string>();
        var codes = new HashSet<byte>();
        bool Garder(ToucheDessin? t)
        {
            if (t is null || string.IsNullOrEmpty(t.Id)) return false;
            // Le nom et le code doivent aller ensemble : les actions sont rangées par nom.
            if (t.Code == 0 ? !EstSansCode(t.Id) : !PlanClavier.EstTouche(t.Code) || t.Id != $"X{t.Code:X2}" && PlanClavier.Complet.DepuisUsage(t.Code)?.Id != t.Id) return false;
            return ids.Add(t.Id) && (t.Code == 0 || codes.Add(t.Code));
        }
        Rangees = [.. (Rangees ?? []).Where(r => r?.Touches is not null).Take(RangeesMax)];
        foreach (var r in Rangees)
        {
            r.Ecart = Borner(r.Ecart, 0, 4);
            r.Touches = [.. r.Touches.Take(TouchesMax).Where(Garder)];
            foreach (var t in r.Touches) (t.Largeur, t.Hauteur, t.Avant) = (Borner(t.Largeur, TailleMin, LargeurMax), Borner(t.Hauteur, TailleMin, HauteurMax), Borner(t.Avant, 0, 24));
        }
        Rangees.RemoveAll(r => r.Touches.Count == 0);
        return codes.Count == 0 ? null : this;
    }

    /// <summary>Reprend le clavier complet, pour n'avoir qu'à le retoucher.</summary>
    public static DessinClavier Complet()
    {
        const double u = PlanClavier.U;
        var d = new DessinClavier();
        foreach (var g in PlanClavier.Complet.Touches.GroupBy(t => t.Y).OrderBy(g => g.Key))
        {
            var r = new RangeeDessin();
            var x = 0.0;
            foreach (var t in g.OrderBy(t => t.X))
            {
                var l = (t.L + PlanClavier.Jeu) / u;
                r.Touches.Add(new() { Id = t.Id, Code = t.Usage, Avant = Math.Round(t.X / u - x, 2), Largeur = Math.Round(l, 2), Hauteur = t.H > u && !t.EstEntree ? 2 : 1, Equerre = t.EstEntree });
                x = t.X / u + l;
            }
            d.Rangees.Add(r);
        }
        if (d.Rangees.Count > 1) d.Rangees[1].Ecart = .2; // sous la rangée des F
        return d;
    }
}

public enum Appui { Ajoutee, DejaLa, Refusee }

/// <summary>
/// Construit un dessin en appuyant sur les touches, de gauche à droite. Sans interface, pour être
/// essayé seul : la fenêtre ne fait que montrer et transmettre.
/// </summary>
public sealed class EditeurDessin
{
    private readonly Stack<(string Json, int Rang, string? Choisie)> _avant = new();

    public DessinClavier Dessin { get; private set; }
    public int Rang { get; private set; }
    public ToucheDessin? Choisie { get; private set; }
    /// <summary>Codes vraiment reçus : ces touches n'ont plus à être vérifiées.</summary>
    public HashSet<byte> Vus { get; } = [];
    public bool PeutAnnuler => _avant.Count > 0;

    public EditeurDessin(DessinClavier? depart = null)
    {
        Dessin = Copier(depart ?? new());
        if (Dessin.Rangees.Count == 0) Dessin.Rangees.Add(new());
        Rang = Dessin.Rangees.Count - 1;
    }

    private static DessinClavier Copier(DessinClavier d) => Stockage.Copier(d);
    private RangeeDessin Rangee => Dessin.Rangees[Rang];
    private IEnumerable<ToucheDessin> Toutes => Dessin.Rangees.SelectMany(r => r.Touches);

    private void Retenir()
    {
        _avant.Push((Stockage.Serialiser(Dessin), Rang, Choisie?.Id));
    }

    public void Annuler()
    {
        if (!_avant.TryPop(out var a)) return;
        Dessin = Stockage.Deserialiser<DessinClavier>(a.Json);
        Rang = a.Rang;
        Choisie = Toutes.FirstOrDefault(t => t.Id == a.Choisie);
    }

    public void Remplacer(DessinClavier d)
    {
        Retenir();
        Dessin = Copier(d);
        if (Dessin.Rangees.Count == 0) Dessin.Rangees.Add(new());
        (Rang, Choisie) = (0, null);
    }

    public void Choisir(string? id)
    {
        Choisie = Toutes.FirstOrDefault(t => t.Id == id);
        if (Choisie is { } c) Rang = Dessin.Rangees.FindIndex(r => r.Touches.Contains(c));
    }

    public void ChoisirRangee(int i)
    {
        if (i >= 0 && i < Dessin.Rangees.Count) (Rang, Choisie) = (i, null);
    }

    /// <summary>Une touche vient d'être enfoncée : elle prend place après la touche choisie, ou au bout de la rangée.</summary>
    public Appui Appuyer(byte code)
    {
        if (!PlanClavier.EstTouche(code)) return Appui.Refusee;
        if (Toutes.FirstOrDefault(t => t.Code == code) is { } la)
        {
            Vus.Add(code);
            Choisir(la.Id);
            return Appui.DejaLa;
        }
        if (Rangee.Touches.Count >= DessinClavier.TouchesMax) return Appui.Refusee;
        // Deux touches courantes peuvent partager un nom selon les fabricants (31 et 32) : la seconde garde son code pour nom.
        var id = PlanClavier.Complet.DepuisUsage(code)?.Id is { } n && Toutes.All(t => t.Id != n) ? n : $"X{code:X2}";
        Inserer(new() { Id = id, Code = code });
        Vus.Add(code);
        return Appui.Ajoutee;
    }

    /// <summary>Une touche que KeyBrad ne reçoit pas : Fn, ou les boutons multimédia de certains claviers.</summary>
    public bool AjouterSansCode()
    {
        if (Rangee.Touches.Count >= DessinClavier.TouchesMax) return false;
        var n = 1;
        while (Toutes.Any(t => t.Id == "Z" + n)) n++;
        Inserer(new() { Id = "Z" + n });
        return true;
    }

    private void Inserer(ToucheDessin t)
    {
        Retenir();
        var l = Rangee.Touches;
        var i = Choisie is { } c && l.Contains(c) ? l.IndexOf(c) + 1 : l.Count;
        if (Modele.TryGetValue(t.Id, out var m))
        {
            var voisine = i > 0 && l[i - 1].Id == m.Voisine;
            (t.Largeur, t.Hauteur, t.Equerre) = (m.Largeur, m.Hauteur, m.Equerre);
            // Ailleurs qu'à sa place européenne, Entrée tient sur une seule rangée.
            if (m.Equerre && !voisine) (t.Largeur, t.Equerre) = (2.25, false);
            if (i > 0)
            {
                // Flèches et pavé numérique s'alignent sur la rangée du dessus ; sinon, le vide ordinaire après la même voisine.
                var fin = l.Take(i).Sum(v => v.Avant + v.Largeur);
                var repere = m.X < Blocs ? null : Dessin.Rangees.Take(Rang).Reverse().Select(r => Abscisse(r, m.X)).FirstOrDefault(x => x is not null);
                t.Avant = repere >= fin ? Math.Round(repere.Value - fin, 2) : voisine ? m.Avant : m.X >= Blocs ? .35 : 0;
            }
        }
        l.Insert(i, t);
        Choisie = t;
    }

    /// <summary>À partir d'ici, sur un clavier ordinaire : navigation, flèches et pavé numérique.</summary>
    private const double Blocs = 15;

    private static double? Abscisse(RangeeDessin r, double colonne)
    {
        var x = 0.0;
        foreach (var t in r.Touches)
        {
            x += t.Avant;
            if (Modele.TryGetValue(t.Id, out var m) && Math.Abs(m.X - colonne) < .01) return x;
            x += t.Largeur;
        }
        return null;
    }

    private static readonly Dictionary<string, (double X, string? Voisine, double Avant, double Largeur, double Hauteur, bool Equerre)> Modele =
        DessinClavier.Complet().Rangees.SelectMany(r => r.Touches.Select((t, i) =>
            (t.Id, Valeur: (Math.Round(r.Touches.Take(i).Sum(v => v.Avant + v.Largeur) + t.Avant, 2), i > 0 ? r.Touches[i - 1].Id : null, t.Avant, t.Largeur, t.Hauteur, t.Equerre)))).ToDictionary(x => x.Id, x => x.Valeur);

    /// <summary>Passe à la rangée du dessous, et la crée si c'était la dernière.</summary>
    public bool RangeeSuivante()
    {
        if (Rang < Dessin.Rangees.Count - 1) { ChoisirRangee(Rang + 1); return true; }
        if (Rangee.Touches.Count == 0 || Dessin.Rangees.Count >= DessinClavier.RangeesMax) return false;
        Retenir();
        Dessin.Rangees.Add(new());
        ChoisirRangee(Rang + 1);
        return true;
    }

    /// <summary>Glisse une rangée vide au-dessus : boutons multimédia oubliés au départ, par exemple.</summary>
    public bool RangeeAuDessus()
    {
        if (Rangee.Touches.Count == 0 || Dessin.Rangees.Count >= DessinClavier.RangeesMax) return false;
        Retenir();
        Dessin.Rangees.Insert(Rang, new());
        Choisie = null;
        return true;
    }

    public void SupprimerRangee()
    {
        Retenir();
        Dessin.Rangees.RemoveAt(Rang);
        if (Dessin.Rangees.Count == 0) Dessin.Rangees.Add(new());
        (Rang, Choisie) = (Math.Min(Rang, Dessin.Rangees.Count - 1), null);
    }

    private void Retoucher(Action<ToucheDessin> quoi)
    {
        if (Choisie is not { } c) return;
        Retenir();
        quoi(c);
    }

    public void Elargir(double de) => Retoucher(t => Tailler(t.Largeur + de, t.Hauteur));
    public void Hausser(double de) => Retoucher(t => Tailler(t.Largeur, t.Hauteur + de));

    private (string Id, List<(ToucheDessin Touche, double Avant)> Suivantes, double Largeur)? _prise;

    /// <summary>La touche choisie est prise par un bord : tout le mouvement s'annulera d'un coup.</summary>
    public void Saisir()
    {
        if (Choisie is null) return;
        Retenir();
        Prendre();
    }

    private void Prendre()
    {
        var l = Rangee.Touches;
        _prise = (Choisie!.Id, [.. l.Skip(l.IndexOf(Choisie) + 1).Select(t => (t, t.Avant))], Choisie.Largeur);
    }

    public void Lacher() => _prise = null;

    /// <summary>
    /// Donne sa taille à la touche choisie. Le vide suivant de la rangée absorbe la différence : élargir Entrée
    /// ne déplace pas les flèches. Tout part de l'état d'origine, pour qu'un aller-retour ne laisse pas de trace.
    /// </summary>
    public void Tailler(double largeur, double hauteur)
    {
        if (Choisie is not { } c) return;
        var seule = _prise is null;
        if (seule) Prendre();
        var (_, suivantes, avant) = _prise!.Value;
        c.Largeur = Math.Round(Math.Clamp(largeur, DessinClavier.TailleMin, DessinClavier.LargeurMax), 2);
        c.Hauteur = Math.Round(Math.Clamp(hauteur, DessinClavier.TailleMin, DessinClavier.HauteurMax), 2);
        var reste = c.Largeur - avant;
        foreach (var (t, vide) in suivantes)
        {
            t.Avant = vide > 0 ? Math.Round(Math.Max(0, vide - reste), 2) : 0;
            if (vide > 0) reste = Math.Max(0, reste - vide);
        }
        if (seule) Lacher();
    }

    /// <summary>Donne à toute la rangée la hauteur de la touche choisie : une rangée de petites touches F, par exemple.</summary>
    public void EgaliserHauteur() => Retoucher(c => { foreach (var t in Rangee.Touches.Where(t => !t.Equerre)) t.Hauteur = c.Hauteur; });

    public void Ecarter(double de) => Retoucher(t => t.Avant = Math.Clamp(t.Avant + de, 0, 24));
    /// <summary>Entrée en équerre, ou droite.</summary>
    public void MettreEnEquerre()
    {
        if (Choisie?.Id == "Entree") Retoucher(t => t.Equerre = !t.Equerre);
    }

    public void Espacer(double de)
    {
        Retenir();
        Rangee.Ecart = Math.Clamp(Rangee.Ecart + de, 0, 4);
    }

    public void Deplacer(int de)
    {
        if (Choisie is not { } c || Rangee.Touches.IndexOf(c) is var i && (i + de < 0 || i + de >= Rangee.Touches.Count)) return;
        Retenir();
        Rangee.Touches.RemoveAt(i);
        Rangee.Touches.Insert(i + de, c);
    }

    /// <summary>La touche voisine est choisie ensuite : on peut en retirer plusieurs de suite.</summary>
    public void Supprimer()
    {
        if (Choisie is not { } c) return;
        Retenir();
        var i = Rangee.Touches.IndexOf(c);
        Rangee.Touches.RemoveAt(i);
        Choisie = Rangee.Touches.ElementAtOrDefault(Math.Max(0, i - 1));
    }

    /// <summary>Le dessin prêt à enregistrer, ou null s'il ne contient aucune touche utile.</summary>
    public DessinClavier? Terminer() => Copier(Dessin).Reparer();
}
