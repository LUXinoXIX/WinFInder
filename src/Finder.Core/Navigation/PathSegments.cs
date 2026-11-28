namespace Finder.Core.Navigation;

public sealed record PathSegment(string Name, string FullPath);

/// <summary>Rozdelí cestu na klikateľné časti (dolná cestná lišta, adresný riadok).</summary>
public static class PathSegments
{
    public static IReadOnlyList<PathSegment> Split(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var p = path.Replace('/', '\\');
        string rootName;
        string[] rest;

        if (p.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var parts = p.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) throw new ArgumentException("Neplatná UNC cesta.", nameof(path));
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
            throw new ArgumentException("Cesta musí začínať diskom (C:\\) alebo UNC cestou.", nameof(path));
        }

        var current = rootName + "\\";
        var result = new List<PathSegment> { new(rootName, current) };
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
