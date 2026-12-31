namespace Finder.Core.Navigation;

/// <summary>Prejsť na priečinok (Ctrl+Shift+G ako vo Finderi): ~ = domovský priečinok, / ako \, doplnenie tabulátorom.</summary>
public static class GoToPath
{
    public static string Expand(string input, string home)
    {
        var text = input.Trim().Trim('"');
        if (Remote.RemotePath.IsRemote(text)) return Remote.RemotePath.Normalize(text);   // sftp://meno@server/priečinok
        text = text.Replace('/', '\\');
        if (text == "~") return home;
        if (text.StartsWith("~\\", StringComparison.Ordinal)) return home.TrimEnd('\\') + text[1..];
        return text;
    }

    /// <summary>Rozdelí vstup na rodiča a začiatok názvu („C:\Users\lu" → „C:\Users\", „lu").</summary>
    public static (string Parent, string Prefix) Split(string expanded)
    {
        var slash = expanded.LastIndexOf('\\');
        return slash < 0 ? ("", expanded) : (expanded[..(slash + 1)], expanded[(slash + 1)..]);
    }

    /// <summary>
    /// Doplnenie: jediná zhoda = celý názov + \; viac zhôd = spoločný začiatok. Null = nič nové.
    /// </summary>
    public static string? Complete(string expanded, IEnumerable<string> childFolders)
    {
        var (parent, prefix) = Split(expanded);
        if (parent.Length == 0) return null;
        var matches = childFolders.Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        if (matches.Count == 0) return null;
        if (matches.Count == 1) return parent + matches[0] + "\\";
        var common = matches[0];
        foreach (var m in matches.Skip(1))
        {
            var i = 0;
            while (i < common.Length && i < m.Length && char.ToLowerInvariant(common[i]) == char.ToLowerInvariant(m[i])) i++;
            common = common[..i];
        }
        return common.Length > prefix.Length ? parent + common : null;
    }
}
