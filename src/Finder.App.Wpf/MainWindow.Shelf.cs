using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Finder.Core.Archives;
using Finder.Core.Models;
using Finder.Core.Operations;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Zásobník súborov naspodku ľavého panela: súbory z rôznych priečinkov sa doň pozbierajú (ťahaním, pravým klikom,
/// Ctrl+Shift+A) a potom sa naraz presunú, skopírujú alebo zabalia do priečinka, v ktorom používateľ práve je.
/// Prázdny zásobník nevidno, okno vyzerá ako predtým; ukáže sa až pri ťahaní súborov alebo keď v ňom niečo je.
/// </summary>
public partial class MainWindow
{
    /// <summary>Značka ťahania zo zásobníka: presunuté položky z neho zmiznú a späť do zásobníka sa nedajú pustiť.</summary>
    private const string ShelfDragFormat = "FinderForWindows.Shelf";
    private const int ShelfMaxRows = 100;

    private DispatcherTimer? _shelfHintTimer;
    private bool _shelfDropHint;

    private void InitShelf()
    {
        EventHandler changed = (_, _) => UpdateShelf();
        App.Shelf.Changed += changed;
        Closed += (_, _) =>
        {
            App.Shelf.Changed -= changed;
            _shelfHintTimer?.Stop();
        };
        // Počas ťahania súborov nad oknom sa prázdny zásobník ukáže ako cieľ. DragOver chodí stále, aj keď myš stojí;
        // keď prestane (pustenie, zrušenie, odchod z okna), zásobník sa po chvíli schová.
        _shelfHintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _shelfHintTimer.Tick += (_, _) => ShowShelfHint(false);
        PreviewDragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(ShelfDragFormat)) return;
            _shelfHintTimer.Stop();
            _shelfHintTimer.Start();
            ShowShelfHint(true);
        };
        ShelfPanel.DragOver += OnShelfDragOver;
        ShelfPanel.DragLeave += (_, _) => SetDropHighlight(null);
        ShelfPanel.Drop += OnShelfDrop;
        UpdateShelf();
    }

    private void ShowShelfHint(bool show)
    {
        if (!show) _shelfHintTimer?.Stop();
        if (_shelfDropHint == show) return;
        _shelfDropHint = show;
        UpdateShelfVisibility();
    }

    private void UpdateShelfVisibility()
    {
        var any = App.Shelf.Count > 0;
        ShelfPanel.Visibility = any || _shelfDropHint ? Visibility.Visible : Visibility.Collapsed;
        ShelfHint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ShelfButtons.Visibility = ShelfScroll.Visibility = ShelfMenuButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        ShelfTitle.Text = any ? F("Zásobník · {0}", App.Shelf.Count) : T("Zásobník súborov");
    }

    private void UpdateShelf()
    {
        ShelfRows.Children.Clear();
        foreach (var item in App.Shelf.Items.Take(ShelfMaxRows)) ShelfRows.Children.Add(ShelfRow(item));
        if (App.Shelf.Count > ShelfMaxRows)
        {
            var more = new TextBlock { Text = F("+ ďalšie: {0}", App.Shelf.Count - ShelfMaxRows), FontSize = 12, Margin = new Thickness(6, 4, 6, 4) };
            more.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
            ShelfRows.Children.Add(more);
        }
        UpdateShelfVisibility();
    }

    private FrameworkElement ShelfRow(ShelfItem item)
    {
        var file = new FileSystemItem(item.Name, item.Path, item.IsDirectory, 0, default);
        FrameworkElement icon = item.IsDirectory
            ? new FolderShape { Width = 16, Height = 14, Item = file }
            : new FileIcon { Width = 16, Height = 16, DataContext = file };
        if (icon is FolderShape folder) folder.SetResourceReference(FolderShape.FillProperty, "FinderFolderBrush");
        icon.Margin = new Thickness(0, 0, 7, 0);
        DockPanel.SetDock(icon, Dock.Left);

        var remove = new Button
        {
            Style = (Style)FindResource("FlatButton"),
            Width = 20,
            MinWidth = 0,
            Height = 20,
            Padding = new Thickness(0),
            Visibility = Visibility.Hidden,
            ToolTip = T("Odobrať zo zásobníka"),
            Content = new TextBlock { Text = "\uE711", FontFamily = new FontFamily(GlyphFont), FontSize = 9 },
        };
        remove.Click += (_, _) => App.Shelf.Remove(new[] { item.Path });
        DockPanel.SetDock(remove, Dock.Right);

        var panel = new DockPanel();
        panel.Children.Add(remove);
        panel.Children.Add(icon);
        panel.Children.Add(new TextBlock { Text = item.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });

        var row = new Border { Height = 26, Padding = new Thickness(6, 0, 3, 0), Background = Brushes.Transparent, Child = panel, ToolTip = item.Path };
        row.SetResourceReference(Border.CornerRadiusProperty, "FinderRowRadius");
        row.MouseEnter += (_, _) =>
        {
            row.SetResourceReference(Border.BackgroundProperty, "FinderHoverBrush");
            remove.Visibility = Visibility.Visible;
        };
        row.MouseLeave += (_, _) =>
        {
            row.Background = Brushes.Transparent;
            remove.Visibility = Visibility.Hidden;
        };

        // Ťahanie jednej položky von (do stĺpca, do iného programu); dvojklik ju ukáže v jej priečinku.
        Point? start = null;
        row.MouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(this);
            if (e.ClickCount != 2) return;
            start = null;
            RevealInFolder(file);
        };
        row.MouseLeftButtonUp += (_, _) => start = null;
        row.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || start is not { } from) return;
            var delta = e.GetPosition(this) - from;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance * 2
                && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance * 2) return;
            start = null;
            if (!Path.Exists(item.Path)) return;
            var data = new DataObject();
            data.SetFileDropList(new StringCollection { item.Path });
            data.SetData(ShelfDragFormat, true);
            DragDrop.DoDragDrop(row, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
            _ = ForgetMovedAwayAsync(item.Path);
        };

        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Zobraziť v priečinku"), null, () => RevealInFolder(file), "\uE838"));
        menu.Items.Add(Item(T("Odobrať zo zásobníka"), null, () => App.Shelf.Remove(new[] { item.Path }), "\uE711"));
        row.ContextMenu = menu;
        return row;
    }

    /// <summary>Položku pustenú do iného programu mohol ten presunúť preč: potom do zásobníka už nepatrí.</summary>
    private static async Task ForgetMovedAwayAsync(string path)
    {
        await Task.Delay(1500);
        // Priečinok ešte je, súbor v ňom už nie = presunutý. Keď nie je ani priečinok (odpojený disk), položka ostane.
        var gone = await Task.Run(() => !Path.Exists(path) && Directory.Exists(Path.GetDirectoryName(path.TrimEnd('\\'))));
        if (gone) App.Shelf.RemoveTree(new[] { path });
    }

    // ---------------------------------------------------------------- pridanie

    /// <summary>Ctrl+Shift+A alebo pravý klik: vybrané položky do zásobníka (súbory sa nikam nepresúvajú).</summary>
    private void AddToShelf(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Any(i => NotOnServer(i.FullPath) || InArchive(i.FullPath, isFolder: false))) return;
        App.Shelf.Add(items.Select(i => new ShelfItem(i.FullPath, i.IsDirectory)));
        ShelfScroll.ScrollToEnd();
    }

    private void OnShelfDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var accept = !e.Data.GetDataPresent(ShelfDragFormat) && e.Data.GetDataPresent(DataFormats.FileDrop) && DroppedFiles(e.Data) is not null;
        // Do zásobníka sa ukladá len cesta. Zdroj nesmie dostať „Presun", inak by súbor zmazal.
        e.Effects = !accept ? DragDropEffects.None
            : (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
        SetDropHighlight(e.Effects == DragDropEffects.None ? null : ShelfPanel);
    }

    private async void OnShelfDrop(object sender, DragEventArgs e)
    {
        OnShelfDragOver(sender, e);
        SetDropHighlight(null);
        if (e.Effects == DragDropEffects.None || DroppedFiles(e.Data) is not { } files) return;
        var items = await Task.Run(() => files.Where(Path.Exists).Select(f => new ShelfItem(f, Directory.Exists(f))).ToList());
        App.Shelf.Add(items.Where(i => ReadOnlyPlace(i.Path, isFolder: false) is null));
        ShelfScroll.ScrollToEnd();
    }

    // ---------------------------------------------------------------- akcie

    /// <summary>„Sem": vybraný priečinok (ako Ctrl+V), inak zobrazený priečinok. Priečinok zo zásobníka nemôže ísť sám do seba.</summary>
    private string? ShelfTarget =>
        SelectedItems is [{ IsDirectory: true } folder] && !App.Shelf.Contains(folder.FullPath) ? folder.FullPath : ActiveFolder;

    private void OnShelfButtonToolTip(object sender, ToolTipEventArgs e)
    {
        if (ShelfTarget is not { } folder)
        {
            e.Handled = true;
            return;
        }
        var name = DisplayName(Finder.Core.Navigation.PathSegments.Split(folder)[^1]);
        ((Button)sender).ToolTip = ReferenceEquals(sender, ShelfMoveButton)
            ? F("Presunúť všetko zo zásobníka do „{0}“", name)
            : F("Kopírovať všetko zo zásobníka do „{0}“", name);
    }

    private void OnShelfMoveClick(object sender, RoutedEventArgs e) => _ = ShelfTransferAsync(move: true);

    private void OnShelfCopyClick(object sender, RoutedEventArgs e) => _ = ShelfTransferAsync(move: false);

    /// <summary>Presunuté položky zo zásobníka zmiznú; po kópii ostanú, dajú sa skopírovať aj inam.</summary>
    private async Task ShelfTransferAsync(bool move)
    {
        if (ShelfTarget is not { } folder || InArchive(folder, isFolder: true)) return;
        if (await AvailableShelfItemsAsync() is not { } items) return;
        var paths = items.Where(i => !SamePath(Path.GetDirectoryName(i.Path.TrimEnd('\\')) ?? "", folder)).Select(i => i.Path).ToList();
        if (paths.Count == 0)
        {
            ShowError(T("Všetky položky zo zásobníka už v tomto priečinku sú."));
            return;
        }
        if (move) await MoveIntoAsync(paths, folder, fromShelf: true);
        else await CopyIntoAsync(paths, folder);
    }

    /// <summary>Existujúce položky (nedostupné ostanú v zásobníku, disk sa môže znova pripojiť). Null a hlásenie, ak nie je žiadna.</summary>
    private async Task<List<ShelfItem>?> AvailableShelfItemsAsync()
    {
        var all = App.Shelf.TopLevel();
        var items = await Task.Run(() => all.Where(i => Path.Exists(i.Path)).ToList());
        if (items.Count > 0) return items;
        ShowError(T("Položky zo zásobníka už neexistujú alebo nie sú dostupné."));
        return null;
    }

    private async Task ShelfZipAsync()
    {
        if (ShelfTarget is not { } folder || NotOnServer(folder) || InArchive(folder, isFolder: true)) return;
        if (await AvailableShelfItemsAsync() is not { } items) return;
        var existing = await NamesAsync(folder);
        var zip = FileShelf.UniqueName(T("Archív") + ".zip", isDirectory: false, existing);
        // Plán s prázdnym cieľom: len očíslovať rovnaké názvy vnútri archívu.
        var plan = FileShelf.Plan(items, "", Array.Empty<string>());
        Mouse.OverrideCursor = Cursors.AppStarting;
        try
        {
            await RecordCreatedAsync(folder, T("Komprimovať do ZIP"), async () =>
            {
                await ZipCreator.CreateAsync(plan, Path.Combine(folder, zip));
                return true;
            });
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        await SelectByNameAsync(folder, zip, rename: false);
    }

    private async Task ShelfToClipboardAsync()
    {
        if (await AvailableShelfItemsAsync() is not { } items) return;
        SetClipboard(items.Select(i => new FileSystemItem(i.Name, i.Path, i.IsDirectory, 0, default)).ToList(), cut: false);
    }

    private void OnShelfMenuClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ShelfMenuButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        menu.Items.Add(Item(T("Zabaliť sem do ZIP"), null, () => _ = ShelfZipAsync()));
        menu.Items.Add(Item(T("Kopírovať do schránky"), null, () => _ = ShelfToClipboardAsync()));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Vyprázdniť zásobník"), null, App.Shelf.Clear));
        menu.IsOpen = true;
    }
}
