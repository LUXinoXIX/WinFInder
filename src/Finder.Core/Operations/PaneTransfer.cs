namespace Finder.Core.Operations;

/// <summary>
/// Tlačidlá „Kopírovať vpravo" / „Presunúť vpravo" pri dvoch paneloch: čo sa dá preniesť do priečinka druhého panela.
/// </summary>
public static class PaneTransfer
{
    /// <summary>Kopírovať sa dá všade okrem priečinka samotného a jeho podpriečinka (kópia do toho istého priečinka = duplikát).</summary>
    public static bool CanCopy(IReadOnlyList<string> sources, string? target) =>
        target is not null && DropRules.Decide(sources, target, ctrl: true, shift: false, alt: false) == DropAction.Copy;

    /// <summary>Presun navyše nedáva zmysel tam, kde už položky sú.</summary>
    public static bool CanMove(IReadOnlyList<string> sources, string? target) =>
        target is not null && DropRules.Decide(sources, target, ctrl: false, shift: true, alt: false) == DropAction.Move;

    /// <summary>
    /// Je cieľ na obrazovke vpravo? Pri písme sprava doľava (hebrejčina, arabčina) je druhý panel vľavo.
    /// </summary>
    public static bool TargetIsOnRight(bool secondPaneActive, bool rightToLeft) => secondPaneActive == rightToLeft;
}
