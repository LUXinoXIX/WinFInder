namespace Finder.Core.Tabs;

/// <summary>Zavretá karta (<paramref name="Index"/> = jej miesto v páse) alebo celé okno (<paramref name="Index"/> = null).</summary>
public sealed record ClosedTab(WindowSession Session, int? Index);

/// <summary>Naposledy zavreté karty a okná pre Ctrl+Shift+T (ako v prehliadači). Len v tejto relácii.</summary>
public sealed class ClosedTabs
{
    public const int Capacity = 20;
    private readonly LinkedList<ClosedTab> _items = new();

    public int Count => _items.Count;

    public void AddTab(TabSession tab, int index) => Add(new ClosedTab(new WindowSession(new List<TabSession> { tab }), index));

    public void AddWindow(WindowSession window)
    {
        if (window.Tabs.Count > 0) Add(new ClosedTab(window, null));
    }

    /// <summary>Naposledy zavretá karta alebo okno; zo zoznamu sa odoberie. Null = nič.</summary>
    public ClosedTab? Take()
    {
        var first = _items.First;
        if (first is null) return null;
        _items.RemoveFirst();
        return first.Value;
    }

    private void Add(ClosedTab entry)
    {
        _items.AddFirst(entry);
        while (_items.Count > Capacity) _items.RemoveLast();
    }
}
