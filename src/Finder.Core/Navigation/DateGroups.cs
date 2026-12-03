namespace Finder.Core.Navigation;

/// <summary>Skupina pri zoradení podľa dátumu (ako vo Finderi). Menší <see cref="Rank"/> = novšie.</summary>
public sealed record DateGroup(int Rank, string Title);

/// <summary>
/// Oddeľovače pri zoradení podľa dátumu: Dnes, Včera, Predchádzajúcich 7 dní, Predchádzajúcich 30 dní,
/// potom mesiace tohto roka a staršie roky. Počíta sa v miestnom čase.
/// </summary>
public static class DateGroups
{
    /// <summary>Názov mesiaca v jazyku aplikácie, s veľkým začiatočným písmenom (nominatív).</summary>
    private static string Month(int month)
    {
        var name = Loc.Culture.DateTimeFormat.GetMonthName(month);
        return name.Length > 0 ? char.ToUpper(name[0], Loc.Culture) + name[1..] : name;
    }

    public static DateGroup Of(DateTimeOffset modified, DateTime nowLocal)
    {
        var today = nowLocal.Date;
        var day = modified.ToLocalTime().Date;
        if (day >= today) return new DateGroup(0, T("Dnes"));
        if (day == today.AddDays(-1)) return new DateGroup(1, T("Včera"));
        if (day > today.AddDays(-7)) return new DateGroup(2, T("Predchádzajúcich 7 dní"));
        if (day > today.AddDays(-30)) return new DateGroup(3, T("Predchádzajúcich 30 dní"));
        if (day.Year == today.Year) return new DateGroup(4 + (12 - day.Month), Month(day.Month));
        return new DateGroup(100 + (today.Year - day.Year), day.Year.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
