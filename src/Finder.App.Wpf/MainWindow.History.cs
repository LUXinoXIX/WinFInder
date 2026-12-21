using System.IO;
using System.Windows.Threading;
using Finder.Core.History;
using Finder.Core.Navigation;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// História otvárania pre iné aplikácie: %LOCALAPPDATA%\FinderForWindows\history.jsonl a Nedávne položky Windows
/// (ako Prieskumník). Formát: docs/history-format.md. Vypnutie: "RecordHistory": false v settings.json.
/// </summary>
public partial class MainWindow
{
    internal static readonly HistoryLog History = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinderForWindows"));

    private DispatcherTimer? _historyTimer;
    private string? _historyPending;

    private static bool HistoryEnabled => App.Settings.RecordHistory && App.Options.ScreenshotPath is null;

    /// <summary>Otvorený súbor. <paramref name="opened"/>: skutočne otvorená cesta, ak sa líši (súbor zo ZIP → dočasná kópia).</summary>
    private static void RecordFileOpened(string path, string? opened = null)
    {
        if (!HistoryEnabled) return;
        var entry = new HistoryEntry(DateTimeOffset.Now, HistoryKind.File, path, Path.GetFileName(path), opened);
        _ = Task.Run(() => History.Append(entry));
        // Do Recent ide len skutočný súbor na disku: pri súbore zo ZIP samotný archív.
        var recent = opened is null ? path : Finder.Core.Archives.ZipFolderProvider.Split(path, File.Exists)?.Archive;
        if (recent is not null) RecentDocs.Add(recent);
    }

    /// <summary>Priečinok sa zapíše, až keď na ňom výber vydrží 1 s (rýchle preklikávanie stĺpcami sa nezapisuje).</summary>
    private void ScheduleFolderHistory(string? path)
    {
        if (!HistoryEnabled) return;
        _historyPending = path is not null && !VirtualPlaces.IsVirtual(path) && !VirtualPlaces.IsUncServer(path)
                          && !VirtualFolderProvider.IsInRecycleBin(path)
            ? path
            : null;
        if (_historyTimer is null)
        {
            _historyTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _historyTimer.Tick += async (_, _) =>
            {
                _historyTimer.Stop();
                if (_historyPending is not { } folder) return;
                _historyPending = null;
                var name = Path.GetFileName(folder.TrimEnd('\\', '/'));
                var entry = new HistoryEntry(DateTimeOffset.Now, HistoryKind.Folder, folder, name.Length > 0 ? name : folder);
                // Len skutočný priečinok (nie vnútro ZIP); disk a zápis mimo UI vlákna.
                if (await Task.Run(() => Directory.Exists(folder) && History.Append(entry)))
                {
                    RecentDocs.Add(folder);
                    TaskbarJumpList.Schedule();   // Často používané
                }
            };
        }
        _historyTimer.Stop();
        if (_historyPending is not null) _historyTimer.Start();
    }
}
