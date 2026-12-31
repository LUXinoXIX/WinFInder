using System.Globalization;
using System.Text.RegularExpressions;

namespace Finder.Core.Operations;

/// <summary>Spôsob hromadného premenovania (ako „Premenovať N položiek…" vo Finderi).</summary>
public enum BatchRenameMode
{
    /// <summary>Nahradiť text v názve.</summary>
    Replace,
    /// <summary>Pridať text pred alebo za názov.</summary>
    Add,
    /// <summary>Nový názov + poradové číslo.</summary>
    Format,
    /// <summary>Dátum (odfotenia alebo zmeny) pred názvom, alebo dátum a čas namiesto neho.</summary>
    Date,
}

/// <summary>Formát čísla pri <see cref="BatchRenameMode.Format"/>.</summary>
public enum BatchNumberStyle
{
    /// <summary>1, 2, 3…</summary>
    Index,
    /// <summary>00001, 00002… (počítadlo)</summary>
    Counter,
}

public sealed record BatchRenameOptions(BatchRenameMode Mode)
{
    public string Find { get; init; } = "";
    public string ReplaceWith { get; init; } = "";
    /// <summary><see cref="Find"/> je regulárny výraz, v náhrade platí $1, $2…</summary>
    public bool Regex { get; init; }
    /// <summary>Pri <see cref="BatchRenameMode.Date"/>: nechať pôvodný názov za dátumom (inak dátum a čas bez názvu).</summary>
    public bool KeepName { get; init; } = true;
    public string Text { get; init; } = "";
    /// <summary>Pri <see cref="BatchRenameMode.Add"/>: za názov (inak pred).</summary>
    public bool After { get; init; } = true;
    public string BaseName { get; init; } = "";
    public BatchNumberStyle NumberStyle { get; init; } = BatchNumberStyle.Index;
    public int StartAt { get; init; } = 1;
    /// <summary>Pri <see cref="BatchRenameMode.Format"/>: číslo za názvom (inak pred).</summary>
    public bool NumberAfter { get; init; } = true;
}

/// <summary>
/// Hromadné premenovanie: z názvov a nastavení vypočíta nové názvy. Mení sa len časť bez prípony (ako Finder),
/// priečinky celé. Samotné premenovanie robí UI cez IFileOperation.
/// </summary>
public static class BatchRename
{
    private static readonly char[] Invalid = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    /// <param name="names">Názvy (bez cesty) v poradí, v akom sa číslujú.</param>
    /// <param name="isDirectory">Pre každý názov: priečinok (prípona sa neoddeľuje).</param>
    /// <param name="dates">Dátumy pre režim <see cref="BatchRenameMode.Date"/> (miestny čas).</param>
    public static IReadOnlyList<string> Plan(IReadOnlyList<string> names, IReadOnlyList<bool> isDirectory, BatchRenameOptions options, IReadOnlyList<DateTime>? dates = null)
    {
        var regex = options is { Mode: BatchRenameMode.Replace, Regex: true, Find.Length: > 0 } ? Pattern(options.Find) : null;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var (stem, ext) = Split(names[i], isDirectory[i]);
            var number = options.StartAt + i;
            var newStem = options.Mode switch
            {
                BatchRenameMode.Replace => options.Find.Length == 0 || (options.Regex && regex is null)
                    ? stem
                    : regex is not null ? Replace(regex, stem, options.ReplaceWith)
                    : stem.Replace(options.Find, options.ReplaceWith, StringComparison.OrdinalIgnoreCase),
                BatchRenameMode.Add => options.After ? stem + options.Text : options.Text + stem,
                BatchRenameMode.Format => FormatName(options, number),
                BatchRenameMode.Date when dates is not null => DateName(dates[i], options.KeepName ? stem : null),
                _ => stem,
            };
            var name = newStem.Trim() + ext;
            // Sériové fotky majú rovnakú sekundu: ďalšie dostanú číslo.
            if (options is { Mode: BatchRenameMode.Date, KeepName: false })
                for (var n = 2; !used.Add(name); n++) name = $"{newStem} ({n}){ext}";
            result.Add(name);
        }
        return result;
    }

    /// <summary>Chyba v nastavení (neplatný regulárny výraz), alebo null.</summary>
    public static string? Problem(BatchRenameOptions options) =>
        options is { Mode: BatchRenameMode.Replace, Regex: true, Find.Length: > 0 } && Pattern(options.Find) is null ? T("Regulárny výraz nie je platný.") : null;

    private static Regex? Pattern(string text)
    {
        try
        {
            return new Regex(text, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string Replace(Regex regex, string stem, string with)
    {
        try
        {
            return regex.Replace(stem, with);
        }
        catch (RegexMatchTimeoutException)
        {
            return stem;   // výraz, ktorý by zamrzol okno
        }
    }

    /// <summary>Poradie rok-mesiac-deň, aby sa názvy zoradili podľa času. Dátum, ktorý už na začiatku je, sa nezdvojí.</summary>
    private static string DateName(DateTime date, string? stem)
    {
        if (stem is null) return date.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture);
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return stem.StartsWith(day, StringComparison.Ordinal) ? stem : $"{day} {stem}";
    }

    /// <summary>Chyba plánu (prázdny / neplatný / zdvojený názov), alebo null, ak je v poriadku.</summary>
    public static string? Validate(IReadOnlyList<string> oldNames, IReadOnlyList<string> newNames, IEnumerable<string>? otherNamesInFolder = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var others = new HashSet<string>(otherNamesInFolder ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var old in oldNames) others.Remove(old);
        foreach (var name in newNames)
        {
            if (name.Length == 0 || name[0] == '.' || name.Trim('.').Length == 0) return T("Nový názov nesmie byť prázdny.");
            if (name.IndexOfAny(Invalid) >= 0) return T("Názov nesmie obsahovať znaky \\ / : * ? \" < > |");
            if (!seen.Add(name)) return F("Viac položiek by malo rovnaký názov „{0}“.", name);
            if (others.Contains(name)) return F("Položka s názvom „{0}“ už v priečinku existuje.", name);
        }
        return null;
    }

    private static string FormatName(BatchRenameOptions options, int number)
    {
        var digits = options.NumberStyle == BatchNumberStyle.Counter ? number.ToString("00000") : number.ToString();
        var name = options.BaseName.Trim();
        if (name.Length == 0) return digits;
        return options.NumberAfter ? $"{name} {digits}" : $"{digits} {name}";
    }

    internal static (string Stem, string Ext) Split(string name, bool isDirectory)
    {
        if (isDirectory) return (name, "");
        var dot = name.LastIndexOf('.');
        return dot <= 0 ? (name, "") : (name[..dot], name[dot..]);
    }
}
