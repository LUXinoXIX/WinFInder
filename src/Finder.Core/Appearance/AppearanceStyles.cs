namespace Finder.Core.Appearance;

/// <summary>
/// Rozmery jedného štýlu vzhľadu (bez Windows a bez UI, aby sa dali testovať). Farby štýlu sú v aplikácii
/// v Themes/Styles/&lt;Id&gt;.Light.xaml a .Dark.xaml; tu sú výšky riadkov, zaoblenia a odsadenia.
/// </summary>
/// <param name="Id">Kľúč v nastaveniach a v príkazovom riadku (--style).</param>
/// <param name="RowHeight">Riadok v stĺpcovom zobrazení.</param>
/// <param name="ListRowHeight">Riadok v zobrazení Zoznam a vo výsledkoch hľadania.</param>
/// <param name="SidebarRowHeight">Položka ľavého panela.</param>
/// <param name="ControlRadius">Tlačidlá a prepínače v hornej lište.</param>
/// <param name="RowRadius">Podfarbenie vybraného riadka.</param>
/// <param name="FieldRadius">Adresný riadok a hľadanie (16 = pilulka pri výške 32).</param>
/// <param name="SidebarInset">Odsadenie ľavého panela od okrajov okna (plávajúci panel), 0 = priliehajúci.</param>
/// <param name="SidebarRadius">Zaoblenie plávajúceho ľavého panela.</param>
/// <param name="ContentRadius">Zaoblenie ľavého horného rohu obsahu (obsah ako karta na pozadí okna).</param>
/// <param name="SelectionPill">3 px akcentová čiarka pri vybranej položke.</param>
/// <param name="HasOverlay">Štýl má vlastné farby (slovník nad svetlou / tmavou témou).</param>
public sealed record AppearanceStyle(
    string Id,
    double RowHeight,
    double ListRowHeight,
    double SidebarRowHeight,
    double ControlRadius,
    double RowRadius,
    double FieldRadius,
    double SidebarInset,
    double SidebarRadius,
    double ContentRadius,
    bool SelectionPill,
    bool HasOverlay);

/// <summary>Štýly vzhľadu na výber v Nastaveniach. Klasický = doterajší vzhľad podľa design/README.md.</summary>
public static class AppearanceStyles
{
    /// <summary>Doterajší vzhľad (Windows 11, rozmery z design/tokens.json).</summary>
    public static readonly AppearanceStyle Classic = new("classic", 30, 28, 32, 4, 4, 6, 0, 0, 0, SelectionPill: true, HasOverlay: false);

    /// <summary>Fluent Mica: panel a lišty na jednom tónovanom pozadí, obsah ako zaoblená karta, adresa ako pilulka.</summary>
    public static readonly AppearanceStyle Fluent = new("fluent", 32, 30, 34, 6, 6, 16, 0, 0, 8, SelectionPill: true, HasOverlay: true);

    /// <summary>Finder hybrid: plávajúci zaoblený panel, výber plnou akcentovou farbou bez čiarky, modré priečinky.</summary>
    public static readonly AppearanceStyle Hybrid = new("hybrid", 26, 26, 30, 6, 6, 8, 8, 12, 0, SelectionPill: false, HasOverlay: true);

    /// <summary>Kompaktný: hustejšie riadky, menšie zaoblenia, chladnejšie farby (najmä v tmavej téme).</summary>
    public static readonly AppearanceStyle Compact = new("compact", 26, 24, 28, 4, 4, 6, 0, 0, 0, SelectionPill: true, HasOverlay: true);

    public static IReadOnlyList<AppearanceStyle> All { get; } = [Classic, Fluent, Hybrid, Compact];

    /// <summary>Štýl podľa kľúča (bez ohľadu na veľkosť písmen); neznámy alebo chýbajúci = Klasický.</summary>
    public static AppearanceStyle Get(string? id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Classic;
}
