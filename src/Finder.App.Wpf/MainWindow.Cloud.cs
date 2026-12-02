using System.IO;
using System.Windows;
using System.Windows.Controls;
using Finder.Core.Integration;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Sekcia Cloud v ľavom paneli: OneDrive (aj firemný), Dropbox, Google Drive, iCloud Drive, Synology Drive, Box, MEGA,
/// pCloud, Nextcloud, ownCloud, Proton Drive, Sync, Tresorit a ostatní poskytovatelia Cloud Files API. Zisťuje sa raz
/// na pozadí (<see cref="CloudServices"/>), štart nečaká; obsah priečinka sa číta až po kliknutí. Každú položku sa dá
/// skryť (pravý klik) a v Nastaveniach znova zobraziť.
/// </summary>
public partial class MainWindow
{
    private const string GroupCloud = "cloud";
    private const string CloudGlyph = "";
    private static Task<IReadOnlyList<CloudLocation>>? _cloudTask;
    private bool _cloudRebuildPending;

    /// <summary>Zistené cloudové priečinky (aj skryté), prázdne kým zisťovanie nebeží do konca.</summary>
    internal static IReadOnlyList<CloudLocation> DetectedClouds =>
        _cloudTask is { IsCompletedSuccessfully: true } task ? task.Result : Array.Empty<CloudLocation>();

    private void AddCloudSection()
    {
        if (App.Options.DemoDrives && CloudServices.Override is null && App.Options.StartPath is { } start && Directory.Exists(start))
        {
            var root = Path.GetFullPath(start);
            CloudServices.Override = () => new List<CloudLocation>
            {
                new(CloudService.OneDrive, "OneDrive", Path.Combine(root, "Fotky")),
                new(CloudService.OneDriveBusiness, "OneDrive – Firma s.r.o.", Path.Combine(root, "Projekty")),
                new(CloudService.Dropbox, "Dropbox", Path.Combine(root, "Hudba")),
                new(CloudService.GoogleDrive, "Google Drive", Path.Combine(root, "Školenia")),
                new(CloudService.ICloud, "iCloud Drive", Path.Combine(root, "Účtovníctvo")),
                new(CloudService.SynologyDrive, "Synology Drive", Path.Combine(root, "Projekty", "Marketing")),
            };
        }
        _cloudTask ??= CloudServices.DetectAsync();
        if (!_cloudTask.IsCompleted)
        {
            if (_cloudRebuildPending) return;
            _cloudRebuildPending = true;
            _cloudTask.ContinueWith(_ => Dispatcher.BeginInvoke(() =>
            {
                _cloudRebuildPending = false;
                BuildSidebar();
            }), TaskScheduler.Default);
            return;
        }

        var hidden = new HashSet<string>(App.Settings.HiddenCloud, StringComparer.OrdinalIgnoreCase);
        var visible = DetectedClouds.Where(c => !hidden.Contains(c.Path)).ToList();
        if (visible.Count == 0) return;
        AddHeader(T("Cloud"), SectionCloud);
        var byPath = visible.ToDictionary(c => c.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var key in Finder.Core.Sidebar.SidebarLists.Apply(byPath.Keys, App.Settings.SidebarOrder.GetValueOrDefault(GroupCloud)))
        {
            var cloud = byPath[key];
            var button = AddEntry(CloudGlyph, cloud.Title, cloud.Path, toolTip: cloud.Path, group: GroupCloud);
            if (button is null) continue;
            var menu = new ContextMenu();
            menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(cloud.Path), ""));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(T("Skryť z ľavého panela"), null, () => SetCloudHidden(cloud.Path, true), ""));
            button.ContextMenu = menu;
        }
    }

    /// <summary>Skryje / zobrazí cloudový priečinok v ľavom paneli vo všetkých oknách (pamätá sa).</summary>
    internal static void SetCloudHidden(string path, bool hide)
    {
        App.Settings.HiddenCloud.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (hide) App.Settings.HiddenCloud.Add(path);
        App.Settings.Save();
        foreach (var window in Application.Current.Windows.OfType<MainWindow>()) window.BuildSidebar();
    }
}
