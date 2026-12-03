using System.Windows.Markup;

namespace FinderApp;

/// <summary>Preložený text v XAML: <c>Text="{local:T 'Nová karta'}"</c> (kľúč = slovenský text, pozri <see cref="Loc"/>).</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string text) : MarkupExtension
{
    public string Text { get; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) => T(Text);
}
