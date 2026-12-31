using Finder.Core.Navigation;

namespace Finder.Core.Operations;

public enum DropAction
{
    None,
    Move,
    Copy,
    Link,
}

/// <summary>
/// Čo urobí pustenie súborov na priečinok (ako vo Finderi a v Prieskumníkovi): na tom istom disku presun, na inom kópia;
/// Ctrl = kópia, Shift = presun, Alt alebo Ctrl+Shift = odkaz. Priečinok sa nedá pustiť do seba ani do svojho podpriečinka.
/// </summary>
public static class DropRules
{
    public static DropAction Decide(IReadOnlyList<string> sources, string target, bool ctrl, bool shift, bool alt)
    {
        if (sources.Count == 0 || string.IsNullOrEmpty(target) || VirtualPlaces.IsVirtual(target)) return DropAction.None;
        var normalizedTarget = Trim(target);
        foreach (var source in sources)
        {
            var s = Trim(source);
            if (s.Equals(normalizedTarget, StringComparison.OrdinalIgnoreCase)) return DropAction.None;   // na seba
            if (normalizedTarget.StartsWith(s + "\\", StringComparison.OrdinalIgnoreCase)) return DropAction.None;   // do vlastného podpriečinka
        }

        // Na server ani z neho sa odkaz vytvoriť nedá.
        var remote = Remote.RemotePath.IsRemote(target) || sources.Any(Remote.RemotePath.IsRemote);
        if (alt || (ctrl && shift)) return remote ? DropAction.None : DropAction.Link;
        if (ctrl) return DropAction.Copy;
        var allHere = sources.All(s => string.Equals(Parent(s), normalizedTarget, StringComparison.OrdinalIgnoreCase));
        if (shift) return allHere ? DropAction.None : DropAction.Move;
        if (allHere) return DropAction.None;   // pustené tam, odkiaľ sa ťahalo
        return sources.All(s => SameVolume(s, normalizedTarget)) ? DropAction.Move : DropAction.Copy;
    }

    /// <summary>Koreň zväzku: „C:" alebo „\\server\share". Null pre neznáme cesty.</summary>
    public static string? Volume(string path)
    {
        if (Remote.RemotePath.Root(path) is { } server) return server;
        var p = path.Replace('/', '\\');
        if (p.Length >= 2 && char.IsLetter(p[0]) && p[1] == ':') return char.ToUpperInvariant(p[0]) + ":";
        return DriveGroups.UncShareRoot(p)?.ToLowerInvariant();
    }

    private static bool SameVolume(string a, string b) => Volume(a) is { } va && va == Volume(b);

    private static string Trim(string path) => path.Length > 3 ? path.TrimEnd('\\', '/') : path;

    private static string? Parent(string path)
    {
        var p = Trim(path);
        var index = p.LastIndexOf('\\');
        if (index < 0) return null;
        var parent = p[..index];
        return parent.Length == 2 && parent[1] == ':' ? parent + "\\" : parent;
    }
}
