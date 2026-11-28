namespace Finder.Core.Navigation;

/// <summary>
/// História späť/dopredu. Každý záznam má cestu a koreň stĺpcového zobrazenia,
/// aby sa Späť vrátilo presne na to, čo bolo vidieť (rovnaký prvý stĺpec).
/// </summary>
public sealed class NavigationHistory
{
    private readonly List<(string Path, string? Root)> _entries = new();
    private int _index = -1;

    public string? Current => _index >= 0 ? _entries[_index].Path : null;
    public string? CurrentRoot => _index >= 0 ? _entries[_index].Root : null;
    public bool CanGoBack => _index > 0;
    public bool CanGoForward => _index >= 0 && _index < _entries.Count - 1;

    public void Visit(string path, string? root = null)
    {
        if (Current is not null && Same(Current, path))
        {
            _entries[_index] = (_entries[_index].Path, root ?? _entries[_index].Root);
            return;
        }
        if (_index < _entries.Count - 1) _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
        _entries.Add((path, root));
        _index = _entries.Count - 1;
    }

    public string? Back() => CanGoBack ? _entries[--_index].Path : null;

    public string? Forward() => CanGoForward ? _entries[++_index].Path : null;

    internal static bool Same(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string p)
    {
        p = p.Replace('/', '\\');
        return p.Length > 3 ? p.TrimEnd('\\') : p;
    }
}
