using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Filter v priečinku (Ctrl+Shift+F, tlačidlo Filter v druhom riadku lišty): úzky riadok nad obsahom, v ktorom sa píše časť názvu.
/// Na rozdiel od hľadania neprechádza podpriečinky a zobrazenie ostáva rovnaké. Enter alebo šípka dole prejde do zoznamu,
/// Esc filter zruší. Každý panel má vlastný; logika je v <see cref="NameFilter"/> a <see cref="ColumnNavigator.SetFilter"/>.
/// </summary>
public partial class MainWindow
{
    private sealed class FilterBar
    {
        public Border Root { get; } = new() { Height = 36, BorderThickness = new Thickness(0, 0, 0, 1), Visibility = Visibility.Collapsed };
        public TextBox Box { get; } = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center };
        public TextBlock Hint { get; } = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0), IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
        public TextBlock Count { get; } = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(8, 0, 4, 0) };
        public Button Close { get; } = new() { Width = 28, Height = 26, MinWidth = 0, Padding = new Thickness(0), Focusable = false };
    }

    /// <summary>Text poľa sa práve nastavuje z modelu.</summary>
    private bool _syncingFilter;

    private void InitFilterBar(FilterBar bar)
    {
        bar.Root.SetResourceReference(Border.BackgroundProperty, "FinderToolbarBrush");
        bar.Root.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        bar.Box.SetResourceReference(ForegroundProperty, "FinderTextBrush");
        bar.Box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "FinderTextBrush");
        bar.Hint.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        bar.Count.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        AutomationProperties.SetName(bar.Box, T("Filter"));

        var icon = new Path { Width = 16, Height = 16, Data = Geometry.Parse("M2,3 H14 L9.5,8.5 V13 L6.5,11.5 V8.5 Z"), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(Shape.StrokeProperty, "FinderAccentBrush");
        var cross = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Text = "\uE711", FontSize = 10 };
        cross.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        bar.Close.Style = (Style)FindResource("FlatButton");
        bar.Close.Content = cross;
        bar.Close.ToolTip = T("Zrušiť filter (Esc)");
        AutomationProperties.SetName(bar.Close, T("Zrušiť filter (Esc)"));

        var input = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        input.Children.Add(bar.Hint);
        input.Children.Add(bar.Box);
        var row = new DockPanel { Margin = new Thickness(12, 0, 6, 0) };
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(bar.Close, Dock.Right);
        DockPanel.SetDock(bar.Count, Dock.Right);
        row.Children.Add(icon);
        row.Children.Add(bar.Close);
        row.Children.Add(bar.Count);
        row.Children.Add(input);
        bar.Root.Child = row;

        bar.Box.TextChanged += (_, _) =>
        {
            if (!_syncingFilter && _nav.FilterPath is { } path) _nav.SetFilter(path, bar.Box.Text);
        };
        bar.Box.PreviewKeyDown += OnFilterKeyDown;
        bar.Close.Click += (_, _) => CloseFilter();
    }

    private void ToggleFilter()
    {
        if (_nav.FilterPath is null) ShowFilter("");
        else CloseFilter();
    }

    /// <summary>Filter v priečinku, ktorý je práve otvorený (v Zozname, Ikonách a Galérii v zobrazenom).</summary>
    private void ShowFilter(string text)
    {
        if (_searchActive) EndSearch(restoreFocus: false);
        var path = _view == ViewMode.Columns ? _nav.CurrentPath : _nav.Columns.ElementAtOrDefault(_viewColumn)?.Path;
        if (path is null) return;
        _nav.SetFilter(path, text);
        var box = ActivePane.Filter.Box;
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
        }, DispatcherPriority.Loaded);
    }

    private void CloseFilter()
    {
        _nav.SetFilter(null);
        FocusContent();
    }

    private void FocusContent()
    {
        if (_view == ViewMode.Columns) FocusColumn(_activeIndex);
        else Dispatcher.BeginInvoke(FocusAltView, DispatcherPriority.Loaded);
    }

    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                CloseFilter();
                break;
            case Key.Enter or Key.Down:
                e.Handled = true;
                _ = EnterFilteredAsync();
                break;
        }
    }

    /// <summary>Z poľa do zoznamu: vyberie prvú zodpovedajúcu položku, ak ešte nie je vybraná žiadna.</summary>
    private async Task EnterFilteredAsync()
    {
        if (_nav.FilteredColumn is not { Items.Count: > 0 } column) return;
        var index = _nav.Columns.ToList().IndexOf(column);
        SetActiveColumn(index);
        if (column.Selected is null) await RunAsync(() => _nav.SelectAsync(index, column.Items[0]));
        FocusContent();
    }

    /// <summary>Riadok filtra panela podľa jeho modelu.</summary>
    private void UpdateFilterBar(PaneState pane)
    {
        var bar = ViewOf(pane).Filter;
        var column = pane.Nav.FilteredColumn;
        bar.Root.Visibility = column is not null && !_searchActive ? Visibility.Visible : Visibility.Collapsed;
        if (column is null) return;

        if (bar.Box.Text != pane.Nav.FilterText)
        {
            _syncingFilter = true;
            try
            {
                bar.Box.Text = pane.Nav.FilterText;
            }
            finally
            {
                _syncingFilter = false;
            }
        }
        bar.Hint.Text = F("Filtrovať v priečinku „{0}“", DisplayName(PathSegments.Split(column.Path)[^1]));
        bar.Hint.Visibility = pane.Nav.FilterText.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        bar.Root.ToolTip = bar.Hint.Text;
        bar.Count.Text = column.IsFiltered ? F("{0} z {1}", column.Items.Count, column.AllItems.Count) : ItemCount(column.Items.Count);
    }
}
