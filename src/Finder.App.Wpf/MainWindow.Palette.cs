using Finder.Shell;
using System.Windows;

namespace FinderApp;

/// <summary>Zoznam príkazov pre paletu (Ctrl+Shift+P). Ponúka sa len to, čo sa práve dá použiť.</summary>
public partial class MainWindow
{
    private void ShowCommandPalette() => new CommandPalette(this, PaletteCommands()).Show();

    private List<PaletteCommand> PaletteCommands()
    {
        var list = new List<PaletteCommand>();
        var click = new RoutedEventArgs();
        var items = SelectedItems;
        var item = ActiveItem;
        var real = items.Count > 0 && items.All(i => IsRealFolderPath(i.FullPath) && !VirtualFolderProvider.IsInRecycleBin(i.FullPath));

        if (NewItemFolder is { } parent) Add(T("Nový priečinok"), "Ctrl+Shift+N", () => _ = NewFolderAsync(parent));
        Add(T("Nová karta"), "Ctrl+T", () => NewTab(_nav.CurrentPath, _nav.RootPath));
        Add(T("Nové okno"), "Ctrl+N", () => OpenWindow(new Finder.Core.Integration.LaunchRequest(_nav.CurrentPath is { } here && !_searchActive ? here : null, null), this));
        if (item is not null)
        {
            Add(T("Otvoriť"), "Enter", () => OpenItem(item));
            Add("Quick Look", T("Medzerník"), ToggleQuickLook);
            Add(T("Kopírovať"), "Ctrl+C", () => SetClipboard(items, cut: false));
            Add(T("Vystrihnúť"), "Ctrl+X", () => SetClipboard(items, cut: true));
            Add(T("Kopírovať ako cestu"), "Ctrl+Shift+C", () => CopyAsPath(items));
        }
        if (ClipboardHasFiles() && PasteTarget is { } target) Add(T("Vložiť"), "Ctrl+V", () => _ = PasteAsync(target));
        if (real)
        {
            if (items.Count == 1) Add(T("Duplikovať"), "Ctrl+D", () => _ = DuplicateAsync(items[0]));
            Add(T("Presunúť do Koša"), "Delete", () => _ = DeleteAsync(items));
            Add(T("Informácie"), "Ctrl+I", () => ShowInfoWindows(items));
            Add(T("Vlastnosti"), "Alt+Enter", () => ShellOperations.ShowProperties(Hwnd, items[0].FullPath));
            Add(T("Komprimovať do ZIP"), null, () => _ = CompressAsync(items));
            Add(T("Pridať do zásobníka"), "Ctrl+Shift+A", () => AddToShelf(items));
            foreach (var tag in App.Tags.Tags) Add(F("Štítok {0}", T(tag.Name)), null, () => ToggleTag(items, tag.Name));
        }

        if (BackButton.IsEnabled) Add(T("Späť"), "Alt+←", () => OnBackClick(this, click));
        if (ForwardButton.IsEnabled) Add(T("Dopredu"), "Alt+→", () => OnForwardClick(this, click));
        Add(T("Nadradený priečinok"), "Alt+↑", () => OnUpClick(this, click));
        Add(T("Prejsť na priečinok"), "Ctrl+L", GoToFolder);
        Add(T("Hľadať"), "Ctrl+F", FocusSearchBox);

        Add(T("Ikony"), null, () => ViewIconsButton.IsChecked = true);
        Add(T("Zoznam"), null, () => ViewListButton.IsChecked = true);
        Add(T("Stĺpce"), null, () => ViewColumnsButton.IsChecked = true);
        Add(T("Galéria"), null, () => ViewGalleryButton.IsChecked = true);
        Add(_tab.Right is null ? T("Dva panely") : T("Jeden panel"), "Ctrl+Shift+S", ToggleDualPane);
        Add(MoreToggle.IsChecked == true ? T("Skryť druhý riadok lišty") : T("Zobraziť druhý riadok lišty"), "Ctrl+Shift+E", ToggleMoreBar);
        Add(HiddenToggle.IsChecked == true ? T("Nezobrazovať skryté položky") : T("Zobraziť skryté položky"), null, () =>
        {
            HiddenToggle.IsChecked = HiddenToggle.IsChecked != true;
            OnHiddenToggleClick(this, click);
        });
        Add(T("Svetlá / tmavá téma"), null, () => OnThemeClick(this, click));
        Add(T("Možnosti zobrazenia…"), "Ctrl+J", () => ShowViewOptions());
        Add(T("Znova načítať priečinok"), "F5", RefreshAll);
        Add(T("Nastavenia"), null, ShowSettings);

        // Druhý riadok lišty: každé nové tlačidlo je v palete samo. Štítky sú vyššie po jednom.
        foreach (var (tool, button, _) in _moreButtons)
            if (tool.Name != T("Štítky") && tool.Enabled?.Invoke() != false) Add(tool.Name, null, () => tool.Run(button));
        foreach (var workspace in App.Settings.Workspaces) Add(F("Plocha: {0}", workspace.Name), null, () => _ = OpenWorkspaceAsync(workspace, newWindow: false));
        return list;

        void Add(string title, string? gesture, Action run) => list.Add(new PaletteCommand(title, gesture, run));
    }
}
