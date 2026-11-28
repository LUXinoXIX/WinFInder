using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Finder.Core.Models;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Pri zoradení podľa dátumu zoskupí položky ako Finder (Dnes, Včera, Predchádzajúcich 7 dní, …) s oddeľovačmi.
/// Priečinky a súbory sú v skupinách spolu, v skupine od najnovšej (alebo najstaršej) položky.
/// </summary>
internal static class DateGrouping
{
    private static readonly ConditionalWeakTable<ItemsControl, State> Applied = new();

    private sealed record State(IReadOnlyList<FileSystemItem> Items, bool Grouped, bool Descending);

    /// <summary>Nastaví položky zoznamu; so skupinami, ak <paramref name="grouped"/>. Nič nemení, ak je stav rovnaký.</summary>
    public static void SetItems(ItemsControl list, IReadOnlyList<FileSystemItem> items, bool grouped, bool descending)
    {
        if (Applied.TryGetValue(list, out var state) && ReferenceEquals(state.Items, items)
            && state.Grouped == grouped && state.Descending == descending) return;
        Applied.AddOrUpdate(list, new State(items, grouped, descending));

        // Bez tohto by ListCollectionView sám vybral prvú položku (a otvoril ďalší stĺpec).
        if (list is System.Windows.Controls.Primitives.Selector selector) selector.IsSynchronizedWithCurrentItem = false;
        list.GroupStyle.Clear();
        if (!grouped)
        {
            list.ItemsSource = items;
            return;
        }

        var now = DateTime.Now;
        var view = new ListCollectionView(items as IList ?? items.ToList())
        {
            CustomSort = new GroupComparer(now, descending),
        };
        view.GroupDescriptions.Add(new PropertyGroupDescription(null, new GroupTitle(now)));
        list.GroupStyle.Add(Style);
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(list, true);
        list.ItemsSource = view;
    }

    private static readonly GroupStyle Style = new()
    {
        HeaderTemplate = (DataTemplate)Application.Current.FindResource("DateGroupHeader"),
    };

    private sealed class GroupTitle(DateTime now) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is FileSystemItem item ? DateGroups.Of(item.Modified, now).Title : "";

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class GroupComparer(DateTime now, bool descending) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            if (x is not FileSystemItem a || y is not FileSystemItem b) return 0;
            var rank = DateGroups.Of(a.Modified, now).Rank.CompareTo(DateGroups.Of(b.Modified, now).Rank);
            if (rank != 0) return descending ? rank : -rank;
            var date = b.Modified.CompareTo(a.Modified);   // novšie skôr
            if (!descending) date = -date;
            return date != 0 ? date : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
