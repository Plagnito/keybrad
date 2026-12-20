using System.Windows.Markup;

namespace KeyBrad.App;

/// <summary>Texte d'une fenêtre dans la langue choisie : {l:T 'Le texte français'}.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string texte) : MarkupExtension
{
    [ConstructorArgument("texte")] public string Texte { get; } = texte;
    public override object ProvideValue(IServiceProvider services) => Tr(Texte);
}
