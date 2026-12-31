using System.IO;
using System.Windows;
using Finder.Core.Navigation;
using Finder.Core.Tabs;

namespace FinderApp;

/// <summary>
/// Obnovenie okien a kariet po reštarte (ako Finder). Uloží sa pri zatvorení posledného okna a pri odhlásení
/// alebo vypnutí Windowsu; obnoví sa pri spustení bez priečinka (Start, panel úloh). Win+E a otvorenie
/// priečinka z iného programu otvárajú len to, čo sa žiada.
/// </summary>
public partial class MainWindow
{
    /// <summary>Uložené pri odhlásení: okná, ktoré sa potom zatvárajú jedno po druhom, už reláciu neprepíšu.</summary>
    private static bool _sessionFinal;

    /// <summary>Karty, ktoré má ďalšie okno otvoriť po načítaní (obnovenie relácie).</summary>
    private WindowSession? _restoreWindow;

    private void InitSession()
    {
        Closing += (_, _) =>
        {
            if (_sessionFinal || App.Options.ScreenshotPath is not null) return;
            if (Application.Current.Windows.OfType<MainWindow>().Count(w => w.IsLoaded) <= 1) SaveSession();
            else if (!_tabsMovedAway) _closedTabs.AddWindow(CaptureSession());
        };
    }

    /// <summary>Uloží všetky okná (volá sa aj pri odhlásení z App.SessionEnding).</summary>
    internal static void SaveSession(bool final = false)
    {
        if (_sessionFinal || App.Options.ScreenshotPath is not null) return;
        _sessionFinal = final;
        App.Settings.Session = Application.Current.Windows.OfType<MainWindow>()
            .Where(w => w.IsLoaded)
            .Select(w => w.CaptureSession())
            .Where(s => s.Tabs.Count > 0)
            .ToList();
        App.Settings.Save();
    }

    private WindowSession CaptureSession()
    {
        SaveTabState();
        var tabs = new List<TabSession>();
        foreach (var tab in _tabs.Tabs)
            if (SessionOf(tab) is { } session) tabs.Add(session);
        return new WindowSession(tabs, Math.Max(0, _tabs.ActiveIndex));
    }

    /// <summary>Okná na obnovenie, alebo prázdny zoznam (spustenie s priečinkom, vypnuté v nastaveniach).</summary>
    private static async Task<List<WindowSession>> SessionToRestoreAsync()
    {
        var options = App.Options;
        List<WindowSession> saved;
        if (options.Session is { } test)
        {
            saved = SessionState.Parse(test);
            foreach (var window in saved)
                for (var i = 0; i < window.Tabs.Count; i++)
                    if (!VirtualPlaces.IsVirtual(window.Tabs[i].Path))
                        window.Tabs[i] = window.Tabs[i] with { Path = Path.GetFullPath(window.Tabs[i].Path) };
        }
        else if (options.ScreenshotPath is null && options.StartPath is null && App.Launch is null && App.Settings.RestoreWindows)
        {
            saved = App.Settings.Session;
        }
        else
        {
            return new();
        }
        return await ExistingSessionAsync(saved, servers: false);
    }

    /// <summary>Okná a karty, ktorých priečinky ešte existujú.</summary>
    /// <param name="servers">Aj priečinky na serveroch (karta, ktorú používateľ znova otvára). Po štarte nie: Finder by sa hneď pýtal na heslo.</param>
    private static async Task<List<WindowSession>> ExistingSessionAsync(List<WindowSession> saved, bool servers)
    {
        // Odpojená sieťová jednotka môže odpovedať desiatky sekúnd: kontrola mimo UI vlákna a s limitom.
        var check = Task.Run(() => SessionState.Prepare(saved, p => IsServer(p) ? servers : VirtualPlaces.IsVirtual(p) || FolderExists(p)));
        return await Task.WhenAny(check, Task.Delay(3000)) == check ? await check : SessionState.Prepare(saved, p => servers || !IsServer(p));

        static bool IsServer(string path) => Finder.Core.Remote.RemotePath.IsRemote(path);
    }

    /// <summary>Zvyšné karty okna podľa relácie (prvá karta je už otvorená) a aktívna karta.</summary>
    private async Task RestoreTabsAsync(WindowSession window)
    {
        ApplyViewName(window.Tabs[0].View);
        RestoreSecondPane(window.Tabs[0]);
        for (var i = 1; i < window.Tabs.Count; i++)
        {
            OpenTabSession(window.Tabs[i]);
            await Task.Delay(50);
        }
        SelectTab(window.Active);
    }

    /// <summary>Karta na uloženie alebo presun do iného okna (oba panely).</summary>
    private static TabSession? SessionOf(TabState tab)
    {
        if (tab.Left.Nav.CurrentPath is not { } path) return null;
        var view = tab.Right is null ? tab.View : tab.SingleView;
        var session = new TabSession(path, tab.Left.Nav.RootPath, view.ToString());
        return tab.Right?.Nav.CurrentPath is { } second
            ? session with { Second = second, SecondRoot = tab.Right.Nav.RootPath, SecondActive = tab.RightActive }
            : session;
    }

    private void OpenTabSession(TabSession session)
    {
        NewTab(session.Path, session.Root);
        ApplyViewName(session.View);
        RestoreSecondPane(session);
    }

    private void RestoreSecondPane(TabSession session)
    {
        if (session.Second is not { } second) return;
        OpenSecondPane(second, session.SecondRoot);
        if (session.SecondActive) SwitchPane(_tab.Right!, focus: true);
    }

    /// <summary>Ďalšie okná relácie, posunuté ako pri Ctrl+N.</summary>
    private void RestoreOtherWindows(List<WindowSession> windows)
    {
        Window from = this;
        foreach (var window in windows.Skip(1))
        {
            from = OpenRestoredWindow(window, from);
        }
    }

    private static MainWindow OpenRestoredWindow(WindowSession window, Window from)
    {
        var first = window.Tabs[0];
        var next = new MainWindow(new Finder.Core.Integration.LaunchRequest(first.Path, null, first.Root)) { _restoreWindow = window };
        next.ShowCascaded(from);
        return next;
    }

    private void ApplyViewName(string? view)
    {
        if (!Enum.TryParse<ViewMode>(view, out var mode)) return;
        var button = mode switch
        {
            ViewMode.List => ViewListButton,
            ViewMode.Icons => ViewIconsButton,
            ViewMode.Gallery => ViewGalleryButton,
            _ => ViewColumnsButton,
        };
        button.IsChecked = true;
    }
}
