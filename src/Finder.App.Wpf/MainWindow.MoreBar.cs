using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Druhý riadok lišty s ďalšími funkciami (dvojitá šípka vpravo alebo Ctrl+Shift+E). V základe je skrytý, takže malé okno
/// vyzerá ako predtým. Ďalšia funkcia = jeden riadok v <see cref="CreateMoreTools"/>; pridávať len hotové funkcie.
/// </summary>
public partial class MainWindow
{
    private const double MoreBarHeight = 58;

    /// <summary>Tlačidlo druhého riadka. <paramref name="Run"/> dostane tlačidlo (kvôli umiestneniu ponuky).</summary>
    /// <param name="Icon">Tvar v štvorci 16 × 16, kreslí sa obrysom.</param>
    /// <param name="Enabled">Kedy sa dá použiť; null = vždy.</param>
    /// <param name="Count">Malé číslo pri ikonke (0 = nič), napr. počet súborov v zásobníku.</param>
    /// <param name="StartsGroup">Pred tlačidlom je deliaca čiara.</param>
    private sealed record MoreTool(string Name, string ToolTip, string Icon, Action<Button> Run,
        Func<bool>? Enabled = null, Func<int>? Count = null, bool StartsGroup = false);

    private readonly List<(MoreTool Tool, Button Button, Border Badge)> _moreButtons = new();

    private IEnumerable<MoreTool> CreateMoreTools()
    {
        yield return new(T("Štítky"), T("Štítky vybraných položiek"), "M2,2.5 H7.5 L14,9 L9,14 L2,7.5 Z M5,5.5 H5.1",
            button => OnTagsClick(button, new RoutedEventArgs()));
        yield return new(T("Plochy"), T("Uložené skupiny kariet"), "M2,5.5 H11 V12.5 H2 Z M5,5.5 V3.5 H14 V10.5 H11",
            button => ShowToolMenu(button, WorkspaceItems()));
        yield return new(T("Zásobník"), T("Otvoriť alebo zavrieť zásobník súborov"),
            "M2,9.5 V12.5 H14 V9.5 M2,9.5 H5.5 L6.5,11 H9.5 L10.5,9.5 H14 M4,7 H12 M5,4.5 H11",
            _ => ToggleShelf(), Count: () => App.Shelf.Count, StartsGroup: true);
        yield return new(T("Akcie"), T("Rýchle akcie s vybranými obrázkami"), "M9,1.5 L3.5,9 H8 L7,14.5 L12.5,7 H8 Z",
            button => ShowToolMenu(button, QuickActionItems(SelectedItems)), () => OffersQuickActions(SelectedItems));
        yield return new(T("Archív"), T("Komprimovať alebo rozbaliť vybrané položky"), "M2,3 H14 V6 H2 Z M3,6 V13.5 H13 V6 M6.5,8.5 H9.5",
            button => ShowToolMenu(button, ArchiveItems(SelectedItems)),
            () => SelectedItems is { Count: > 0 } items && items.All(i => IsRealFolderPath(i.FullPath) && !VirtualFolderProvider.IsInRecycleBin(i.FullPath)));
        yield return new(T("Premenovať"), T("Premenovať vybrané položky (F2)"),
            "M2,13.5 L2.7,10.5 L10.5,2.7 L12.8,5 L5,12.8 Z M9,4.2 L11.3,6.5 M9,13.5 H14",
            _ => RenameSelection(), () => ActiveItem is not null);
        yield return new(T("Filter"), T("Ukázať v priečinku len položky s daným textom v názve (Ctrl+Shift+F)"),
            "M2,3 H14 L9.5,8.5 V13 L6.5,11.5 V8.5 Z",
            _ => ToggleFilter(), () => _nav.CurrentPath is not null && !_searchActive, StartsGroup: true);
        yield return new(T("Miesto"), T("Čo zaberá miesto v priečinku alebo na disku"),
            "M8,2 A6,6 0 1 0 14,8 H8 Z M10.5,1.7 A5,5 0 0 1 14.3,5.5 H10.5 Z",
            _ => ShowDiskUsage(), () => DiskUsageTarget is not null);
        yield return new(T("Duplikáty"), T("Nájsť súbory s rovnakým obsahom vo vybranom alebo otvorenom priečinku"),
            "M5.5,5.5 H13.5 V13.5 H5.5 Z M10.5,5.5 V2.5 H2.5 V10.5 H5.5",
            _ => ShowDuplicates(), () => DiskUsageTarget is not null);
        yield return new(T("Porovnať"), T("Porovnať priečinky v dvoch paneloch alebo dva vybrané priečinky"),
            "M2,5 H10 M9.5,2.5 L12,5 L9.5,7.5 M14,11 H4 M6.5,8.5 L4,11 L6.5,13.5",
            _ => ShowCompare(), () => DiskUsageTarget is not null || SelectedItems is [{ IsDirectory: true }, { IsDirectory: true }]);
        yield return new(T("Server"), T("Pripojiť sa k serveru (Ctrl+K)"),
            "M2.5,2.5 H13.5 V6.5 H2.5 Z M2.5,9.5 H13.5 V13.5 H2.5 Z M5,4.5 H5.1 M5,11.5 H5.1",
            _ => ShowConnectDialog(), StartsGroup: true);
    }

