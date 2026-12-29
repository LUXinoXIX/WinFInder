namespace Finder.Core.Navigation;

/// <summary>
/// Virtuálne miesta, ktoré sa otvárajú priamo vo Finderi (nie v Prieskumníkovi): Tento počítač (disky),
/// Sieť (počítače a zdieľané priečinky), Linux (distribúcie WSL) a Kôš. Cesty majú tvar ako v Prieskumníkovi („shell:…").
/// </summary>
public static class VirtualPlaces
{
    public const string ThisPc = "shell:MyComputerFolder";
    public const string Network = "shell:NetworkPlacesFolder";
    public const string RecycleBin = "shell:RecycleBinFolder";

    /// <summary>Linux (WSL) ako v Prieskumníkovi: obsahom sú nainštalované distribúcie, súbory sú v <c>\\wsl.localhost\Ubuntu\…</c></summary>
    public const string Linux = @"\\wsl.localhost";

    /// <summary>Starší zápis toho istého miesta (<c>\\wsl$\Ubuntu</c>).</summary>
    private const string LinuxLegacy = @"\\wsl$";

    public static bool IsVirtual(string? path) => path is not null && Title(path) is not null;

    public static string? Title(string path) =>
        Is(path, ThisPc) ? T("Tento počítač") : Is(path, Network) ? T("Sieť") : Is(path, RecycleBin) ? T("Kôš")
        : Is(path, Linux) || Is(path, LinuxLegacy) ? "Linux" : null;

    public static bool Is(string? path, string place) => string.Equals(path?.TrimEnd('\\'), place, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Cesta v distribúcii WSL (<c>\\wsl.localhost\Ubuntu\home</c>). Pozor: aj obyčajné overenie existencie takej cesty
    /// distribúciu spustí (sekundy, pamäť), preto sa na pozadí nemá robiť.
    /// </summary>
    public static bool IsInLinux(string? path) =>
        path?.TrimEnd('\\') is { } p && (p.StartsWith(Linux + "\\", StringComparison.OrdinalIgnoreCase)
                                              || p.StartsWith(LinuxLegacy + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary><c>\\wsl$\…</c> → <c>\\wsl.localhost\…</c> (jeden zápis pre stĺpce, ľavý panel aj históriu); iné cesty nezmenené.</summary>
    public static string NormalizeLinux(string path) =>
        Is(path, LinuxLegacy) || path.StartsWith(LinuxLegacy + "\\", StringComparison.OrdinalIgnoreCase) ? Linux + path[LinuxLegacy.Length..] : path;

    /// <summary>Počítač v sieti bez zdieľaného priečinka („\\Mac"): jeho obsah sú zdieľané priečinky.</summary>
    public static bool IsUncServer(string? path)
    {
        if (path is null || !path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal)) return false;
        return path[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries).Length == 1;
    }

    /// <summary>Počítač z UNC cesty: <c>\\Mac\Home\a</c> → <c>\\Mac</c>. Inak null.</summary>
    public static string? UncServer(string? path)
    {
        if (DriveGroups.UncShareRoot(path) is not { } share) return IsUncServer(path) ? path!.TrimEnd('\\') : null;
        return share[..share.IndexOf('\\', 2)];
    }

    /// <summary>
    /// Obsah Siete: počítače, ktoré našiel Windows, doplnené o počítače zo sieťových jednotiek a zdieľaných priečinkov
    /// (napr. \\Mac v Parallels, keď je zisťovanie siete vypnuté alebo ešte nič nenašlo). Bez duplicít.
    /// </summary>
    public static IReadOnlyList<Models.FileSystemItem> MergeServers(IEnumerable<Models.FileSystemItem> found, IEnumerable<string> uncPaths)
    {
        var result = found.ToList();
        var known = new HashSet<string>(result.Select(i => i.FullPath.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
        foreach (var path in uncPaths)
        {
            if (IsInLinux(path) || Title(path) is not null) continue;   // WSL nie je počítač v sieti
            if (UncServer(path) is not { } server || !known.Add(server)) continue;
            result.Add(new Models.FileSystemItem(server[2..], server, true, 0, DateTimeOffset.MinValue));
        }
        return result;
    }
}
