using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Shell;

namespace FinderApp;

public partial class MainWindow : Window
{
    private const string AppTitle = "Finder pre Windows";
    private const string GlyphFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

    private readonly ColumnNavigator _nav = new(new FileSystemProvider());
    private readonly ObservableCollection<ColumnVM> _vms = new();

    public MainWindow()
    {
        InitializeComponent();
        ColumnsHost.ItemsSource = _vms;
        _nav.Changed += (_, _) => OnNavigatorChanged();

        SourceInitialized += (_, _) => ApplyTitleBarTheme();
        Activated += (_, _) => BuildSidebar();   // disky sa načítajú znova pri každom aktivovaní okna
        Loaded += async (_, _) =>
        {
            BuildSidebar();
            var options = App.Options;
            await RunAsync(() => _nav.OpenAsync(
                options.StartPath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

            if (options.SelectName is { } name && _nav.Columns.Count > 0)
            {
                var last = _nav.Columns.Count - 1;
                var item = _nav.Columns[last].Items.FirstOrDefault(
                    i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (item is not null) await RunAsync(() => _nav.SelectAsync(last, item));
            }

            if (options.ScreenshotPath is { } screenshot) await SaveScreenshotAsync(screenshot);
        };
    }

    // ---------------------------------------------------------------- navigácia

    private static async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(ex.Message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnNavigatorChanged()
    {
        SyncColumns();

        BackButton.IsEnabled = _nav.CanGoBack;
        ForwardButton.IsEnabled = _nav.CanGoForward;
        UpButton.IsEnabled = _nav.CanGoUp;

        var path = _nav.CurrentPath;
        AddressBox.Text = path ?? "";
        FolderNameText.Text = path is null ? "" : PathSegments.Split(path)[^1].Name;
        Title = path is null ? AppTitle : $"{FolderNameText.Text} – {AppTitle}";

        BuildPathBar();
        UpdatePreview();
        UpdateSidebarSelection();

        StatusText.Text = _nav.Columns.Count == 0 ? "" : $"{_nav.Columns[^1].Items.Count} položiek";
        Dispatcher.BeginInvoke((Action)(() => ColumnsScroll.ScrollToRightEnd()), DispatcherPriority.Loaded);
    }

    /// <summary>Zosúladí zoznam stĺpcov v UI s modelom. Nezmenené stĺpce ostanú (zachová sa fokus a posun).</summary>
    private void SyncColumns()
    {
        var columns = _nav.Columns;
        var same = 0;
        while (same < _vms.Count && same < columns.Count && ReferenceEquals(_vms[same].Column, columns[same])) same++;
        while (_vms.Count > same) _vms.RemoveAt(_vms.Count - 1);
        for (var i = same; i < columns.Count; i++) _vms.Add(new ColumnVM(columns[i], i));
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => _ = RunAsync(() => _nav.GoBackAsync());
    private void OnForwardClick(object sender, RoutedEventArgs e) => _ = RunAsync(() => _nav.GoForwardAsync());
    private void OnUpClick(object sender, RoutedEventArgs e) => _ = RunAsync(() => _nav.GoUpAsync());

    private void OnHiddenToggleClick(object sender, RoutedEventArgs e)
    {
        _nav.IncludeHidden = HiddenToggle.IsChecked == true;
        if (_nav.CurrentPath is { } path) _ = RunAsync(() => _nav.OpenAsync(path));
    }

    private void OnAddressToggleClick(object sender, RoutedEventArgs e)
    {
        var on = AddressToggle.IsChecked == true;
        AddressHost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        FolderNameText.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnAddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            AddressBox.Text = _nav.CurrentPath ?? "";
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            var text = AddressBox.Text.Trim().Trim('"');
            e.Handled = true;
            _ = RunAsync(() => _nav.OpenAsync(text));
        }
    }

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        App.SetTheme(!App.IsDark);
        ApplyTitleBarTheme();
    }

    // ---------------------------------------------------------------- stĺpce

    private void OnColumnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox { Tag: ColumnVM vm } list) return;
        if (list.SelectedItem is not FileSystemItem item) return;
        if (vm.Index >= _nav.Columns.Count || !ReferenceEquals(_nav.Columns[vm.Index], vm.Column)) return;
        if (Equals(vm.Column.Selected, item)) return;   // výber vyvolaný modelom, nie používateľom

        _ = RunAsync(() => _nav.SelectAsync(vm.Index, item));
    }

    private void OnColumnKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ListBox { Tag: ColumnVM vm } list) return;

