using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FinderApp;

/// <summary>
/// Rolovanie kolieskom v zoznamoch po pixeloch, o niečo pomalšie ako predvolené WPF (3 celé riadky ≈ 84 px):
/// riadky podľa nastavenia Windowsu × 20 px (pri predvolených 3 riadkoch 60 px na zúbok, blízko Prieskumníka).
/// </summary>
internal static class WheelScroll
{
    private const double PixelsPerLine = 20;

    public static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        if (FindScroller(e.OriginalSource as DependencyObject) is not { } viewer) return;
        var lines = SystemParameters.WheelScrollLines;
        if (lines <= 0) return;   // „po stránkach" – nechať WPF
        viewer.ScrollToVerticalOffset(viewer.VerticalOffset - e.Delta / 120.0 * lines * PixelsPerLine);
        e.Handled = true;
    }

    /// <summary>Najbližší ScrollViewer zoznamu s rolovaním po pixeloch, ktorý sa dá posunúť zvisle.</summary>
    private static ScrollViewer? FindScroller(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is ScrollViewer viewer && viewer.ScrollableHeight > 0)
            {
                if (viewer.TemplatedParent is ItemsControl list && (!viewer.CanContentScroll || VirtualizingPanel.GetScrollUnit(list) == ScrollUnit.Pixel))
                    return viewer;
                return null;
            }
            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }
}
