using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Skok písaním názvu (ako vo Finderi): v stĺpci alebo v zobrazení Zoznam / Ikony / Galéria stačí začať písať
/// názov a výber skočí na prvú zhodu. Logika (predpona, pauza, opakované písmeno, diakritika) je v <see cref="TypeSelect"/>.
/// </summary>
public partial class MainWindow
{
    private readonly TypeSelect _typeSelect = new();

    /// <summary>Práve sa píše názov: medzerník patrí do názvu, nie Quick Look.</summary>
    private bool IsTypeSelecting => _typeSelect.IsActive(DateTimeOffset.Now);

    private void InitTypeSelect() => PreviewTextInput += OnWindowTextInput;

    private void OnWindowTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox or PasswordBox || _searchActive) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
        if (TypeSelectTarget() is not { } target) return;
        var items = target.Items.OfType<FileSystemItem>().ToList();
        var current = target.SelectedItem is FileSystemItem selected ? items.IndexOf(selected) : -1;
        var index = _typeSelect.Type(items.Select(i => i.Name).ToList(), current, e.Text, DateTimeOffset.Now);
        e.Handled = !string.IsNullOrEmpty(e.Text);
        if (index < 0 || index == current) return;

        var item = items[index];
        if (target is ListBox { Tag: ColumnVM vm }) SetActiveColumn(vm.Index);
        _focusActiveAfterChange = _view == ViewMode.Columns;
        target.SelectedItem = item;   // SelectionChanged → ColumnNavigator.SelectAsync, ako pri kliknutí
        if (target is ListBox list)
        {
            list.ScrollIntoView(item);
            if (list.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem row) row.Focus();
        }
    }

    /// <summary>Zoznam, v ktorom je fokus: stĺpec, alebo zobrazenie Zoznam / Ikony / Galéria.</summary>
    private Selector? TypeSelectTarget()
    {
        for (var node = Keyboard.FocusedElement as DependencyObject; node is not null;
             node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is ListBox { Tag: ColumnVM } column) return column;
            if (node is Selector selector && ReferenceEquals(selector, AltList)) return selector;
        }
        if (_view != ViewMode.Columns) return AltList;
        return _activeIndex >= 0 && _activeIndex < _vms.Count ? _vms[_activeIndex].List : null;
    }
}
