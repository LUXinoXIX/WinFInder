namespace Finder.Core.Archives;

/// <summary>Ktoré súbory Finder číta ako archív (podľa názvu, bez čítania obsahu) a do ktorých vie baliť.</summary>
public static class ArchiveFormats
{
    // Zložené prípony prvé: „záloha.tar.gz" má kmeň „záloha", nie „záloha.tar".
    private static readonly string[] Extensions =
    {
        ".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst",
        ".zip", ".7z", ".rar", ".tar", ".tgz", ".tbz2", ".tbz", ".txz", ".tzst",
    };

    /// <summary>Prípona archívu (aj zložená, napr. „.tar.gz"), alebo null.</summary>
    public static string? ExtensionOf(string name) =>
        Extensions.FirstOrDefault(e => name.Length > e.Length && name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    public static bool IsArchive(string name) => ExtensionOf(name) is not null;

    public static bool IsZip(string name) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Názov bez prípony archívu; pri viacdielnom RAR aj bez „.part1".</summary>
    public static string Stem(string name)
    {
        var extension = ExtensionOf(name);
        if (extension is null) return Path.GetFileNameWithoutExtension(name);
        var stem = name[..^extension.Length];
        if (extension == ".rar" && PartNumber(stem) is { } part && part.Start > 0) stem = stem[..part.Start];
        return stem;
    }

    private static (int Start, int Number)? PartNumber(string stem)
    {
        var dot = stem.LastIndexOf(".part", StringComparison.OrdinalIgnoreCase);
        return dot >= 0 && int.TryParse(stem[(dot + 5)..], System.Globalization.NumberStyles.None, null, out var n) ? (dot, n) : null;
    }
}

/// <summary>Formáty, do ktorých Finder balí sám (ZIP robí Windows; RAR sa vytvárať nesmie – licencia).</summary>
public enum PackFormat { SevenZip, TarGz, Tar }
