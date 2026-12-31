using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Možnosti zobrazenia (Ctrl+J, ako Cmd+J vo Finderi): veľkosť ikon a písma pre priečinok, s „Použiť ako predvolené".
/// Prejsť na priečinok (Ctrl+Shift+G, Ctrl+L): písanie cesty v adresnom riadku, ~ = domov, Tab doplní názov.
/// </summary>
public partial class MainWindow
{
    private const string DefaultViewKey = "*";

    private static string ViewKey(string folder) => folder.TrimEnd('\\').ToLowerInvariant();

    private ViewOptions OptionsFor(string? folder) =>
        folder is not null && App.Settings.ViewOptions.TryGetValue(ViewKey(folder), out var own) ? own
        : App.Settings.ViewOptions.TryGetValue(DefaultViewKey, out var fallback) ? fallback
        : new ViewOptions();

    /// <summary>Po zmene priečinka (koreň zobrazenia) nastaví panelu jeho veľkosť ikon a písma.</summary>
    private void SyncViewOptions(PaneState pane, bool force = false)
    {
        var folder = SortFolderOf(pane);
        var view = ViewOf(pane);
        if (folder == view.OptionsFolder && !force) return;
        view.OptionsFolder = folder;
        if (ApplyViewOptions(view, OptionsFor(folder)) && pane.View == ViewMode.Icons)
        {
            // Ikony v novej veľkosti (FileIcon načíta obrázok podľa svojej šírky pri vytvorení).
            _syncingAltView = true;
            DateGrouping.Reset(view.Views.IconsList);
            _syncingAltView = false;
            UpdateAltView(pane);
        }
    }

    /// <returns>True, ak sa zmenila veľkosť ikon.</returns>
    private bool ApplyViewOptions(PaneView view, ViewOptions options)
    {
        var resources = view.Views.Resources;
        var icon = Math.Clamp(options.IconSize, 32, 256);
        var text = Math.Clamp(options.TextSize, 10, 18);
        var changedIcon = !resources.Contains("IconSize") || (double)resources["IconSize"] != icon;
        resources["IconSize"] = icon;
        resources["IconFolderWidth"] = icon * 0.94;
        resources["IconFolderHeight"] = icon * 0.82;
        resources["IconLabelSize"] = text - 1;
        resources["IconLabelMaxHeight"] = (text - 1) * 3;
        // Tento počítač: pod názvom disku je ešte pásik obsadenia a „X voľných z Y" (vyššia a širšia dlaždica).
        var drives = string.Equals(view.OptionsFolder, Finder.Core.Navigation.VirtualPlaces.ThisPc, StringComparison.OrdinalIgnoreCase);
        var extra = drives ? 26 : 0;
        var tileWidth = Math.Max(drives ? 140 : 104, icon + 40);
        resources["IconTileWidth"] = tileWidth;
        resources["IconTileHeight"] = icon + 12 + (text - 1) * 3 + 6 + extra;
        resources["IconCellWidth"] = tileWidth + 8;
        resources["IconCellHeight"] = icon + 12 + (text - 1) * 3 + 14 + extra;
        foreach (var list in new Control[] { view.Scroll, view.Views.DetailsList, view.Views.IconsList }) list.FontSize = text;
        if (ReferenceEquals(view, _leftPane)) SearchList.FontSize = text;
        return changedIcon;
    }

    private System.Windows.Controls.Primitives.Popup ShowViewOptions(UIElement? placement = null)
    {
        var folder = SortFolder;
        var current = OptionsFor(folder);
        // Vlastné okienko (Popup), nie ContextMenu: položka menu má pevnú výšku 32 px a panel by orezala na nadpis.
        var menu = new System.Windows.Controls.Primitives.Popup
        {
            StaysOpen = false,
            AllowsTransparency = true,
            PlacementTarget = placement ?? (_view == ViewMode.Columns ? ActivePane.Host : ActivePane.Views),
            Placement = placement is not null ? System.Windows.Controls.Primitives.PlacementMode.Bottom : System.Windows.Controls.Primitives.PlacementMode.MousePoint,
            FlowDirection = FlowDirection,
        };

        var name = folder is null ? "" : DisplayName(PathSegments.Split(folder)[^1]);
        var panel = new StackPanel { Margin = new Thickness(12, 8, 12, 8), Width = 260 };
        panel.Children.Add(new TextBlock { Text = F("Možnosti zobrazenia: {0}", name), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis });

        var iconLabel = new TextBlock { Text = F("Veľkosť ikon: {0:0} px", current.IconSize) };
        var iconSlider = new Slider { Minimum = 32, Maximum = 256, Value = current.IconSize, TickFrequency = 16, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 10) };
        panel.Children.Add(iconLabel);
        panel.Children.Add(iconSlider);

        panel.Children.Add(new TextBlock { Text = T("Veľkosť písma:") });
        var textSize = new ComboBox { Margin = new Thickness(0, 4, 0, 12), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 90 };
        foreach (var size in new[] { 10, 11, 12, 13, 14, 15, 16, 18 }) textSize.Items.Add(size);
        textSize.SelectedItem = (int)current.TextSize;
        panel.Children.Add(textSize);

