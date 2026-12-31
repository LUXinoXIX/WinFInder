using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Sidebar;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Ľavý panel ako vo Finderi: položky sa dajú ťahaním presúvať v rámci svojej skupiny,
/// do Obľúbených sa dá potiahnuť ľubovoľný priečinok (zo stĺpcov aj z Prieskumníka). Poradie sa pamätá.
/// Ťahanie položiek zo stĺpcov a zoznamov (ako súbory, takže fungujú aj do Prieskumníka a na Plochu).
/// </summary>
public partial class MainWindow
{
    private const string GroupFavorites = "fav", GroupPc = "pc", GroupNetwork = "net", GroupRemovable = "rem", GroupTags = "tags";
    private const string SidebarDragFormat = "FinderSidebarItem";
    private const string GroupSections = "sections";
    private const string SectionFavorites = "favorites", SectionCloud = "cloud", SectionPlaces = "places",
        SectionRemovable = "removable", SectionNetwork = "network";
    private static readonly string[] DefaultSectionOrder =
        { SectionFavorites, SectionCloud, SectionPlaces, SectionRemovable, SectionNetwork };   // Kôš a Štítky sú vždy naspodku

    /// <summary>Nadpis sekcie → (id, obsah sekcie). Sekcie sa presúvajú ťahaním nadpisu.</summary>
    private readonly Dictionary<Button, (string Id, Panel Section)> _sectionHeaders = new();

    private sealed record SidebarItem(string Group, string Key);

    private readonly Dictionary<Button, SidebarItem> _sidebarItems = new();
    private Point? _sidebarDragStart;
    private Button? _sidebarDragButton;
    private InsertionAdorner? _insertion;

