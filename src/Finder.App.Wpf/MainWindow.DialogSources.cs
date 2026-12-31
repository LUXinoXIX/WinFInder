using System.Windows;

namespace FinderApp;

/// <summary>Priečinky pre prepínanie dialógov Otvoriť / Uložiť ako (<see cref="DialogSwitcher"/>).</summary>
public partial class MainWindow
{
    /// <summary>Naposledy aktívne okno Findra (Ctrl+G v dialógu prepne do jeho aktívnej karty).</summary>
    internal static MainWindow? LastActive { get; private set; }

    private void InitDialogSources()
    {
        Activated += (_, _) => LastActive = this;
        Closed += (_, _) =>
        {
            if (ReferenceEquals(LastActive, this)) LastActive = Application.Current.Windows.OfType<MainWindow>().LastOrDefault(w => w != this);
        };
        LastActive ??= this;
    }

    /// <summary>Priečinok aktívnej karty (pri hľadaní priečinok vybraného výsledku).</summary>
    internal string? CurrentFolderForDialogs => ActiveFolder ?? _nav.CurrentPath;

    /// <summary>Aktuálny priečinok a priečinky všetkých kariet vo všetkých oknách (najprv naposledy aktívne okno).</summary>
    internal static (string? Current, List<string?> Tabs) FoldersForDialogs()
    {
        var windows = Application.Current.Windows.OfType<MainWindow>().ToList();
        if (LastActive is { } last && windows.Remove(last)) windows.Insert(0, last);
        var tabs = windows.SelectMany(w => w._tabs.Tabs.SelectMany(t => t.Panes).Select(p => p.Nav.CurrentPath)).ToList();
        return (LastActive?.CurrentFolderForDialogs, tabs);
    }
}
