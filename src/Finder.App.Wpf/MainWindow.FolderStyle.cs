using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Appearance;
using Finder.Core.Models;
using Finder.Shell;

namespace FinderApp;

/// <summary>Pravý klik na priečinok › „Farba a symbol ▸": farba priečinka a znak na ňom (aj pre viac priečinkov naraz).</summary>
public partial class MainWindow
{
    private MenuItem? FolderStyleSubmenu(ContextMenu menu, IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 0 || items.Any(i => !i.IsDirectory || i.IsDevice || i.FullPath.TrimEnd('\\').Length <= 2
            || !IsRealFolderPath(i.FullPath) || VirtualFolderProvider.IsInRecycleBin(i.FullPath))) return null;
        var paths = items.Select(i => i.FullPath).ToList();
        var current = App.FolderStyles.Get(paths[0]);
        var submenu = Item(T("Farba a symbol"), null, null, "\uE790");

        var colors = new StackPanel { Orientation = Orientation.Horizontal, Width = 8 * 34, Margin = new Thickness(4, 2, 4, 2) };
        foreach (var (name, color) in FolderStyles.Palette)
        {
            var sample = new FolderShape { Width = 22, Height = 20, IsHitTestVisible = false, Style = null };
            sample.Preview(new FolderStyle(color, null));
            colors.Children.Add(Choice(sample, T(name), current?.Color == color, () => App.FolderStyles.Set(paths, s => s with { Color = color })));
        }
        submenu.Items.Add(colors);
        submenu.Items.Add(new Separator());
        // Riadok ponuky má pevnú výšku, preto je každý rad symbolov samostatná položka.
        foreach (var line in FolderStyles.Symbols.Chunk(8))
        {
            var symbols = new StackPanel { Orientation = Orientation.Horizontal, Width = 8 * 34, Margin = new Thickness(4, 0, 4, 0) };
            foreach (var symbol in line) symbols.Children.Add(SymbolChoice(symbol));
            submenu.Items.Add(symbols);
        }
        submenu.Items.Add(new Separator());
        var noColor = Item(T("Pôvodná farba"), null, () => App.FolderStyles.Set(paths, s => s with { Color = null }));
        noColor.IsEnabled = current?.Color is not null || paths.Count > 1;
        var noSymbol = Item(T("Bez symbolu"), null, () => App.FolderStyles.Set(paths, s => s with { Symbol = null }));
        noSymbol.IsEnabled = current?.Symbol is not null || paths.Count > 1;
        submenu.Items.Add(noColor);
        submenu.Items.Add(noSymbol);
        return submenu;

        Button SymbolChoice(string symbol)
        {
            var sample = new TextBlock { Text = symbol, FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI Symbol"), FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return Choice(sample, symbol, current?.Symbol == symbol, () => App.FolderStyles.Set(paths, s => s with { Symbol = symbol }));
        }

        Button Choice(FrameworkElement content, string name, bool selected, Action choose)
        {
            var button = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                Width = 32,
                MinWidth = 0,
                Height = 30,
                Margin = new Thickness(1),
                Padding = new Thickness(0),
                Content = content,
                ToolTip = name,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            if (selected) button.SetResourceReference(BackgroundProperty, "FinderSelectionActiveBrush");
            button.Click += (_, _) =>
            {
                menu.IsOpen = false;
                choose();
            };
            return button;
        }
    }
}
