using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>Náhľadový panel: skutočný náhľad súboru (obrázok, text, miniatúra zo Shellu), názov, typ a údaje.</summary>
public partial class MainWindow
{
    private CancellationTokenSource? _previewCts;

    /// <summary>Súbor, ktorého náhľad panel práve ukazuje (null = priečinok, viac položiek alebo nič).</summary>
    private FileSystemItem? _previewItem;

    /// <summary>Obnovenie priečinka (sledovanie zmien, OneDrive, zámok ~$ od Wordu) nesmie náhľad spustiť odznova, inak sa pomalý náhľad Office nikdy nedokreslí.</summary>
    private static bool SameFile(FileSystemItem? a, FileSystemItem? b) => FileSystemItem.SameFile(a, b);

    private void UpdatePreview()
    {
        if (PreviewPane.Visibility != Visibility.Visible)
        {
            // Dva panely: náhľad je skrytý, nič nenačítavať (medzerník = Quick Look funguje ďalej).
            _previewItem = null;
            _previewCts?.Cancel();
            ClearPreviewHandler();
            PreviewContent.Visibility = Visibility.Collapsed;
            return;
        }
        var single = SelectedItems.Count < 2 ? CurrentItem : null;
        if (SameFile(_previewItem, single) && PreviewContent.Visibility == Visibility.Visible) return;
        _previewItem = null;
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        ClearPreviewHandler();
        PreviewActionsButton.Visibility = OffersQuickActions(SelectedItems) ? Visibility.Visible : Visibility.Collapsed;
        if (ShowMultiPreview()) return;
        var item = CurrentItem;
        if (item is null)
        {
            PreviewContent.Visibility = Visibility.Collapsed;
            return;
        }

        PreviewContent.Visibility = Visibility.Visible;
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        PreviewText.Visibility = Visibility.Collapsed;
        PreviewFolderIcon.Visibility = item.IsDirectory && !item.IsDevice ? Visibility.Visible : Visibility.Collapsed;
        PreviewDeviceIcon.Visibility = item.IsDevice ? Visibility.Visible : Visibility.Collapsed;
        if (item.IsDevice) PreviewDeviceIcon.Item = item;
        else if (item.IsDirectory) PreviewFolderIcon.Item = item;
        PreviewFileIcon.Visibility = Visibility.Collapsed;
        PreviewCloudHint.Visibility = Visibility.Collapsed;

        PreviewName.Text = item.Name;
        PreviewRows.Children.Clear();

        if (item.Device is { } kind)
        {
            PreviewKind.Text = DeviceName(kind);
            AddPreviewRow(kind == Finder.Core.Navigation.NetworkDevice.Linux ? T("Umiestnenie") : T("Sieťová cesta"), item.FullPath);
            OpenButton.Content = T("Otvoriť");
            return;
        }
        if (item.IsDirectory)
        {
            var column = _nav.Columns.FirstOrDefault(c => SamePath(c.Path, item.FullPath));
            // Disk: „Pevný disk · 6 položiek" namiesto „Priečinok".
            var folderKind = item.Drive is not null ? (string)Formats.Kind.Convert(item, typeof(string), null, Sk) : T("Priečinok");
            PreviewKind.Text = column is null ? folderKind : folderKind + " · " + ItemCount(column.Items.Count);
        }
        else
        {
            var type = ShellInfo.GetTypeName(item.FullPath, isDirectory: false) ?? FallbackTypeName(item.Name);
            PreviewKind.Text = F("{0} · {1}", type, FormatSize(item.Size));
        }
        if (Finder.Core.Remote.RemotePath.IsRemote(item.FullPath)) AddPreviewRow(T("Umiestnenie"), Ltr(Finder.Core.Remote.RemotePath.Display(item.FullPath)));

        if (item.Created is { } created) AddPreviewRow(T("Vytvorené"), FormatDateTime(created));
        if (item.Modified.Year >= 1980) AddPreviewRow(T("Zmenené"), FormatDateTime(item.Modified));
        if (CloudText(item.Cloud) is { } cloud) AddPreviewRow("OneDrive", cloud.Text, cloud.Glyph, cloud.BrushKey);
        // Sieťová jednotka (Tento počítač): celá cesta k serveru, v názve je len „nav_objednavky (T:)".
        if (item.Space is { } space)
        {
            AddPreviewRow(T("Kapacita"), FormatSize(space.Total, decimals: false));
            AddPreviewRow(T("Voľné"), FormatSize(space.Free, decimals: false));
        }
        if (item.Drive == Finder.Core.Navigation.DriveGroup.Network && VirtualFolderProvider.NetworkPaths.TryGetValue(item.FullPath, out var unc))
            AddPreviewRow(T("Sieťová cesta"), unc);

        OpenButton.Content = T("Otvoriť");
        if (!item.IsDirectory) _previewItem = item;
        // Na serveri: kvôli náhľadu sa nič nesťahuje, len ikona a údaje.
        var remote = Finder.Core.Remote.RemotePath.IsRemote(item.FullPath);
        PreviewCloudHint.Text = remote ? T("Súbor je na serveri. Náhľad sa nesťahuje, súbor sa stiahne pri otvorení.")
            : T("Iba online v OneDrive. Náhľad sa zobrazí po stiahnutí (Otvoriť).");
        if (remote)
        {
            if (item.IsDirectory) return;
            PreviewFileIcon.Visibility = PreviewCloudHint.Visibility = Visibility.Visible;
            return;
        }
        if (!item.IsDirectory) _ = LoadPreviewAsync(item, token);
        if (!item.IsDirectory && item.Cloud != CloudState.OnlineOnly && Path.IsPathRooted(item.FullPath)
            && !item.FullPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            _ = LoadPropertiesAsync(item, token);
    }

    /// <summary>Viac údajov ako vo Finderi: dokument Office (autor, naposledy uložené, strany…), fotka, video, zvuk.</summary>
    private async Task LoadPropertiesAsync(FileSystemItem item, CancellationToken token)
    {
        IReadOnlyList<(string Label, string Value)> properties;
        try
        {
            properties = await DocumentDetails.GetAsync(item, full: false, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (token.IsCancellationRequested) return;
        foreach (var row in properties)
        {
            // Rozmery fotky pridáva aj načítanie obrázka: neopakovať.
            if (row.Label == T("Rozmery") && HasPreviewRow(T("Rozmery"))) continue;
            AddPreviewRow(row.Label, row.Value);
        }
    }

    private bool HasPreviewRow(string label) =>
        PreviewRows.Children.OfType<Border>().Any(b => b.Child is DockPanel { Children.Count: > 0 } d && d.Children[0] is TextBlock { Text: var t } && t == label);

    private async Task LoadPreviewAsync(FileSystemItem item, CancellationToken token)
    {
        var result = await PreviewLoader.LoadAsync(item, maxPixels: 480, maxTextChars: 1500, token);
        if (token.IsCancellationRequested) return;

        if (result?.Image is { } image)
        {
            PreviewImage.Source = image;
            PreviewImage.Visibility = Visibility.Visible;
            if (result.IsPhoto && !HasPreviewRow(T("Rozmery")))
                AddPreviewRow(T("Rozmery"), F("{0} × {1}", result.PixelWidth, result.PixelHeight), insertAt: item.Created is null ? 1 : 2);
        }
        else if (result?.Text is { } text)
        {
            PreviewText.Text = text;
            PreviewText.Visibility = Visibility.Visible;
        }
        else
        {
            PreviewFileIcon.Visibility = Visibility.Visible;
        }
        // „Iba online": náhľad sa nesťahuje, povedať prečo je len ikona.
        PreviewCloudHint.Visibility = item.Cloud == CloudState.OnlineOnly && result?.Text is null && result?.IsPhoto != true
            ? Visibility.Visible : Visibility.Collapsed;

        // Word, Excel, PowerPoint: miniatúra Shellu býva len ikona alebo prázdny list, skutočný obsah ukáže preview handler.
        if (UsePanelHandler(item)) await ShowPanelHandlerAsync(item, token);
    }

    /// <summary>Dokumenty Office, ktoré panel ukáže cez preview handler Windows (nie súbory „iba online", tie by sa sťahovali).</summary>
    public static readonly HashSet<string> OfficeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".docm", ".dot", ".dotx", ".dotm", ".rtf", ".odt",
        ".xls", ".xlsx", ".xlsm", ".xlsb", ".xlt", ".xltx", ".ods",
        ".ppt", ".pptx", ".pptm", ".pps", ".ppsx", ".pot", ".potx", ".odp",
        ".vsd", ".vsdx",
    };

    private bool UsePanelHandler(FileSystemItem item) =>
        _quickLook is null   // Quick Look ukazuje ten istý súbor: druhý náhľad Office naraz by ostal prázdny
        && !item.IsDirectory && item.Cloud != CloudState.OnlineOnly && Path.IsPathRooted(item.FullPath)
        && OfficeExtensions.Contains(Path.GetExtension(item.Name))
        && App.Options.ScreenshotPath is null;   // v CI nie je Office; handler kreslí do cudzieho okna (screenshot by ho nezachytil)

    private bool _panelHandlerShown;

    private async Task ShowPanelHandlerAsync(FileSystemItem item, CancellationToken token)
    {
        // Pri prechádzaní šípkami nespúšťať Office pre každú položku: až keď výber chvíľu stojí.
        try { await Task.Delay(300, token); } catch (OperationCanceledException) { return; }
        if (token.IsCancellationRequested) return;
        PreviewHandler.Visibility = Visibility.Visible;
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);   // okno handlera už má rozmer
        if (token.IsCancellationRequested) return;
        if (await PreviewHandler.ShowAsync(item.FullPath, token) && !token.IsCancellationRequested)
        {
            _panelHandlerShown = true;
            UpdatePanelHandlerVisibility();
            return;
        }
        if (!token.IsCancellationRequested) PreviewHandler.Visibility = Visibility.Collapsed;
    }

    private void ClearPreviewHandler()
    {
        _panelHandlerShown = false;
        PreviewHandler.Clear();
        PreviewHandler.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Natívne okno handlera sa neorezáva podľa WPF (airspace): pri posunutí panela by prekrylo susedné prvky,
    /// preto sa ukazuje len vtedy, keď je panel celkom hore.
    /// </summary>
    private void UpdatePanelHandlerVisibility() =>
        PreviewHandler.Visibility = _panelHandlerShown && PreviewScroll.VerticalOffset < 1 ? Visibility.Visible : Visibility.Collapsed;

    private void OnPreviewScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_panelHandlerShown) UpdatePanelHandlerVisibility();
    }

