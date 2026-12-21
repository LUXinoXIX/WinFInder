using Finder.Core.Models;

namespace Finder.Core.Search;

/// <summary>Obdobie pre filter „Zmenené" (ako vo Finderi: Dnes, Tento týždeň…).</summary>
public enum DateRange
{
    Any,
    Today,
    Week,
    Month,
    Year,
}

/// <summary>
/// Hľadanie: slová (bez diakritiky), druh, obdobie zmeny a či sa hľadá aj v obsahu. V texte sa dajú písať filtre
/// <c>druh:pdf</c>, <c>kind:obrázok</c>, <c>zmenené:dnes</c> / <c>týždeň</c> / <c>mesiac</c> / <c>rok</c>.
/// </summary>
public sealed record SearchQuery(string[] Terms, FileKind? Kind = null, DateRange Modified = DateRange.Any, bool Contents = false)
{
    public bool IsEmpty => Terms.Length == 0 && Kind is null && Modified == DateRange.Any;

    public static SearchQuery Parse(string text, FileKind? kind = null, DateRange modified = DateRange.Any, bool contents = false)
    {
        var terms = new List<string>();
        foreach (var token in SearchText.Terms(text))
        {
            var colon = token.IndexOf(':');
            if (colon > 0 && colon < token.Length - 1)
            {
                var key = token[..colon];
                var value = token[(colon + 1)..];
                if (key is "druh" or "kind" or "typ" && FileKinds.FromWord(value) is { } k)
                {
                    kind = k;
                    continue;
                }
                if (key is "zmenene" or "datum" or "date" or "modified" && RangeFromWord(value) is { } r)
                {
                    modified = r;
                    continue;
                }
            }
            terms.Add(token);
        }
        return new SearchQuery(terms.ToArray(), kind, modified, contents);
    }

    private static DateRange? RangeFromWord(string word) => word switch
    {
        "dnes" or "today" => DateRange.Today,
        "tyzden" or "week" => DateRange.Week,
        "mesiac" or "month" => DateRange.Month,
        "rok" or "year" => DateRange.Year,
        _ => null,
    };

    /// <summary>Druh a dátum (bez slov).</summary>
    public bool MatchesFilters(FileSystemItem item, DateTimeOffset now)
    {
        if (Kind is { } kind && FileKinds.Of(item) != kind) return false;
        if (Modified == DateRange.Any) return true;
        var local = now.ToLocalTime();
        var from = Modified switch
        {
            DateRange.Today => new DateTimeOffset(local.Date, local.Offset),
            DateRange.Week => new DateTimeOffset(local.Date.AddDays(-7), local.Offset),
            DateRange.Month => new DateTimeOffset(local.Date.AddMonths(-1), local.Offset),
            _ => new DateTimeOffset(local.Date.AddYears(-1), local.Offset),
        };
        return item.Modified >= from;
    }

    /// <summary>Názov obsahuje všetky slová (alebo nie sú žiadne slová, len filter).</summary>
    public bool MatchesName(string name) => Terms.Length == 0 || SearchText.Matches(name, Terms);

    public static string Title(DateRange range) => range switch
    {
        DateRange.Today => T("Dnes"),
        DateRange.Week => T("Posledných 7 dní"),
        DateRange.Month => T("Posledný mesiac"),
        DateRange.Year => T("Posledný rok"),
        _ => T("Kedykoľvek"),
    };
}
