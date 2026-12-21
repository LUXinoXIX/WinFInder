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

    private sealed record State(IReadOnlyList<FileSystemItem> Items, GroupMode Mode, bool Descending);

    /// <summary>Zabudne stav, takže ďalšie <see cref="SetItems"/> položky znova nastaví (nové kontajnery).</summary>
    public static void Reset(ItemsControl list)
    {
        Applied.Remove(list);
        list.ItemsSource = null;
    }

    /// <summary>Nastaví položky zoznamu; so skupinami podľa <paramref name="mode"/> (dátum, druh, veľkosť). Nič nemení, ak je stav rovnaký.</summary>
    public static void SetItems(ItemsControl list, IReadOnlyList<FileSystemItem> items, GroupMode mode, bool descending, bool driveGroups = true)
    {
        // Tento počítač: vždy Pevné disky / Sieťové jednotky / Vysúvateľné médiá (ako dni v Stiahnutých).
        if (driveGroups && ItemGroups.AreDrives(items)) mode = GroupMode.Drive;
        var grouped = mode is GroupMode.Date or GroupMode.Kind or GroupMode.Size or GroupMode.Drive;
        if (Applied.TryGetValue(list, out var state) && ReferenceEquals(state.Items, items)
            && state.Mode == mode && state.Descending == descending) return;
        Applied.AddOrUpdate(list, new State(items, mode, descending));

        // Bez tohto by ListCollectionView sám vybral prvú položku (a otvoril ďalší stĺpec).
        if (list is System.Windows.Controls.Primitives.Selector selector) selector.IsSynchronizedWithCurrentItem = false;
        list.GroupStyle.Clear();
        if (!grouped)
        {
            list.ItemsSource = items;
            return;
        }

        var now = DateTime.Now;
        var source = items as IList ?? items.ToList();
        var view = new ListCollectionView(source)
        {
            CustomSort = mode == GroupMode.Date ? new GroupComparer(now, descending) : new RankComparer(mode, now, items),
        };
        view.GroupDescriptions.Add(new PropertyGroupDescription(null, new GroupTitle(now, mode)));
        list.GroupStyle.Add(Style);
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(list, true);
        list.ItemsSource = view;
    }

    private static readonly GroupStyle Style = new()
    {
        HeaderTemplate = (DataTemplate)Application.Current.FindResource("DateGroupHeader"),
    };

    private sealed class GroupTitle(DateTime now, GroupMode mode) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is FileSystemItem item ? ItemGroups.Of(item, mode, now).Title : "";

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

    /// <summary>Druh / veľkosť: poradie skupín podľa ranku, v skupine poradie z navigátora (zvolené radenie).</summary>
    private sealed class RankComparer : IComparer
    {
        private readonly GroupMode _mode;
        private readonly DateTime _now;
        private readonly Dictionary<FileSystemItem, int> _order = new(ReferenceEqualityComparer.Instance);

        public RankComparer(GroupMode mode, DateTime now, IReadOnlyList<FileSystemItem> items)
        {
            _mode = mode;
            _now = now;
            for (var i = 0; i < items.Count; i++) _order[items[i]] = i;
        }

        public int Compare(object? x, object? y)
        {
            if (x is not FileSystemItem a || y is not FileSystemItem b) return 0;
            var rank = ItemGroups.Of(a, _mode, _now).Rank.CompareTo(ItemGroups.Of(b, _mode, _now).Rank);
            if (rank != 0) return rank;
            if (_mode == GroupMode.Drive) return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            return _order.GetValueOrDefault(a).CompareTo(_order.GetValueOrDefault(b));
        }
    }
}