        switch (e.Key)
        {
            case Key.Right:
                if (list.SelectedItem is FileSystemItem { IsDirectory: true } && vm.Index + 1 < _vms.Count)
                {
                    FocusColumn(vm.Index + 1, selectFirst: true);
                    e.Handled = true;
                }
                break;
            case Key.Left:
                if (vm.Index > 0)
                {
                    FocusColumn(vm.Index - 1, selectFirst: false);
                    e.Handled = true;
                }
                break;
            case Key.Enter:
                if (list.SelectedItem is FileSystemItem { IsDirectory: false } file)
                {
                    OpenFile(file);
                    e.Handled = true;
                }
                break;
        }
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list || e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(list, source) is ListBoxItem { DataContext: FileSystemItem { IsDirectory: false } file })
            OpenFile(file);
    }

    private void FocusColumn(int index, bool selectFirst)
    {
        if (index < 0 || index >= _vms.Count) return;
        Dispatcher.BeginInvoke((Action)(() =>
        {
            if (ColumnsHost.ItemContainerGenerator.ContainerFromIndex(index) is not DependencyObject container) return;
            var list = FindChild<ListBox>(container);
            if (list is null) return;

            if (selectFirst && list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
            if (list.SelectedItem is not null &&
                list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) is ListBoxItem row)
                row.Focus();
            else
                list.Focus();
        }), DispatcherPriority.Loaded);
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static void OpenFile(FileSystemItem file)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file.FullPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (_nav.PreviewItem is { IsDirectory: false } file) OpenFile(file);
        else if (_nav.PreviewItem is { IsDirectory: true } dir) _ = RunAsync(() => _nav.OpenAsync(dir.FullPath));
    }

    // ---------------------------------------------------------------- náhľadový panel

    private void UpdatePreview()
    {
        var item = _nav.PreviewItem;
        if (item is null)
        {
            PreviewContent.Visibility = Visibility.Collapsed;
            return;
        }

        PreviewContent.Visibility = Visibility.Visible;
        PreviewGlyph.Text = item.IsDirectory ? "\uE8B7" : "\uE7C3";
        PreviewName.Text = item.Name;
        PreviewKind.Text = item.IsDirectory
            ? "Priečinok"
            : (Path.GetExtension(item.Name).TrimStart('.').ToUpperInvariant() is { Length: > 0 } ext ? $"Súbor {ext}" : "Súbor");
        PreviewSize.Text = item.IsDirectory ? "–" : FormatSize(item.Size);
        PreviewModified.Text = item.Modified.ToLocalTime().ToString("d. M. yyyy H:mm");
        PreviewPath.Text = item.FullPath;

        var cloud = item.Cloud switch
        {
            CloudState.OnlineOnly => "Iba online",
            CloudState.AvailableLocally => "Dostupné v zariadení",
            CloudState.AlwaysKeep => "Vždy v zariadení",
            CloudState.Syncing => "Synchronizuje sa",
            _ => "",
        };
        PreviewCloud.Text = cloud;
        PreviewCloudRow.Visibility = cloud.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        OpenButton.Content = item.IsDirectory ? "Otvoriť priečinok" : "Otvoriť";
    }

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "kB", "MB", "GB", "TB" };
        double value = bytes;
        var i = 0;
        while (value >= 1024 && i < units.Length - 1)
        {
            value /= 1024;
            i++;
        }
        return i == 0 ? $"{bytes} B" : $"{value:0.#} {units[i]}";
    }

    // ---------------------------------------------------------------- dolná cestná lišta

    private void BuildPathBar()
    {
        PathBar.Children.Clear();
        if (_nav.CurrentPath is not { } path) return;

        var segments = PathSegments.Split(path);
        var previewFile = _nav.PreviewItem is { IsDirectory: false } f ? f : null;

        for (var i = 0; i < segments.Count; i++)
        {
            if (i > 0) PathBar.Children.Add(Separator());
            var isLast = i == segments.Count - 1 && previewFile is null;
            var button = new Button
            {
                Tag = segments[i].FullPath,
                Style = (Style)FindResource("PathButton"),
                Content = new TextBlock
                {
                    Text = segments[i].Name,
                    FontWeight = isLast ? FontWeights.SemiBold : FontWeights.Normal,
                },
            };
            button.Click += OnPathSegmentClick;
            PathBar.Children.Add(button);
        }

        if (previewFile is not null)
        {
            PathBar.Children.Add(Separator());
            PathBar.Children.Add(new TextBlock
            {
                Text = previewFile.Name,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
    }

    private TextBlock Separator()
    {
        var sep = new TextBlock { Text = "›", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        sep.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        return sep;
    }

    private void OnPathSegmentClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path }) _ = RunAsync(() => _nav.OpenAsync(path));
    }

    // ---------------------------------------------------------------- ľavý panel

    private void BuildSidebar()
    {
        SidebarPanel.Children.Clear();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        AddHeader("Obľúbené");
        AddEntry("\uE7F4", "Plocha", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddEntry("\uE8A5", "Dokumenty", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddEntry("\uE896", "Stiahnuté", Path.Combine(home, "Downloads"));

        var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
        if (!string.IsNullOrEmpty(oneDrive))
        {
            AddHeader("Cloud");
            AddEntry("\uE753", "OneDrive", oneDrive);
        }

        AddHeader("Miesta");
        AddEntry("\uE80F", Environment.UserName, home);
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                var letter = drive.Name.TrimEnd('\\');
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Disk" : drive.VolumeLabel;
                AddEntry("\uEDA2", $"{label} ({letter})", drive.RootDirectory.FullName, indent: true);
            }
            catch (IOException)
            {
            }
        }

        UpdateSidebarSelection();
    }

    private void AddHeader(string text)
    {
        var header = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(12, 14, 12, 4),
        };
        header.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        SidebarPanel.Children.Add(header);
    }

    private void AddEntry(string glyph, string title, string path, bool indent = false)
    {
        if (!Directory.Exists(path)) return;

        var icon = new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily(GlyphFont),
            Width = 16,
            Margin = new Thickness(indent ? 18 : 0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "FinderAccentBrush");

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });

        var button = new Button
        {
            Tag = path,
            Content = content,
            Style = (Style)FindResource("SidebarButton"),
        };
        button.Click += (_, _) => _ = RunAsync(() => _nav.OpenAsync(path));
        SidebarPanel.Children.Add(button);
    }

    private void UpdateSidebarSelection()
    {
        var current = (_nav.CurrentPath ?? "").TrimEnd('\\');
        Button? best = null;
        var bestLength = -1;

        foreach (var button in SidebarPanel.Children.OfType<Button>())
        {
            button.ClearValue(Control.BackgroundProperty);
            if (button.Tag is not string path) continue;
            var normalized = path.TrimEnd('\\');
            var matches = current.Equals(normalized, StringComparison.OrdinalIgnoreCase)
                          || current.StartsWith(normalized + "\\", StringComparison.OrdinalIgnoreCase);
            if (matches && normalized.Length > bestLength)
            {
                best = button;
                bestLength = normalized.Length;
            }
        }

        best?.SetResourceReference(Control.BackgroundProperty, "FinderSelectionInactiveBrush");
    }

    // ---------------------------------------------------------------- screenshot (CI)

    /// <summary>Uloží obsah okna do PNG a ukončí aplikáciu. Slúži na automatické porovnanie s dizajnom.</summary>
    private async Task SaveScreenshotAsync(string path)
    {
        try
        {
            await Task.Delay(2500);   // počkať na rozloženie a načítanie obsahu
            UpdateLayout();
            if (Content is not FrameworkElement root) return;

            var width = Math.Max(1, (int)Math.Ceiling(root.ActualWidth));
            var height = Math.Max(1, (int)Math.Ceiling(root.ActualHeight));
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await using var stream = File.Create(full);
            encoder.Save(stream);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    // ---------------------------------------------------------------- tmavý titulný riadok okna

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void ApplyTitleBarTheme()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = App.IsDark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }
}
