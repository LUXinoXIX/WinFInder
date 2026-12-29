using System.IO;
using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using Finder.Core.History;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Ponuka po pravom kliknutí na ikonu Findra na paneli úloh (Jump List), ako má Prieskumník: Pripnuté (obľúbené
/// z bočného panela), Často používané (z histórie otvárania), úlohy Nové okno, Tento počítač, Kôš. Kliknutie
/// spustí FinderForWindows.exe s cestou; bežiaca inštancia otvorí nové okno.
/// </summary>
internal static class TaskbarJumpList
{
    private const int MaxFrequent = 8;
    private static DispatcherTimer? _timer;

    /// <summary>Aktualizuje ponuku o chvíľu (viac zmien naraz = jedna aktualizácia).</summary>
    public static void Schedule()
    {
        if (Application.Current is null) return;
        if (_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            _timer.Tick += async (_, _) =>
            {
                _timer.Stop();
                await UpdateAsync();
            };
        }
        _timer.Stop();
        _timer.Start();
    }

    public static async Task UpdateAsync()
    {
        if (Environment.ProcessPath is not { } exe) return;
        try
        {
            var pinned = (App.Settings.Favorites ?? MainWindow.DefaultFavorites()).Where(p => !IsRecent(p)).ToList();
            var useHistory = App.Settings.RecordHistory;
            var (pinnedFolders, frequent) = await Task.Run(() =>
            {
                var existing = pinned.Where(MainWindow.FolderExists).ToList();
                var ranked = useHistory
                    ? FrequentFolders.Rank(MainWindow.History.ReadAll(), pinned, MaxFrequent * 2, DateTimeOffset.Now).Where(MainWindow.FolderExists).Take(MaxFrequent).ToList()
                    : new List<string>();
                return (existing, ranked);
            });

            var list = new JumpList { ShowFrequentCategory = false, ShowRecentCategory = false };
            foreach (var path in pinnedFolders) list.JumpItems.Add(Folder(exe, path, T("Pripnuté")));
            foreach (var path in frequent) list.JumpItems.Add(Folder(exe, path, T("Často používané")));
            list.JumpItems.Add(new JumpTask
            {
                Title = T("Nové okno"), ApplicationPath = exe, Arguments = "", IconResourcePath = exe, IconResourceIndex = 0,
            });
            list.JumpItems.Add(PlaceTask(exe, T("Tento počítač"), VirtualPlaces.ThisPc, 15));
            list.JumpItems.Add(PlaceTask(exe, T("Kôš"), VirtualPlaces.RecycleBin, 31));
            JumpList.SetJumpList(Application.Current, list);
            list.Apply();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                       or System.Runtime.InteropServices.COMException)
        {
            App.LogError(ex);
        }
    }

    private static JumpTask Folder(string exe, string path, string category) => new()
    {
        Title = MainWindow.FavoriteLook(path).Title,
        Description = path,
        ApplicationPath = exe,
        Arguments = Quote(path),
        IconResourcePath = Path.Combine(Environment.SystemDirectory, "shell32.dll"),
        IconResourceIndex = 3,   // priečinok
        CustomCategory = category,
    };

    private static JumpTask PlaceTask(string exe, string title, string place, int iconIndex) => new()
    {
        Title = title,
        ApplicationPath = exe,
        Arguments = place,
        IconResourcePath = Path.Combine(Environment.SystemDirectory, "shell32.dll"),
        IconResourceIndex = iconIndex,
    };

    /// <summary>Cesta v úvodzovkách; koncové „\" (koreň disku) zdvojené, aby neescapovalo úvodzovku.</summary>
    internal static string Quote(string path) => "\"" + (path.EndsWith('\\') ? path + "\\" : path) + "\"";

    private static bool IsRecent(string path)
    {
        static string N(string p) => p.TrimEnd('\\', '/');
        var recent = Finder.Shell.KnownFolders.GetPath(Finder.Shell.KnownFolders.Recent) ?? Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        return string.Equals(N(recent), N(path), StringComparison.OrdinalIgnoreCase);
    }
}
