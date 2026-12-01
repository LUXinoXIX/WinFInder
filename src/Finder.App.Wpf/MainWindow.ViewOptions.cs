using System.IO;
using System.Windows;
using System.Windows.Controls;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Možnosti zobrazenia (Ctrl+J, ako Cmd+J vo Finderi): veľkosť ikon a písma pre priečinok, s „Použiť ako predvolené".
/// Prejsť na priečinok (Ctrl+Shift+G, Ctrl+L): písanie cesty v adresnom riadku, ~ = domov, Tab doplní názov.
/// </summary>
public partial class MainWindow
{
    private const string DefaultViewKey = "*";
    private string? _viewOptionsFolder;

    private static string ViewKey(string folder) => folder.TrimEnd('\\').ToLowerInvariant();

    private ViewOptions OptionsFor(string? folder) =>
        folder is not null && App.Settings.ViewOptions.TryGetValue(ViewKey(folder), out var own) ? own
        : App.Settings.ViewOptions.TryGetValue(DefaultViewKey, out var fallback) ? fallback
        : new ViewOptions();

    /// <summary>Po zmene priečinka (koreň zobrazenia) nastaví jeho veľkosť ikon a písma.</summary>
    private void SyncViewOptions()
    {
        var folder = SortFolder;
        if (folder == _viewOptionsFolder && Resources.Contains("IconSize")) return;
        _viewOptionsFolder = folder;
        ApplyViewOptions(OptionsFor(folder));
    }

    private void ApplyViewOptions(ViewOptions options)
    {
        var icon = Math.Clamp(options.IconSize, 32, 256);
        var text = Math.Clamp(options.TextSize, 10, 18);
        var changedIcon = !Resources.Contains("IconSize") || (double)Resources["IconSize"] != icon;
        Resources["IconSize"] = icon;
        Resources["IconFolderWidth"] = icon * 0.94;
        Resources["IconFolderHeight"] = icon * 0.82;
        Resources["IconLabelSize"] = text - 1;
        Resources["IconLabelMaxHeight"] = (text - 1) * 3;
        // Tento počítač: pod názvom disku je ešte pásik obsadenia a „X voľných z Y" (vyššia a širšia dlaždica).
        var drives = string.Equals(_viewOptionsFolder, Finder.Core.Navigation.VirtualPlaces.ThisPc, StringComparison.OrdinalIgnoreCase);
        var extra = drives ? 26 : 0;
        var tileWidth = Math.Max(drives ? 140 : 104, icon + 40);
        Resources["IconTileWidth"] = tileWidth;
        Resources["IconTileHeight"] = icon + 12 + (text - 1) * 3 + 6 + extra;
        Resources["IconCellWidth"] = tileWidth + 8;
        Resources["IconCellHeight"] = icon + 12 + (text - 1) * 3 + 14 + extra;
        foreach (var list in new Control[] { ColumnsScroll, DetailsList, IconsList, SearchList })
            list.FontSize = text;
        if (changedIcon && _view == ViewMode.Icons)
        {
            // Ikony v novej veľkosti (FileIcon načíta obrázok podľa svojej šírky pri vytvorení).
            DateGrouping.Reset(IconsList);
            UpdateAltView();
        }
    }

    private void ShowViewOptions(UIElement? placement = null)
    {
        var folder = SortFolder;
        var current = OptionsFor(folder);
        var menu = new ContextMenu { StaysOpen = true };
        if (placement is not null)
        {
            menu.PlacementTarget = placement;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        }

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

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var asDefault = new Button { Content = T("Použiť ako predvolené"), Style = (Style)FindResource("OutlineButton"), Margin = new Thickness(0, 0, 8, 0) };
        var close = new Button { Content = T("Hotovo"), Style = (Style)FindResource("AccentButton"), MinWidth = 70 };
        buttons.Children.Add(asDefault);
        buttons.Children.Add(close);
        panel.Children.Add(buttons);
        menu.Items.Add(panel);

        ViewOptions Read() => new() { IconSize = iconSlider.Value, TextSize = textSize.SelectedItem is int t ? t : 13 };
        void Save(string key)
        {
            App.Settings.ViewOptions[key] = Read();
            App.Settings.Save();
            ApplyViewOptions(Read());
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
            ApplyViewOptions(options);
            menu.IsOpen = false;
        };
        close.Click += (_, _) => menu.IsOpen = false;
        menu.IsOpen = true;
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
        var text = RenameDialog.Ask(this, _nav.CurrentPath ?? home, isDirectory: true, title: T("Prejsť na priečinok"),
            label: T("Cesta (~ = domovský priečinok):"), okText: T("Prejsť"), validateName: false);
        if (text is null) return;
        var path = Environment.ExpandEnvironmentVariables(GoToPath.Expand(text, home));
        Navigate(() => _nav.OpenAsync(path));
    }

    /// <summary>Tab v adresnom riadku: doplní názov priečinka (ako vo Finderi v okne Prejsť na priečinok).</summary>
    private async Task CompleteAddressAsync()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var typed = Environment.ExpandEnvironmentVariables(GoToPath.Expand(AddressBox.Text, home));
        var (parent, _) = GoToPath.Split(typed);
        if (parent.Length == 0) return;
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
