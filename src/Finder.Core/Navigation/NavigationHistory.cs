namespace Finder.Core.Navigation;

public sealed class NavigationHistory
{
    private readonly List<string> _entries = new();
    private int _index = -1;

    public string? Current => _index >= 0 ? _entries[_index] : null;
    public bool CanGoBack => _index > 0;
    public bool CanGoForward => _index >= 0 && _index < _entries.Count - 1;

    public void Visit(string path)
    {
        if (Current is not null && Same(Current, path)) return;
        if (_index < _entries.Count - 1) _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
        _entries.Add(path);
        _index = _entries.Count - 1;
    }

    public string? Back() => CanGoBack ? _entries[--_index] : null;

    public string? Forward() => CanGoForward ? _entries[++_index] : null;

    private static bool Same(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string p) => p.Length > 3 ? p.TrimEnd('\\', '/') : p;
}
