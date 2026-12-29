using Finder.Core.Navigation;

namespace Finder.Core.Integration;

/// <summary>
/// Čo má Finder otvoriť, keď ho spustí systém alebo iný program namiesto Prieskumníka:
/// <c>FinderForWindows.exe "C:\Priečinok"</c>, <c>/select,"C:\a\súbor.txt"</c> (ako explorer.exe), <c>::{CLSID}</c> pre Tento počítač…
/// <see cref="Folder"/> null = domovský priečinok (Win+E), <see cref="Select"/> = názov položky vo <see cref="Folder"/>,
/// <see cref="Root"/> = prvý stĺpec (karta vytrhnutá do nového okna si ho zachová).
/// </summary>
public sealed record LaunchRequest(string? Folder, string? Select, string? Root = null)
{
    private static readonly Dictionary<string, string> KnownClsids = new(StringComparer.OrdinalIgnoreCase)
    {
        ["{20D04FE0-3AEA-1069-A2D8-08002B30309D}"] = VirtualPlaces.ThisPc,
        ["{645FF040-5081-101B-9F08-00AA002F954E}"] = VirtualPlaces.RecycleBin,
        ["{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}"] = VirtualPlaces.Network,
        ["{B2B4A4D1-2754-4140-A2EB-9A76D9D7CDC6}"] = VirtualPlaces.Linux,
        ["{208D2C60-3AEA-1069-A2D7-08002B30309D}"] = VirtualPlaces.Network,
    };

    /// <summary>
    /// Rozparsuje argumenty. Prepínače Findra (<c>--open</c>, <c>--screenshot</c>…) sa ignorujú (spracuje ich AppOptions).
    /// <paramref name="isFile"/>: existuje súbor? (súbor sa otvorí ako „ukáž v priečinku").
    /// </summary>
    public static LaunchRequest? Parse(IReadOnlyList<string> args, Func<string, bool> isFile)
    {
        // explorer.exe spája prepínače čiarkami: "/select,C:\a b\c.txt" alebo "/select," "C:\a b\c.txt".
        var tokens = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (TakesValue(arg)) i++;
                continue;
            }
            tokens.AddRange(arg.Split(',').Select(t => t.Trim().Trim('"')).Where(t => t.Length > 0));
        }
        if (tokens.Count == 0) return null;

        string? path = null;
        var select = false;
        foreach (var token in tokens)
        {
            if (token.Equals("/select", StringComparison.OrdinalIgnoreCase)) select = true;
            else if (token.StartsWith('/')) continue;   // /e, /n, /root, /separate…
            else path = token;
        }
        if (path is null) return new LaunchRequest(null, null);

        var place = Normalize(path);
        if (VirtualPlaces.IsVirtual(place)) return new LaunchRequest(place, null);
        if (select || isFile(place))
        {
            var parent = PathSegments.Parent(place);
            var name = place.TrimEnd('\\').Split('\\')[^1];
            return parent is null ? new LaunchRequest(place, null) : new LaunchRequest(parent, name);
        }
        return new LaunchRequest(place, null);
    }

    private static bool TakesValue(string option) => option.ToLowerInvariant() is "--open" or "--select" or "--screenshot" or "--theme"
        or "--view" or "--search" or "--sidebar" or "--tab-style" or "--tabs" or "--tag" or "--favorite" or "--session"
        or "--send-keys" or "--context-menu" or "--tooltip" or "--demo-root" or "--icon-size" or "--group" or "--section-order";

    private static string Normalize(string path)
    {
        var p = path.Trim();
        if (p.StartsWith("shell:::", StringComparison.OrdinalIgnoreCase)) p = p[6..];
        if (p.StartsWith("::", StringComparison.Ordinal))
        {
            var clsid = p[2..].Split('\\')[0];
            if (KnownClsids.TryGetValue(clsid, out var place)) return place;
        }
        if (p.Equals("shell:MyComputerFolder", StringComparison.OrdinalIgnoreCase)) return VirtualPlaces.ThisPc;
        if (p.Equals("shell:NetworkPlacesFolder", StringComparison.OrdinalIgnoreCase)) return VirtualPlaces.Network;
        if (p.Equals("shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase)) return VirtualPlaces.RecycleBin;
        if (p.Length == 2 && p[1] == ':') p += "\\";   // "C:" → "C:\"
        return p;
    }
}
