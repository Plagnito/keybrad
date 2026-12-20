using System.Windows;
using System.Windows.Media;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Un clavier en tout petit, avec les touches réglées allumées.</summary>
public sealed class MiniClavier : FrameworkElement
{
    private static readonly Brush Eteinte = Dessin.Pinceau(Dessin.Couleur("#31363D")), Allumee = Dessin.Pinceau(Dessin.Couleur("#F0B35E"));

    public static readonly DependencyProperty PlanProperty = DependencyProperty.Register(nameof(Plan), typeof(PlanClavier), typeof(MiniClavier),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty TouchesProperty = DependencyProperty.Register(nameof(Touches), typeof(IReadOnlyDictionary<string, string>), typeof(MiniClavier),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public PlanClavier? Plan { get => (PlanClavier?)GetValue(PlanProperty); set => SetValue(PlanProperty, value); }
    /// <summary>Couleur de chaque touche réglée ; vide = couleur ordinaire.</summary>
    public IReadOnlyDictionary<string, string>? Touches { get => (IReadOnlyDictionary<string, string>?)GetValue(TouchesProperty); set => SetValue(TouchesProperty, value); }

    protected override Size MeasureOverride(Size s)
    {
        if (Plan is not { Largeur: > 0 } p) return default;
        var l = double.IsInfinity(s.Width) ? 236 : s.Width;
        return new(l, l * p.Hauteur / p.Largeur);
    }

    protected override void OnRender(DrawingContext d)
    {
        if (Plan is not { Largeur: > 0 } p) return;
        var e = ActualWidth / p.Largeur;
        foreach (var t in p.Touches)
        {
            string? c = null;
            Touches?.TryGetValue(t.Id, out c);
            var b = c is null ? Eteinte : c.Length == 7 ? Dessin.Pinceau(Dessin.Couleur(c)) : Allumee;
            if (t.EstEntree)
            {
                d.DrawRoundedRectangle(b, null, new Rect(t.X * e, t.Y * e, t.L * e, t.HautH * e), 1.5, 1.5);
                d.DrawRoundedRectangle(b, null, new Rect((t.X + t.Retrait) * e, t.Y * e, (t.L - t.Retrait) * e, t.H * e), 1.5, 1.5);
            }
            else d.DrawRoundedRectangle(b, null, new Rect(t.X * e, t.Y * e, t.L * e, t.H * e), 1.5, 1.5);
        }
    }
}