    internal static IEnumerable<string> DefaultFavorites()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return KnownFolders.GetPath(KnownFolders.Recent) ?? Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        // Skutočné umiestnenie (Stiahnuté môžu byť presunuté na iný disk alebo do OneDrive).
        yield return KnownFolders.GetPath(KnownFolders.Downloads) ?? Path.Combine(home, "Downloads");
    }

    /// <summary>Ikona a názov obľúbenej položky: známe priečinky po slovensky, ostatné podľa názvu priečinka.</summary>
    internal static (string Glyph, string Title) FavoriteLook(string path)
    {
        bool Is(string? known) => known is not null && SidebarLists.Normalize(known).Equals(SidebarLists.Normalize(path), StringComparison.OrdinalIgnoreCase);
        if (Is(KnownFolders.GetPath(KnownFolders.Recent)) || Is(Environment.GetFolderPath(Environment.SpecialFolder.Recent))) return ("", T("Nedávne"));
        if (Is(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))) return ("", T("Plocha"));
        if (Is(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))) return ("", T("Dokumenty"));
        if (Is(KnownFolders.GetPath(KnownFolders.Downloads))) return ("", T("Stiahnuté"));
        if (Is(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))) return ("", T("Obrázky"));
        if (Is(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic))) return ("", T("Hudba"));
        if (Is(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos))) return ("", T("Videá"));
        var name = Path.GetFileName(SidebarLists.Normalize(path));
        // Koreň zdieľaného priečinka alebo distribúcie WSL (\\Mac\Home, \\wsl.localhost\Ubuntu): nie je to disk s písmenom.
        if (string.IsNullOrEmpty(name) && path.StartsWith(@"\\", StringComparison.Ordinal)) return ("\uE8B7", DriveGroups.ShareName(path));
        if (Finder.Core.Remote.RemotePath.Parse(path) is { ServerPath: "/" } server) return (GlyphNetworkDrive, server.Address.Host);
        if (string.IsNullOrEmpty(name)) return ("", DriveLabel(new DriveInfo(path)));   // koreň disku
        return ("", name);
    }

    private List<string> Favorites => App.Settings.Favorites ?? DefaultFavorites().ToList();

    private void RegisterSidebarItem(Button button, string group, string key)
    {
        _sidebarItems[button] = new SidebarItem(group, key);
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _sidebarDragStart = e.GetPosition(SidebarPanel);
            _sidebarDragButton = button;
        };
        button.PreviewMouseMove += OnSidebarItemMouseMove;
        if (group == GroupFavorites)
        {
            var menu = new ContextMenu();
            menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(key), ""));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(T("Odstrániť z Obľúbených"), null, () => SetFavorites(SidebarLists.Remove(Favorites, key)), ""));
            button.ContextMenu = menu;
        }
    }

    private void RegisterSectionHeader(Button header, Panel section, string id)
    {
        _sectionHeaders[header] = (id, section);
        header.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _sidebarDragStart = e.GetPosition(SidebarPanel);
            _sidebarDragButton = header;
        };
        header.PreviewMouseMove += OnSidebarItemMouseMove;
        var menu = new ContextMenu();
        var reset = Item(T("Obnoviť pôvodné poradie sekcií"), null, () =>
        {
            App.Settings.SidebarOrder.Remove(GroupSections);
            App.Settings.Save();
            RebuildSidebarEverywhere();
        }, "");
        reset.IsEnabled = App.Settings.SidebarOrder.ContainsKey(GroupSections);
        menu.Items.Add(reset);
        header.ContextMenu = menu;
    }

    private void OnSidebarItemMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _sidebarDragStart is not { } start || sender is not Button button
            || !ReferenceEquals(button, _sidebarDragButton)) return;
        SidebarItem? item = _sidebarItems.TryGetValue(button, out var found) ? found
            : _sectionHeaders.TryGetValue(button, out var header) ? new SidebarItem(GroupSections, header.Id) : null;
        if (item is null) return;
        var delta = e.GetPosition(SidebarPanel) - start;
        if (Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance * 2 && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance * 2) return;
        _sidebarDragStart = null;
        var data = new DataObject(SidebarDragFormat, item.Group + "\n" + item.Key);
        DragDrop.DoDragDrop(button, data, DragDropEffects.Move);
        HideInsertion();
    }

    // ---------------------------------------------------------------- cieľ ťahania (ľavý panel)

    private void InitSidebarDrop()
    {
        SidebarPanel.AllowDrop = true;
        SidebarPanel.Background ??= Brushes.Transparent;   // aby prázdne miesto prijímalo ťahanie
        SidebarPanel.DragOver += OnSidebarDragOver;
        SidebarPanel.DragLeave += (_, _) => HideInsertion();
        SidebarPanel.Drop += OnSidebarDrop;
    }

    /// <summary>Kam by položka padla: tlačidlo, jeho skupina a či pred neho alebo za neho.</summary>
    private (Button? Target, SidebarItem? Item, bool After) DropTarget(DragEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is Button button && _sidebarItems.TryGetValue(button, out var item))
                return (button, item, e.GetPosition(button).Y > button.ActualHeight / 2);
            if (ReferenceEquals(node, SidebarPanel)) break;
        }
        return (null, null, false);
    }

    /// <summary>Kam by padla ťahaná sekcia: pred / za sekciu, nad ktorou je myš (nadpis aj jej položky).</summary>
    private (UIElement? Target, string? Id, bool After) SectionDropTarget(DragEventArgs e)
    {
        var y = e.GetPosition(SidebarPanel).Y;
        foreach (var (header, (id, section)) in _sectionHeaders)
        {
            var top = header.TranslatePoint(new Point(0, 0), SidebarPanel).Y;
            var last = section.IsVisible ? (UIElement)section : header;
            var bottom = last.TranslatePoint(new Point(0, last.RenderSize.Height), SidebarPanel).Y;
            if (y < top || y > bottom) continue;
            var after = y > (top + bottom) / 2;
            return (after ? last : header, id, after);
        }
        return (null, null, false);
    }

    private void MoveSection(string id, string targetId, bool after)
    {
        if (id == targetId) return;
        var order = _sectionHeaders.Values.Select(v => v.Id).ToList();   // poradie, ako je zobrazené
        var index = order.IndexOf(targetId) + (after ? 1 : 0);
        var moved = SidebarLists.Move(order, id, index);
        // Práve skryté sekcie (Vysúvateľné médiá bez USB, Cloud bez služieb) ostanú za svojím doterajším susedom,
        // nie na konci – inak by sa USB po pripojení ukázalo pod Štítkami.
        var saved = SidebarLists.WithDefaults(DefaultSectionOrder, App.Settings.SidebarOrder.GetValueOrDefault(GroupSections));
        App.Settings.SidebarOrder[GroupSections] = SidebarLists.WithDefaults(saved, moved);
        App.Settings.Save();
        RebuildSidebarEverywhere();
    }

    private static (string Group, string Key)? DraggedSidebarItem(IDataObject data) =>
        data.GetData(SidebarDragFormat) is string raw && raw.Split('\n', 2) is [var group, var key] ? (group, key) : null;

    /// <summary>Priečinky z ťahaných súborov (zo stĺpcov aj z Prieskumníka); súbory sa ignorujú.</summary>
    private static List<string> DraggedFolders(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] paths
            ? paths.Where(Directory.Exists).ToList()
            : new List<string>();

    /// <summary>Cieľ pre priečinky: položka Obľúbených, alebo nadpis / prázdne miesto pod Obľúbenými (na koniec).</summary>
    private (Button? Target, bool After)? FavoritesDropTarget(DragEventArgs e)
    {
        var (target, item, after) = DropTarget(e);
        if (item?.Group == GroupFavorites) return (target, after);
        // Nad nadpisom „Obľúbené" alebo v jeho sekcii mimo položiek → na koniec.
        var favButtons = _sidebarItems.Where(p => p.Value.Group == GroupFavorites).Select(p => p.Key).ToList();
        var section = favButtons.FirstOrDefault()?.Parent as Panel;
        var y = e.GetPosition(SidebarPanel).Y;
        if (section is not null && section.IsVisible)
        {
            var bottom = section.TranslatePoint(new Point(0, section.ActualHeight), SidebarPanel).Y;
            if (y <= bottom + 8 && target is null) return (favButtons.LastOrDefault(), true);
        }
        return null;
    }

    private void OnSidebarDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        if (DraggedSidebarItem(e.Data) is { Group: GroupSections } section)
        {
            var (target, id, after) = SectionDropTarget(e);
            if (target is not null && id is not null && id != section.Key)
            {
                e.Effects = DragDropEffects.Move;
                ShowInsertion(target, after);
            }
            else HideInsertion();
        }
        else if (DraggedSidebarItem(e.Data) is { } dragged)
        {
            var (target, item, after) = DropTarget(e);
            if (target is not null && item is not null && item.Group == dragged.Group)
            {
                e.Effects = DragDropEffects.Move;
                ShowInsertion(target, after);
            }
            else HideInsertion();
        }
        else if (DraggedFolders(e.Data).Count > 0 && FavoritesDropTarget(e) is { } fav)
        {
            e.Effects = DragDropEffects.Link;   // pridá odkaz, súbory sa nehýbu
            if (fav.Target is not null) ShowInsertion(fav.Target, fav.After);
        }
        else HideInsertion();
        e.Handled = true;
    }

    private void OnSidebarDrop(object sender, DragEventArgs e)
    {
        HideInsertion();
        e.Handled = true;
        if (DraggedSidebarItem(e.Data) is { Group: GroupSections } section)
        {
            var (_, id, after) = SectionDropTarget(e);
            if (id is not null) MoveSection(section.Key, id, after);
            e.Effects = DragDropEffects.Move;
            return;
        }
        if (DraggedSidebarItem(e.Data) is { } dragged)
        {
            var (target, item, after) = DropTarget(e);
            if (target is null || item is null || item.Group != dragged.Group || item.Key == dragged.Key) return;
            var keys = _sidebarItems.Where(p => p.Value.Group == dragged.Group).Select(p => p.Value.Key).ToList();
            var index = keys.FindIndex(k => k.Equals(item.Key, StringComparison.OrdinalIgnoreCase)) + (after ? 1 : 0);
            var moved = SidebarLists.Move(keys, dragged.Key, index);
            if (dragged.Group == GroupFavorites) SetFavorites(MergeFavorites(moved));
            else
            {
                App.Settings.SidebarOrder[dragged.Group] = moved;
                App.Settings.Save();
                BuildSidebar();
            }
            e.Effects = DragDropEffects.Move;
            return;
        }

        var folders = DraggedFolders(e.Data);
        if (folders.Count == 0 || FavoritesDropTarget(e) is not { } fav) return;
        var favorites = Favorites;
        var at = favorites.Count;
        if (fav.Target is not null && _sidebarItems.TryGetValue(fav.Target, out var targetItem))
        {
            var i = favorites.FindIndex(k => SidebarLists.Normalize(k).Equals(SidebarLists.Normalize(targetItem.Key), StringComparison.OrdinalIgnoreCase));
            if (i >= 0) at = i + (fav.After ? 1 : 0);
        }
        SetFavorites(SidebarLists.Insert(favorites, folders, at));
        e.Effects = DragDropEffects.Link;
    }

    /// <summary>Zobrazené Obľúbené nemusia byť všetky (neexistujúci priečinok sa skryje) – tie sa zachovajú na konci.</summary>
    private List<string> MergeFavorites(List<string> visibleOrder)
    {
        var hidden = Favorites.Where(f => !visibleOrder.Contains(f, StringComparer.OrdinalIgnoreCase));
        return visibleOrder.Concat(hidden).ToList();
    }

    private void SetFavorites(List<string> favorites)
    {
        App.Settings.Favorites = favorites;
        App.Settings.Save();
        BuildSidebar();
    }

    private void ShowInsertion(UIElement target, bool after)
    {
        if (_insertion is { } existing && ReferenceEquals(existing.AdornedElement, target))
        {
            existing.After = after;
            return;
        }
        HideInsertion();
        if (AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        _insertion = new InsertionAdorner(target) { After = after };
        layer.Add(_insertion);
    }

    private void HideInsertion()
    {
        if (_insertion is null) return;
        AdornerLayer.GetAdornerLayer(_insertion.AdornedElement)?.Remove(_insertion);
        _insertion = null;
    }

    /// <summary>Modrá čiarka nad / pod položkou, kam ťahaná položka padne.</summary>
    private sealed class InsertionAdorner : Adorner
    {
        private bool _after;

        public InsertionAdorner(UIElement element) : base(element) => IsHitTestVisible = false;

        public bool After
        {
            get => _after;
            set
            {
                if (_after == value) return;
                _after = value;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            var size = AdornedElement.RenderSize;
            var brush = Application.Current.TryFindResource("FinderAccentBrush") as Brush ?? Brushes.DodgerBlue;
            var y = _after ? size.Height + 1 : -1;
            dc.DrawRoundedRectangle(brush, null, new Rect(4, y - 1, Math.Max(0, size.Width - 8), 2), 1, 1);
            dc.DrawEllipse(brush, null, new Point(4, y), 3, 3);
        }
    }

    // ---------------------------------------------------------------- zdroj ťahania (stĺpce, zoznamy, hľadanie)

    private Point? _itemDragStart;

    /// <summary>Položky zo zoznamov sa dajú ťahať ako súbory (do Obľúbených, do Prieskumníka, na Plochu).</summary>
    private void InitItemDrag()
    {
        AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            _itemDragStart = ItemUnder(e.OriginalSource) is not null ? e.GetPosition(this) : null;
            // Klik na už vybranú položku pri výbere viacerých: WPF by výber hneď zrušil a ťahať by sa dala len jedna.
            // Ako vo Finderi: výber ostane, zúži sa až pri pustení myši bez ťahania.
            _collapseOnUp = null;
            if (e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None
                && ContainerUnder(e.OriginalSource) is { IsSelected: true } row
                && ItemsControl.ItemsControlFromItemContainer(row) is ListBox { SelectedItems.Count: > 1 } list)
            {
                _collapseOnUp = (list, row.DataContext);
                row.Focus();
                e.Handled = true;
            }
        }), handledEventsToo: true);
        AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) =>
        {
            if (_collapseOnUp is { } pending) pending.List.SelectedItem = pending.Item;
            _collapseOnUp = null;
        }), handledEventsToo: true);
        AddHandler(PreviewMouseMoveEvent, new MouseEventHandler((_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _itemDragStart is not { } start) return;
            var delta = e.GetPosition(this) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance * 2
                && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance * 2) return;
            _itemDragStart = null;
            _collapseOnUp = null;
            // Nie vnútri ZIP (cesta neexistuje) ani z Koša (fyzické $R súbory by sa skopírovali s nezmyselným názvom).
            if (ItemUnder(e.OriginalSource) is not { } item || !CanDrag(item) || VirtualFolderProvider.IsInRecycleBin(item.FullPath)) return;
            // Ťahá sa celý výber, ak je položka jeho súčasťou (ako vo Finderi).
            var selected = SelectedItems;
            var dragged = selected.Count > 1 && selected.Contains(item) ? selected.Where(CanDrag).ToList() : new List<FileSystemItem> { item };
            var data = FileData(dragged.Select(d => d.FullPath).ToList());
            DragDrop.DoDragDrop((DependencyObject)e.OriginalSource, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }), handledEventsToo: true);
    }

    private static bool CanDrag(FileSystemItem item) => Finder.Core.Remote.RemotePath.IsRemote(item.FullPath) || Path.Exists(item.FullPath);

    /// <summary>Položka súboru / priečinka pod myšou (nie počas premenovania v riadku).</summary>
    private (ListBox List, object Item)? _collapseOnUp;

    private static ListBoxItem? ContainerUnder(object source)
    {
        for (var node = source as DependencyObject; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is TextBox or System.Windows.Controls.Primitives.ScrollBar or System.Windows.Controls.Primitives.Thumb) return null;
            if (node is ListBoxItem { DataContext: FileSystemItem } row) return row;
        }
        return null;
    }

    private static FileSystemItem? ItemUnder(object source)
    {
        for (var node = source as DependencyObject; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is TextBox or System.Windows.Controls.Primitives.ScrollBar or System.Windows.Controls.Primitives.Thumb) return null;
            if (node is ListBoxItem { DataContext: FileSystemItem item }) return item;
        }
        return null;
    }
}
