namespace Finder.Core.Tabs;

/// <summary>
/// Karta uložená pri zatvorení: otvorené miesto, koreň stĺpcov a zobrazenie (Columns, List, Icons, Gallery).
/// <paramref name="Second"/>: druhý (pravý) panel, ak je karta rozdelená na dva; <paramref name="SecondActive"/> = pracovalo sa v ňom,
/// <paramref name="SecondView"/> = jeho zobrazenie (staršie uložené relácie ho nemajú: stĺpce).
/// </summary>
public sealed record TabSession(string Path, string? Root = null, string? View = null,
    string? Second = null, string? SecondRoot = null, bool SecondActive = false, string? SecondView = null);

/// <summary>Okno uložené pri zatvorení: karty a index aktívnej karty.</summary>
public sealed record WindowSession(List<TabSession> Tabs, int Active = 0);

/// <summary>
/// Obnovenie okien a kariet po reštarte (ako Finder): pri zatvorení posledného okna alebo odhlásení sa uložia
/// všetky okná, pri ďalšom spustení bez priečinka sa otvoria znova. Miesta, ktoré už neexistujú, sa vynechajú.
/// </summary>
public static class SessionState
{
    public const int MaxWindows = 8;
    public const int MaxTabs = 20;

    /// <summary>Okná na obnovenie: len existujúce miesta, bez prázdnych okien, s platným indexom aktívnej karty.</summary>
    public static List<WindowSession> Prepare(IEnumerable<WindowSession>? saved, Func<string, bool> exists)
    {
        var result = new List<WindowSession>();
        if (saved is null) return result;
        foreach (var window in saved)
        {
            if (window?.Tabs is null) continue;
            var tabs = new List<TabSession>();
            var active = 0;
            for (var i = 0; i < window.Tabs.Count && tabs.Count < MaxTabs; i++)
            {
                var tab = window.Tabs[i];
                if (tab is null || string.IsNullOrWhiteSpace(tab.Path) || !Exists(exists, tab.Path)) continue;
                if (i == window.Active) active = tabs.Count;
                else if (i < window.Active) active = tabs.Count + 1;
                var root = tab.Root is { } r && Exists(exists, r) ? r : null;
                var second = tab.Second is { } s && !string.IsNullOrWhiteSpace(s) && Exists(exists, s) ? s : null;
                var secondRoot = second is not null && tab.SecondRoot is { } sr && Exists(exists, sr) ? sr : null;
                tabs.Add(tab with { Root = root, Second = second, SecondRoot = secondRoot, SecondActive = second is not null && tab.SecondActive, SecondView = second is null ? null : tab.SecondView });
            }
            if (tabs.Count == 0) continue;
            result.Add(new WindowSession(tabs, Math.Clamp(active, 0, tabs.Count - 1)));
            if (result.Count == MaxWindows) break;
        }
        return result;
    }

    private static bool Exists(Func<string, bool> exists, string path)
    {
        try
        {
            return exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Testovací zápis „--session": okná oddelené „;", karty „|", aktívna karta s „*" na začiatku.
    /// Príklad: "*C:\a|C:\b;D:\" = dve okná, v prvom aktívna karta C:\a.
    /// </summary>
    public static List<WindowSession> Parse(string text)
    {
        var windows = new List<WindowSession>();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tabs = new List<TabSession>();
            var active = 0;
            foreach (var raw in part.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (raw.StartsWith('*')) active = tabs.Count;
                tabs.Add(new TabSession(raw.TrimStart('*')));
            }
            if (tabs.Count > 0) windows.Add(new WindowSession(tabs, active));
        }
        return windows;
    }
}