        // Zoradenie a zoskupenie (ako Cmd+J vo Finderi): radenie platí pre priečinok, kde používateľ je.
        panel.Children.Add(new TextBlock { Text = T("Zoradiť podľa") });
        var sortBox = new ComboBox { Margin = new Thickness(0, 4, 0, 12), HorizontalAlignment = HorizontalAlignment.Stretch };
        var sortFields = new[] { (T("Názov"), SortField.Name), (T("Druh"), SortField.Kind), (T("Dátum zmeny"), SortField.Modified), (T("Veľkosť"), SortField.Size) };
        foreach (var (title, _) in sortFields) sortBox.Items.Add(title);
        sortBox.SelectedIndex = Array.FindIndex(sortFields, f => f.Item2 == _sortField);
        sortBox.SelectionChanged += (_, _) =>
        {
            if (sortBox.SelectedIndex < 0) return;
            var field = sortFields[sortBox.SelectedIndex].Item2;
            if (field != _sortField) ApplySort(field, field == SortField.Modified);
        };
        panel.Children.Add(sortBox);

        panel.Children.Add(new TextBlock { Text = T("Zoskupiť podľa") });
        var groupBox = new ComboBox { Margin = new Thickness(0, 4, 0, 12), HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var mode in UserGroupModes) groupBox.Items.Add(ItemGroups.Title(mode));
        var chosenGroup = Enum.TryParse<GroupMode>(App.Settings.GroupBy, out var g) ? g : GroupMode.Auto;
        groupBox.SelectedIndex = Array.IndexOf(UserGroupModes, chosenGroup);
        groupBox.SelectionChanged += (_, _) =>
        {
            if (groupBox.SelectedIndex >= 0) ApplyGroup(UserGroupModes[groupBox.SelectedIndex]);
        };
        panel.Children.Add(groupBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var asDefault = new Button { Content = T("Použiť ako predvolené"), Style = (Style)FindResource("OutlineButton"), Margin = new Thickness(0, 0, 8, 0) };
        var close = new Button { Content = T("Hotovo"), Style = (Style)FindResource("AccentButton"), MinWidth = 70 };
        buttons.Children.Add(asDefault);
        buttons.Children.Add(close);
        panel.Children.Add(buttons);
        menu.Child = new Border
        {
            Margin = new Thickness(10, 4, 10, 14),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = (Brush)FindResource("FinderMenuBrush"),
            BorderBrush = (Brush)FindResource("FinderBorderBrush"),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Direction = 270, Opacity = 0.22 },
            Child = panel,
        };
        TextElement.SetForeground(panel, (Brush)FindResource("FinderTextBrush"));

        ViewOptions Read() => new() { IconSize = iconSlider.Value, TextSize = textSize.SelectedItem is int t ? t : 13 };
        void Save(string key)
        {
            App.Settings.ViewOptions[key] = Read();
            App.Settings.Save();
            foreach (var pane in _tab.Panes) SyncViewOptions(pane, force: true);
        }
        iconSlider.ValueChanged += (_, _) =>
        {
            iconLabel.Text = F("Veľkosť ikon: {0:0} px", iconSlider.Value);
            if (folder is not null) Save(ViewKey(folder));
        };
        textSize.SelectionChanged += (_, _) =>
        {
            if (folder is not null) Save(ViewKey(folder));
        };
        asDefault.Click += (_, _) =>
        {
            // Ako Finder: predvolené pre všetky priečinky, vlastné nastavenia ostatných sa zrušia.
            var options = Read();
            App.Settings.ViewOptions.Clear();
            App.Settings.ViewOptions[DefaultViewKey] = options;
            App.Settings.Save();
            foreach (var pane in _tab.Panes) SyncViewOptions(pane, force: true);
            menu.IsOpen = false;
        };
        close.Click += (_, _) => menu.IsOpen = false;
        menu.IsOpen = true;
        iconSlider.Focus();
        return menu;
    }

    // ---------------------------------------------------------------- Prejsť na priečinok

    private void GoToFolder()
    {
        if (AddressHost.Visibility == Visibility.Visible)
        {
            OnAddressHostClick(AddressHost, null!);
            return;
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var text = RenameDialog.Ask(this, Finder.Core.Remote.RemotePath.Display(_nav.CurrentPath ?? home), isDirectory: true, title: T("Prejsť na priečinok"),
            label: T("Cesta (~ = domovský priečinok):"), okText: T("Prejsť"), validateName: false);
        if (text is null) return;
        var path = Environment.ExpandEnvironmentVariables(GoToPath.Expand(text, home));
        OpenTyped(path);
    }

    /// <summary>Tab v adresnom riadku: doplní názov priečinka (ako vo Finderi v okne Prejsť na priečinok).</summary>
    private async Task CompleteAddressAsync()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var typed = Environment.ExpandEnvironmentVariables(GoToPath.Expand(AddressBox.Text, home));
        var (parent, _) = GoToPath.Split(typed);
        if (parent.Length == 0 || Finder.Core.Remote.RemotePath.IsRemote(typed)) return;
        var children = await Task.Run(() =>
        {
            try
            {
                return Directory.EnumerateDirectories(parent).Select(Path.GetFileName).OfType<string>().ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return new List<string>();
            }
        });
        if (GoToPath.Complete(typed, children) is { } completed && AddressBox.IsVisible)
        {
            AddressBox.Text = completed;
            AddressBox.CaretIndex = completed.Length;
        }
    }
}
