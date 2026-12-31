using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Finder.Core.Search;

namespace FinderApp;

/// <param name="Title">Čo sa urobí, v jazyku programu.</param>
/// <param name="Gesture">Klávesová skratka, ak existuje.</param>
internal sealed record PaletteCommand(string Title, string? Gesture, Action Run);

/// <summary>Paleta príkazov (Ctrl+Shift+P): píše sa časť názvu funkcie, Enter ju spustí. Zatvorí sa aj klikom mimo.</summary>
internal sealed class CommandPalette : ToolWindow
{
    private readonly IReadOnlyList<PaletteCommand> _commands;
    private readonly TextBlock _hint = new() { Text = T("Napíšte časť názvu príkazu"), FontSize = 16, Margin = new Thickness(11, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly TextBox _box = new() { FontSize = 16, Padding = new Thickness(8, 7, 8, 7), BorderThickness = new Thickness(0) };
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _empty = new() { Text = T("Nič sa nenašlo."), Margin = new Thickness(16), Visibility = Visibility.Collapsed };
    private bool _closing;

    public CommandPalette(Window owner, IReadOnlyList<PaletteCommand> commands)
    {
        _commands = commands;
        Owner = owner;
        Title = T("Príkazy");
        Width = 520;
        Height = 420;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = owner.FontFamily;
        FontSize = 13;
        SetResourceReference(BackgroundProperty, "FinderContentBrush");
        SetResourceReference(ForegroundProperty, "FinderTextBrush");

        foreach (var control in new Control[] { _box, _list })
        {
            control.SetResourceReference(BackgroundProperty, "FinderContentBrush");
            control.SetResourceReference(ForegroundProperty, "FinderTextBrush");
        }
        _box.SetResourceReference(TextBox.CaretBrushProperty, "FinderTextBrush");
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        System.Windows.Automation.AutomationProperties.SetName(_box, T("Príkazy"));
        _list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        var rowStyle = new Style(typeof(ListBoxItem), (Style)owner.FindResource("ToolRow"));
        rowStyle.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(PaletteCommand.Title))));
        _list.ItemContainerStyle = rowStyle;
        _list.ItemTemplate = Row();

        _hint.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        var input = new Grid();
        input.Children.Add(_box);
        input.Children.Add(_hint);
        var search = new Border { Child = input, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6) };
        search.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        DockPanel.SetDock(search, Dock.Top);
        var body = new Grid();
        body.Children.Add(_list);
        body.Children.Add(_empty);
        var panel = new DockPanel();
        panel.Children.Add(search);
        panel.Children.Add(body);
        var frame = new Border { Child = panel, BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        Content = frame;

        _box.TextChanged += (_, _) => Update();
        _box.PreviewKeyDown += OnKey;
        _list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(_list, source) is ListBoxItem { DataContext: PaletteCommand command }) Execute(command);
        };
        Loaded += (_, _) => _box.Focus();
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) =>
        {
            if (!_closing && App.Options.ScreenshotPath is null) Close();
        };
        Update();
    }

    private static DataTemplate Row()
    {
        var gesture = new FrameworkElementFactory(typeof(TextBlock));
        gesture.SetValue(DockPanel.DockProperty, Dock.Right);
        gesture.SetValue(FontSizeProperty, 12.0);
        gesture.SetValue(MarginProperty, new Thickness(12, 0, 0, 0));
        gesture.SetBinding(TextBlock.TextProperty, new Binding(nameof(PaletteCommand.Gesture)));
        gesture.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        var title = new FrameworkElementFactory(typeof(TextBlock));
        title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        title.SetBinding(TextBlock.TextProperty, new Binding(nameof(PaletteCommand.Title)));
        var row = new FrameworkElementFactory(typeof(DockPanel));
        row.AppendChild(gesture);
        row.AppendChild(title);
        return new DataTemplate { VisualTree = row };
    }

    internal void Search(string text) => _box.Text = text;

    private void Update()
    {
        _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var found = CommandSearch.Rank(_commands, c => c.Title, _box.Text);
        _list.ItemsSource = found;
        _list.SelectedIndex = found.Count > 0 ? 0 : -1;
        if (found.Count > 0) _list.ScrollIntoView(found[0]);
        _empty.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var step = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 10, Key.PageUp => -10, _ => 0 };
        if (step != 0 && _list.Items.Count > 0)
        {
            e.Handled = true;
            _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + step, 0, _list.Items.Count - 1);
            _list.ScrollIntoView(_list.SelectedItem);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (_list.SelectedItem is PaletteCommand command) Execute(command);
        }
    }

    private void Execute(PaletteCommand command)
    {
        var owner = Owner;
        Close();
        owner.Activate();
        // Až keď má hlavné okno znova fokus: príkazy pracujú s výberom a niektoré otvárajú ponuku.
        owner.Dispatcher.BeginInvoke(command.Run, System.Windows.Threading.DispatcherPriority.Input);
    }
}
