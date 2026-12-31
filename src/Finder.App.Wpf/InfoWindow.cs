using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Finder.Core.Models;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Okno Informácie (Ctrl+I, ako Cmd+I vo Finderi): ikona, názov, štítky, Všeobecné (druh, veľkosť aj priečinka,
/// umiestnenie, dátumy, zamknuté), Viac informácií (údaje zo Shellu), Názov a prípona, Otvoriť v aplikácii, Náhľad
/// a odkaz na pôvodné Vlastnosti Windowsu (zdieľanie, povolenia). Každá položka má vlastné okno.
/// </summary>
internal sealed class InfoWindow : Window
{
    private readonly FileSystemItem _item;
    private readonly Action<FileSystemItem, string> _rename;
    private readonly Action<FileSystemItem> _reveal;
    private readonly CancellationTokenSource _cts = new();
    private readonly StackPanel _general = new();
    private readonly StackPanel _more = new();
    private readonly Image _preview = new() { MaxHeight = 200, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };

    public InfoWindow(Window owner, FileSystemItem item, Action<FileSystemItem, string> rename, Action<FileSystemItem> reveal)
    {
        if (Loc.IsRightToLeft) FlowDirection = FlowDirection.RightToLeft;
        _item = item;
        _rename = rename;
        _reveal = reveal;
        Owner = owner;
        Title = F("Informácie: {0}", item.Name);
        Width = 320;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        ResizeMode = ResizeMode.CanMinimize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = owner.FontFamily;
        FontSize = 12.5;
        SetResourceReference(BackgroundProperty, "FinderContentBrush");
        SetResourceReference(ForegroundProperty, "FinderTextBrush");
        // Ako Quick Look: softvérové vykresľovanie, aby sa okno v Parallels nevykreslilo čierne.
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source)
                source.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control))
            {
                e.Handled = true;
                Close();
            }
        };
        Closed += (_, _) => _cts.Cancel();

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Build() };
        _ = LoadAsync();
    }

    private UIElement Build()
    {
        var root = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };

        // Hlavička: ikona, názov, veľkosť a dátum
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        FrameworkElement icon = _item.IsDirectory
            ? new System.Windows.Shapes.Path { Data = (Geometry)Application.Current.FindResource("FolderGeometry"), Width = 44, Height = 38, Stretch = Stretch.Uniform }
            : new FileIcon { Width = 48, Height = 48, DataContext = _item };
        if (icon is System.Windows.Shapes.Path folder) folder.SetResourceReference(Shape.FillProperty, "FinderFolderBrush");
        icon.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(icon, Dock.Left);
        header.Children.Add(icon);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = _item.Name, FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        titles.Children.Add(Secondary(_item.IsDirectory ? T("Priečinok") : MainWindow.FormatSize(_item.Size)));
        titles.Children.Add(Secondary(F("Zmenené: {0}", MainWindow.FormatDate(_item.Modified))));
        header.Children.Add(titles);
        root.Children.Add(header);

        root.Children.Add(TagRow());

        root.Children.Add(Section(T("Všeobecné"), _general, expanded: true));
        var type = _item.IsDirectory ? T("Priečinok") : ShellInfo.GetTypeName(_item.FullPath, false) ?? MainWindow.FallbackTypeName(_item.Name);
        Row(_general, T("Druh"), type);
        Row(_general, T("Veľkosť"), _item.IsDirectory ? T("Počíta sa…") : F("{0} ({1:N0} bajtov)", MainWindow.FormatSize(_item.Size), _item.Size), name: "size");
        var where = new TextBlock { Text = Path.GetDirectoryName(_item.FullPath) ?? _item.FullPath, TextWrapping = TextWrapping.Wrap, Cursor = Cursors.Hand, ToolTip = T("Zobraziť v priečinku") };
        where.SetResourceReference(TextBlock.ForegroundProperty, "FinderAccentBrush");
        where.MouseLeftButtonUp += (_, _) => _reveal(_item);
        Row(_general, T("Umiestnenie"), where);
        if (_item.Created is { } created) Row(_general, T("Vytvorené"), MainWindow.FormatDateTime(created));
        Row(_general, T("Zmenené"), MainWindow.FormatDateTime(_item.Modified));
        if (_item.Cloud != CloudState.None)
            Row(_general, "OneDrive", _item.Cloud switch
            {
                CloudState.OnlineOnly => T("Len online"),
                CloudState.AlwaysKeep => T("Vždy v tomto zariadení"),
                CloudState.Syncing => T("Synchronizuje sa"),
                _ => T("Dostupné v zariadení"),
            });
        if (!_item.IsDirectory && File.Exists(_item.FullPath))
        {
            var locked = new CheckBox
            {
                Content = T("Zamknuté (len na čítanie)"),
                IsChecked = (_item.Attributes & (int)FileAttributes.ReadOnly) != 0,
                Margin = new Thickness(0, 6, 0, 0),
            };
            locked.Click += async (_, _) =>
            {
                var on = locked.IsChecked == true;
                try
                {
                    await Task.Run(() =>
                    {
                        var attributes = File.GetAttributes(_item.FullPath);
                        File.SetAttributes(_item.FullPath, on ? attributes | FileAttributes.ReadOnly : attributes & ~FileAttributes.ReadOnly);
                    });
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    locked.IsChecked = !on;
                    MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            _general.Children.Add(locked);
        }

        root.Children.Add(Section(T("Viac informácií"), _more, expanded: true));
        _more.Children.Add(Secondary(T("Načítava sa…")));

        if (!_item.IsDirectory && File.Exists(_item.FullPath)) root.Children.Add(Section(T("Kontrolný súčet (SHA-256)"), Checksum(), expanded: false));

        // Názov a prípona
        var names = new StackPanel();
        var nameBox = new TextBox { Text = _item.Name, Padding = new Thickness(4, 3, 4, 3) };
        nameBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var name = nameBox.Text.Trim();
            if (name.Length > 0 && name != _item.Name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            {
                _rename(_item, name);
                Close();
            }
        };
        names.Children.Add(nameBox);
        names.Children.Add(Secondary(T("Enter premenuje položku.")));
        root.Children.Add(Section(T("Názov a prípona"), names, expanded: false));

        if (!_item.IsDirectory)
        {
            var openWith = new StackPanel();
            var app = ShellInfo.GetDefaultAppName(Path.GetExtension(_item.Name)) ?? T("Žiadna priradená aplikácia");
            openWith.Children.Add(new TextBlock { Text = app, Margin = new Thickness(0, 0, 0, 6) });
            var change = new Button { Content = T("Zmeniť…"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 2, 10, 2) };
            change.SetResourceReference(StyleProperty, "OutlineButton");
            change.Click += (_, _) => ShellOperations.ShowOpenWith(Owner is null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(Owner).Handle, _item.FullPath);
            openWith.Children.Add(change);
            root.Children.Add(Section(T("Otvoriť v aplikácii"), openWith, expanded: false));

            var preview = new Border { Padding = new Thickness(0, 4, 0, 0), Child = _preview };
            root.Children.Add(Section(T("Náhľad"), preview, expanded: true));
        }

        var sharing = new StackPanel();
        sharing.Children.Add(Secondary(T("Zdieľanie, povolenia, zabezpečenie a predchádzajúce verzie sú v pôvodných Vlastnostiach Windowsu.")));
        var properties = new Button { Content = T("Vlastnosti Windowsu…"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        properties.SetResourceReference(StyleProperty, "OutlineButton");
        properties.Click += (_, _) => ShellOperations.ShowProperties(new System.Windows.Interop.WindowInteropHelper(this).Handle, _item.FullPath);
        sharing.Children.Add(properties);
        root.Children.Add(Section(T("Zdieľanie a povolenia"), sharing, expanded: false));
        return root;
    }

    /// <summary>Test v CI: rozbalí kontrolný súčet a vypočíta ho.</summary>
    internal Func<Task>? ShowChecksumForTest { get; private set; }

    /// <summary>Počíta sa až po kliknutí: číta celý súbor (súbor len online by sa tým stiahol).</summary>
    private UIElement Checksum()
    {
        var panel = new StackPanel();
        var start = new Button { Content = T("Vypočítať"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 2, 10, 2) };
        start.SetResourceReference(StyleProperty, "OutlineButton");
        var value = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(4, 3, 4, 3), FlowDirection = FlowDirection.LeftToRight, Visibility = Visibility.Collapsed };
        var compare = new TextBox { Padding = new Thickness(4, 3, 4, 3), FontFamily = new FontFamily("Consolas"), FontSize = 12, FlowDirection = FlowDirection.LeftToRight };
        var verdict = new TextBlock { Margin = new Thickness(0, 4, 0, 0), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var check = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        check.Children.Add(Secondary(T("Porovnať so súčtom od výrobcu:")));
        check.Children.Add(compare);
        check.Children.Add(verdict);
        panel.Children.Add(start);
        panel.Children.Add(value);
        panel.Children.Add(check);
        compare.TextChanged += (_, _) =>
        {
            var same = Finder.Core.Storage.FileChecksum.Matches(value.Text, compare.Text);
            verdict.Text = string.IsNullOrWhiteSpace(compare.Text) ? "" : same ? T("Súčty sú rovnaké.") : T("Súčty sa líšia.");
            verdict.Foreground = same ? Brushes.SeaGreen : Brushes.IndianRed;
        };
        start.Click += async (_, _) => await ComputeAsync();
        ShowChecksumForTest = async () =>
        {
            for (FrameworkElement? element = panel; element is not null; element = element.Parent as FrameworkElement)
                if (element is Expander expander) expander.IsExpanded = true;
            await ComputeAsync();
            compare.Text = value.Text.ToUpperInvariant();
        };
        return panel;

        async Task ComputeAsync()
        {
            start.IsEnabled = false;
            var progress = new Progress<double>(p =>
            {
                if (!start.IsEnabled) start.Content = T("Počíta sa…") + " " + p.ToString("0 %", Loc.Culture);
            });
            try
            {
                value.Text = await Task.Run(() => Finder.Core.Storage.FileChecksum.Sha256Async(_item.FullPath, progress, _cts.Token));
                start.Visibility = Visibility.Collapsed;
                value.Visibility = check.Visibility = Visibility.Visible;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                start.IsEnabled = true;
                start.Content = T("Vypočítať");
                MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private async Task LoadAsync()
    {
        var token = _cts.Token;
        try
        {
            if (_item.IsDirectory)
            {
                var (bytes, files, folders) = await Task.Run(() => Measure(_item.FullPath, token), token);
                SetRow("size", F("{0} na disku, {1:N0} súborov, {2:N0} priečinkov", MainWindow.FormatSize(bytes), files, folders));
            }
            var properties = await DocumentDetails.GetAsync(_item, full: true, token);
            _more.Children.Clear();
            foreach (var (label, value) in properties) Row(_more, label, value);
            if (_more.Children.Count == 0) _more.Children.Add(Secondary(T("Žiadne ďalšie údaje.")));

            if (!_item.IsDirectory)
            {
                var result = await PreviewLoader.LoadAsync(_item, maxPixels: 520, maxTextChars: 0, token);
                if (result?.Image is { } image) _preview.Source = image;
                else if (_preview.Parent is Border { Parent: StackPanel section } && section.Parent is Expander expander) expander.Visibility = Visibility.Collapsed;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static (long Bytes, long Files, long Folders) Measure(string root, CancellationToken token)
    {
        long bytes = 0, files = 0, folders = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos("*", options))
            {
                token.ThrowIfCancellationRequested();
                if (entry is FileInfo file)
                {
                    files++;
                    bytes += file.Length;
                }
                else folders++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return (bytes, files, folders);
    }

    private FrameworkElement TagRow()
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        void Rebuild()
        {
            row.Children.Clear();
            foreach (var tag in App.Tags.Tags)
            {
                var has = App.Tags.Has(_item.FullPath, tag.Name);
                var dot = TagDots.Dot(tag, size: 16);
                dot.StrokeThickness = has ? 2 : 0;
                dot.SetResourceReference(Shape.StrokeProperty, "FinderTextBrush");
                var button = new Button { MinWidth = 24, Width = 24, Height = 24, Padding = new Thickness(0), Content = dot, ToolTip = has ? F("Odstrániť štítok {0}", T(tag.Name)) : F("Štítok {0}", T(tag.Name)) };
                button.SetResourceReference(StyleProperty, "FlatButton");
                var name = tag.Name;
                button.Click += (_, _) =>
                {
                    App.Tags.Toggle(_item.FullPath, name);
                    Rebuild();
                };
                row.Children.Add(button);
            }
        }
        Rebuild();
        return row;
    }

    private static Expander Section(string title, UIElement content, bool expanded)
    {
        var panel = new StackPanel { Margin = new Thickness(18, 4, 0, 8) };
        panel.Children.Add(content);
        var expander = new Expander
        {
            Header = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold },
            Content = panel,
            IsExpanded = expanded,
            Margin = new Thickness(0, 4, 0, 0),
        };
        expander.SetResourceReference(ForegroundProperty, "FinderTextBrush");
        return expander;
    }

    private static TextBlock Secondary(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
        block.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        return block;
    }

    private void Row(StackPanel host, string label, object value, string? name = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // Dlhé popisy (napr. „Znaky (s medzerami)", v nemčine…) sa zalomia, neorežú.
        var key = new TextBlock { Text = label + ":", TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
        key.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        grid.Children.Add(key);
        var element = value as UIElement ?? new TextBlock { Text = value.ToString(), TextWrapping = TextWrapping.Wrap };
        if (name is not null) _rows[name] = element as TextBlock;
        Grid.SetColumn(element, 1);
        grid.Children.Add(element);
        host.Children.Add(grid);
    }

    private readonly Dictionary<string, TextBlock?> _rows = new();

    private void SetRow(string name, string text)
    {
        if (_rows.TryGetValue(name, out var block) && block is not null) block.Text = text;
    }
}
