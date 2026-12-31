namespace Finder.Core.Navigation;

public sealed record PathSegment(string Name, string FullPath);

/// <summary>Rozdelí cestu na klikateľné časti (dolná cestná lišta, adresný riadok).</summary>
public static class PathSegments
{
    public static IReadOnlyList<PathSegment> Split(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (Remote.RemotePath.IsRemote(path)) return Remote.RemotePath.Segments(path);
        path = VirtualPlaces.NormalizeLinux(path.Replace('/', '\\'));
        // Virtuálne miesto (Tento počítač, Sieť, Linux, Kôš) je jeden segment.
        if (VirtualPlaces.Title(path) is { } title) return new[] { new PathSegment(title, path.TrimEnd('\\')) };
        var p = path;
        // Počítač v sieti (\\Mac): Sieť › Mac.
        if (VirtualPlaces.IsUncServer(p))
        {
            var server = p.Trim('\\');
            return new[] { new PathSegment(T("Sieť"), VirtualPlaces.Network), new PathSegment(server, $@"\\{server}") };
        }
        string rootName;
        string[] rest;

        if (p.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var parts = p.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) throw new ArgumentException(T("Neplatná UNC cesta."), nameof(path));
            rootName = $@"\\{parts[0]}\{parts[1]}";
            rest = parts[2..];
        }
        else if (p.Length >= 2 && p[1] == ':')
        {
            rootName = p[..2];
            rest = p[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        }
        else
        {
            throw new ArgumentException(T("Cesta musí začínať diskom (C:\\) alebo UNC cestou."), nameof(path));
        }

        var current = rootName + "\\";
        var result = new List<PathSegment>();
        if (VirtualPlaces.IsInLinux(current))
        {
            // Distribúcia WSL: Linux › Ubuntu › home (nie „\\wsl.localhost\Ubuntu").
            result.Add(new PathSegment("Linux", VirtualPlaces.Linux));
            rootName = DriveGroups.ShareName(rootName);
        }
        result.Add(new PathSegment(rootName, current));
        foreach (var part in rest)
        {
            current += (current.EndsWith('\\') ? "" : "\\") + part;
            result.Add(new PathSegment(part, current));
        }
        return result;
    }

    public static string? Parent(string path)
    {
        var segments = Split(path);
        return segments.Count <= 1 ? null : segments[^2].FullPath;
    }
}
