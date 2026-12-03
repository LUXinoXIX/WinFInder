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
    public static IReadOnlyList<string> Plan(IReadOnlyList<string> names, IReadOnlyList<bool> isDirectory, BatchRenameOptions options)
    {
        var result = new List<string>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var (stem, ext) = Split(names[i], isDirectory[i]);
            var number = options.StartAt + i;
            var newStem = options.Mode switch
            {
                BatchRenameMode.Replace => options.Find.Length == 0
                    ? stem
                    : stem.Replace(options.Find, options.ReplaceWith, StringComparison.OrdinalIgnoreCase),
                BatchRenameMode.Add => options.After ? stem + options.Text : options.Text + stem,
                BatchRenameMode.Format => FormatName(options, number),
                _ => stem,
            };
            result.Add(newStem.Trim() + ext);
        }
        return result;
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
