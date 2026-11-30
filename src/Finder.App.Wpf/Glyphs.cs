namespace FinderApp;

/// <summary>
/// Šípky Segoe Fluent Icons, ktoré závisia od smeru písania. Symboly písma sa pri hebrejčine a arabčine
/// nezrkadlia (zrkadlí sa len rozloženie), preto sa pri písaní sprava doľava vyberie opačná šípka.
/// V XAML: <c>Text="{x:Static local:Glyphs.Forward}"</c>.
/// </summary>
public static class Glyphs
{
    /// <summary>› (ďalej, do priečinka, oddeľovač cesty).</summary>
    public static string Forward => Loc.IsRightToLeft ? "" : "";

    /// <summary>‹ (späť, predchádzajúca).</summary>
    public static string Backward => Loc.IsRightToLeft ? "" : "";

    /// <summary>Šípka Späť (←).</summary>
    public static string BackArrow => Loc.IsRightToLeft ? "" : "";

    /// <summary>Šípka Dopredu (→).</summary>
    public static string ForwardArrow => Loc.IsRightToLeft ? "" : "";
}
