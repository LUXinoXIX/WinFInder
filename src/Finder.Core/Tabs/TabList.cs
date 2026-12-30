namespace Finder.Core.Tabs;

/// <summary>
/// Karty okna (ako vo Finderi): nová karta sa vloží hneď za aktívnu a stane sa aktívnou; po zavretí aktívnej
/// karty sa aktivuje susedná vpravo (ak nie je, vľavo). Poslednú kartu zavrieť nejde (zavrie sa okno).
/// </summary>
public sealed class TabList<T>
{
    private readonly List<T> _tabs = new();

    public IReadOnlyList<T> Tabs => _tabs;
    public int ActiveIndex { get; private set; } = -1;
    public T? Active => ActiveIndex >= 0 ? _tabs[ActiveIndex] : default;
    public int Count => _tabs.Count;

    public event EventHandler? Changed;

    public T Add(T tab)
    {
        var index = ActiveIndex < 0 ? _tabs.Count : ActiveIndex + 1;
        _tabs.Insert(index, tab);
        ActiveIndex = index;
        Changed?.Invoke(this, EventArgs.Empty);
        return tab;
    }

    /// <summary>Vloží kartu na dané miesto (znovu otvorená karta sa vráti tam, kde bola) a aktivuje ju.</summary>
    public T Insert(int index, T tab)
    {
        ActiveIndex = Math.Clamp(index, 0, _tabs.Count);
        _tabs.Insert(ActiveIndex, tab);
        Changed?.Invoke(this, EventArgs.Empty);
        return tab;
    }

    public void Activate(int index)
    {
        if (index < 0 || index >= _tabs.Count || index == ActiveIndex) return;
        ActiveIndex = index;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ctrl+Tab / Ctrl+Shift+Tab: dookola.</summary>
    public void ActivateNext(int step = 1)
    {
        if (_tabs.Count < 2) return;
        Activate(((ActiveIndex + step) % _tabs.Count + _tabs.Count) % _tabs.Count);
    }

    /// <summary>Zavrie kartu. Vráti false, ak je posledná (vtedy sa nič nezmení).</summary>
    public bool Close(int index)
    {
        if (index < 0 || index >= _tabs.Count || _tabs.Count == 1) return false;
        _tabs.RemoveAt(index);
        if (index < ActiveIndex) ActiveIndex--;
        else if (index == ActiveIndex) ActiveIndex = Math.Min(index, _tabs.Count - 1);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public int IndexOf(T tab) => _tabs.IndexOf(tab);
}