    private void AddPreviewRow(string label, string value, string? glyph = null, string? glyphBrushKey = null, int insertAt = -1)
    {
        var row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 7, 0, 7) };
        row.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        if (PreviewRows.Children.Count == 0 || insertAt == 0) row.BorderThickness = new Thickness(0, 1, 0, 1);

        var grid = new DockPanel();
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        DockPanel.SetDock(name, Dock.Left);
        grid.Children.Add(name);

        // DockPanel (nie vodorovný StackPanel): dlhá hodnota (napr. sieťová cesta) sa zalomí a neprekryje popis.
        var valuePanel = new DockPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 0, 0) };
        if (glyph is not null)
        {
            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily(GlyphFont),
                FontSize = 13,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (glyphBrushKey is not null) icon.SetResourceReference(TextBlock.ForegroundProperty, glyphBrushKey);
            DockPanel.SetDock(icon, Dock.Left);
            valuePanel.Children.Add(icon);
        }
        valuePanel.Children.Add(new TextBlock
        {
            Text = value, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right,
            ToolTip = value.Length > 30 ? value : null,
        });
        grid.Children.Add(valuePanel);
        row.Child = grid;

        if (insertAt >= 0 && insertAt <= PreviewRows.Children.Count) PreviewRows.Children.Insert(insertAt, row);
        else PreviewRows.Children.Add(row);
    }

    private static (string Text, string Glyph, string BrushKey)? CloudText(CloudState state) => state switch
    {
        CloudState.OnlineOnly => (T("Iba online"), "", "FinderCloudBlueBrush"),
        CloudState.AvailableLocally => (T("Dostupné v zariadení"), "", "FinderCloudGreenBrush"),
        CloudState.AlwaysKeep => (T("Vždy v tomto zariadení"), "", "FinderCloudGreenBrush"),
        CloudState.Syncing => (T("Synchronizuje sa"), "", "FinderCloudBlueBrush"),
        _ => null,
    };

    internal static string FormatDate(DateTimeOffset value)
    {
        if (value.Year < 1980) return "–";   // neznámy dátum (počítač v sieti, disk)
        var local = value.ToLocalTime().DateTime;
        if (local.Date == DateTime.Today) return F("Dnes {0:H:mm}", local);
        if (local.Date == DateTime.Today.AddDays(-1)) return F("Včera {0:H:mm}", local);
        return local.ToString(T("d. MMMM yyyy"), Sk);   // formát dátumu je súčasť prekladu
    }

    /// <summary>Dátum aj s časom (náhľad, Informácie): „24. novembra 2026 o 14:32", dnes a včera ako pri <see cref="FormatDate"/>.</summary>
    internal static string FormatDateTime(DateTimeOffset value)
    {
        if (value.Year < 1980) return "–";
        var local = value.ToLocalTime().DateTime;
        if (local.Date == DateTime.Today || local.Date == DateTime.Today.AddDays(-1)) return FormatDate(value);
        return local.ToString(T("d. MMMM yyyy 'o' H:mm"), Sk);
    }

    internal static string DeviceName(Finder.Core.Navigation.NetworkDevice device) => device switch
    {
        Finder.Core.Navigation.NetworkDevice.Mac => T("Mac"),
        Finder.Core.Navigation.NetworkDevice.Server => T("Server / NAS"),
        Finder.Core.Navigation.NetworkDevice.Printer => T("Tlačiareň"),
        Finder.Core.Navigation.NetworkDevice.Media => T("Multimediálne zariadenie"),
        Finder.Core.Navigation.NetworkDevice.Phone => T("Telefón alebo tablet"),
        Finder.Core.Navigation.NetworkDevice.Linux => T("Distribúcia Linuxu (WSL)"),
        _ => T("Počítač"),
    };

    internal static string FallbackTypeName(string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        return ext.Length > 0 ? F("Súbor {0}", ext) : T("Súbor");
    }
}
