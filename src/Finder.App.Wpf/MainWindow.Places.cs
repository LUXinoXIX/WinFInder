using System.IO;
using System.Windows;
using System.Windows.Controls;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Shell;

namespace FinderApp;

/// <summary>Virtuálne miesta vo Finderi: Tento počítač, Sieť, Linux (WSL), Kôš (Vyprázdniť kôš, Obnoviť, Zmazať natrvalo).</summary>
public partial class MainWindow
{
    private const string RecycleBinGlyph = "";

    /// <summary>Linux nad Košom, len keď je nainštalovaná aspoň jedna distribúcia WSL (ako v Prieskumníkovi).</summary>
    private void AddLinuxEntry()
    {
        if (WslDistros.Names().Count == 0) return;
        var button = AddEntry("", "Linux", VirtualPlaces.Linux, toolTip: T("Súbory distribúcií Linuxu (WSL)"), shape: "LinuxGeometry");
        if (button is null) return;
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(VirtualPlaces.Linux), "\uE8A7"));
        button.ContextMenu = menu;
    }

    private bool InRecycleBin => _nav.Columns.Count > 0 && VirtualPlaces.Is(_nav.Columns[0].Path, VirtualPlaces.RecycleBin);

    /// <summary>Panel nástrojov podľa miesta: v Koši „Vyprázdniť kôš", vo virtuálnych miestach nejde Nový priečinok.</summary>
    private void UpdatePlaceToolbar()
    {
        EmptyBinButton.Visibility = InRecycleBin && !_searchActive ? Visibility.Visible : Visibility.Collapsed;
        var folder = _nav.CurrentPath;
        NewFolderButton.IsEnabled = folder is null || ReadOnlyPlace(folder, isFolder: true) is null;
    }

    /// <summary>
    /// Prečo sa na mieste nedá nič vytvárať / meniť (virtuálne miesto, Kôš, koreň disku alebo zdieľaný priečinok ako položka).
    /// Null = dá sa.
    /// </summary>
    private static string? ReadOnlyPlace(string path, bool isFolder)
    {
        if (Finder.Core.Remote.RemotePath.IsRemote(path))
            return !isFolder && Finder.Core.Remote.RemotePath.Parent(path) is null ? T("Koreň servera sa nedá premenovať ani zmazať.") : null;
        if (VirtualPlaces.Is(path, VirtualPlaces.RecycleBin) || VirtualFolderProvider.IsInRecycleBin(path))
            return T("V Koši sa dá položka len obnoviť alebo natrvalo zmazať.");
        if (VirtualPlaces.IsVirtual(path) || VirtualPlaces.IsUncServer(path))
            return T("Toto miesto obsahuje disky alebo počítače; nové položky sa vytvárajú v priečinkoch.");
        if (!isFolder && string.Equals(Path.GetPathRoot(path)?.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return T("Disk alebo zdieľaný priečinok sa nedá premenovať ani zmazať.");
        return null;
    }

    private async void OnEmptyBinClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await VirtualFolderProvider.EmptyRecycleBinAsync(Hwnd);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            ShowError(ex.Message);
        }
        await RunAsync(() => _nav.RefreshAsync());
    }

    private async Task RecycleBinVerbAsync(FileSystemItem item, string verb)
    {
        try
        {
            await VirtualFolderProvider.RecycleBinVerbAsync(Hwnd, new[] { item.FullPath }, verb);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
        await RunAsync(() => _nav.RefreshAsync());
    }

    /// <summary>Pravý klik na položku v Koši: Obnoviť, Zmazať natrvalo, Quick Look.</summary>
    private ContextMenu BuildRecycleBinMenu(FileSystemItem item)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Obnoviť"), null, () => _ = RecycleBinVerbAsync(item, "undelete"), ""));
        menu.Items.Add(Item(T("Zmazať natrvalo"), "Delete", () => _ = RecycleBinVerbAsync(item, "delete"), RecycleBinGlyph));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Quick Look", T("Medzerník"), ToggleQuickLook, ""));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Vyprázdniť kôš"), null, () => OnEmptyBinClick(this, new RoutedEventArgs()), RecycleBinGlyph));
        return menu;
    }
}