    /// <summary>Vybraný priečinok alebo disk, inak otvorený priečinok. Null pri virtuálnych miestach a v archíve.</summary>
    private string? DiskUsageTarget
    {
        get
        {
            var path = SelectedItems is [{ IsDirectory: true } one] ? one.FullPath : ActiveFolder;
            return path is not null && IsRealFolderPath(path) && !VirtualFolderProvider.IsInRecycleBin(path) ? path : null;
        }
    }

    private DiskUsageWindow? ShowDiskUsage(string? folder = null)
    {
        if ((folder ?? DiskUsageTarget) is not { } path || (folder is null && InArchive(path, isFolder: true))) return null;
        var window = new DiskUsageWindow(this, path, RevealFromTool);
        window.Show();
        return window;
    }

    private ContextMenu? _toolMenu;

    private void ShowToolMenu(Button button, IReadOnlyList<Control> entries)
    {
        if (entries.Count == 0) return;
        var menu = new ContextMenu { PlacementTarget = button.IsVisible ? button : MoreToggle, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, FlowDirection = button.FlowDirection };
        foreach (var entry in entries) menu.Items.Add(entry);
        menu.IsOpen = true;
        _toolMenu = menu;
    }

    /// <summary>Test v CI: klik na tlačidlo druhého riadka; vráti stav tlačidla a položky otvorenej ponuky.</summary>
    internal string ClickToolForKeyTest(string name)
    {
        var button = _moreButtons.FirstOrDefault(b => b.Tool.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Button;
        if (button is null) return "missing";
        if (!button.IsEnabled) return "disabled";
        _toolMenu = null;
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        var entries = _toolMenu?.Items.OfType<MenuItem>().Select(i => i.Header?.ToString()) ?? [];
        if (_toolMenu is not null) _toolMenu.IsOpen = false;
        return "clicked menu=[" + string.Join(", ", entries) + "]";
    }

    private void InitMoreBar()
    {
        foreach (var tool in CreateMoreTools())
        {
            if (tool.StartsGroup && MoreBarPanel.Children.Count > 0)
            {
                var line = new Rectangle { Width = 1, Height = 34, Margin = new Thickness(7, 0, 7, 0) };
                line.SetResourceReference(Shape.FillProperty, "FinderBorderBrush");
                MoreBarPanel.Children.Add(line);
            }

            var icon = new Path { Data = Geometry.Parse(tool.Icon), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            icon.SetBinding(Shape.StrokeProperty, new Binding(nameof(Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            var canvas = new Canvas { Width = 16, Height = 16 };
            canvas.Children.Add(icon);

            var count = new TextBlock { FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            count.SetResourceReference(TextBlock.ForegroundProperty, "FinderOnAccentBrush");
            var badge = new Border
            {
                Child = count,
                MinWidth = 15,
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                Padding = new Thickness(3, 0, 3, 0),
                Margin = new Thickness(26, -4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed,
            };
            badge.SetResourceReference(Border.BackgroundProperty, "FinderAccentBrush");

            var top = new Grid();
            top.Children.Add(new Viewbox { Width = 18, Height = 18, Child = canvas });
            top.Children.Add(badge);
            var content = new StackPanel();
            content.Children.Add(top);
            content.Children.Add(new TextBlock { Text = tool.Name, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });

            var button = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                Height = 48,
                MinWidth = 62,
                Padding = new Thickness(6, 0, 6, 0),
                Content = content,
                ToolTip = tool.ToolTip,
            };
            AutomationProperties.SetName(button, tool.Name);
            button.Click += (_, _) => tool.Run(button);
            MoreBarPanel.Children.Add(button);
            _moreButtons.Add((tool, button, badge));
        }
        EventHandler shelfChanged = (_, _) => UpdateMoreBar();
        App.Shelf.Changed += shelfChanged;
        Closed += (_, _) => App.Shelf.Changed -= shelfChanged;
        MoreToggle.IsChecked = App.Options.More || App.Settings.MoreToolbar;
        ShowMoreBar();
    }

    private void OnMoreToggleClick(object sender, RoutedEventArgs e)
    {
        ShowMoreBar();
        App.Settings.MoreToolbar = MoreToggle.IsChecked == true;   // ďalšie okno a ďalšie spustenie začnú rovnako
        App.Settings.Save();
    }

    private void ToggleMoreBar()
    {
        MoreToggle.IsChecked = MoreToggle.IsChecked != true;
        OnMoreToggleClick(MoreToggle, new RoutedEventArgs());
    }

    private void ShowMoreBar()
    {
        var show = MoreToggle.IsChecked == true;
        MoreBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        BodyGrid.Margin = new Thickness(0, show ? MoreBarHeight : 0, 0, 0);
        MoreGlyphRotate.Angle = show ? 180 : 0;
        MoreToggle.ToolTip = show ? T("Skryť ďalšie funkcie (Ctrl+Shift+E)") : T("Ďalšie funkcie (Ctrl+Shift+E)");
        UpdateMoreBar();
    }

    /// <summary>Dostupnosť tlačidiel a počty podľa výberu. Volá sa po zmene výberu.</summary>
    internal void UpdateMoreBar()
    {
        if (MoreBar.Visibility != Visibility.Visible) return;
        foreach (var (tool, button, badge) in _moreButtons)
        {
            button.IsEnabled = tool.Enabled?.Invoke() ?? true;
            var count = tool.Count?.Invoke() ?? 0;
            badge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)badge.Child).Text = count.ToString(Sk);
        }
    }

    private void RenameSelection()
    {
        if (SelectedItems is { Count: > 1 } many) _ = RenameManyAsync(many);
        else if (ActiveItem is { } item) Rename(item);
    }

    private void OnDualToggleClick(object sender, RoutedEventArgs e) => ToggleDualPane();

    /// <summary>Jedna ikonka: ukazuje režim, do ktorého sa klikom prepne (dva panely / jeden panel).</summary>
    private void UpdateDualButton()
    {
        var dual = _tab.Right is not null;
        DualIcon.Data = (Geometry)FindResource(dual ? "ViewSinglePaneGeometry" : "ViewDualPaneGeometry");
        DualButton.ToolTip = dual ? T("Prepnúť na jeden panel (Ctrl+Shift+S)") : T("Prepnúť na dva panely (Ctrl+Shift+S)");
        AutomationProperties.SetName(DualButton, (string)DualButton.ToolTip);
    }
}
