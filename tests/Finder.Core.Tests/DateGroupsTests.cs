using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class DateGroupsTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 14, 0, 0, DateTimeKind.Local);

    private static string Title(int year, int month, int day, int hour = 12) =>
        DateGroups.Of(new DateTimeOffset(new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Local)), Now).Title;

    [Fact]
    public void Recent_days_get_relative_groups()
    {
        Assert.Equal("Dnes", Title(2026, 11, 28, 0));
        Assert.Equal("Včera", Title(2026, 11, 27, 23));
        Assert.Equal("Predchádzajúcich 7 dní", Title(2026, 11, 22));
        Assert.Equal("Predchádzajúcich 30 dní", Title(2026, 11, 21));
        Assert.Equal("Predchádzajúcich 30 dní", Title(2026, 10, 30));
    }

    [Fact]
    public void Older_items_group_by_month_this_year_then_by_year()
    {
        Assert.Equal("Október", Title(2026, 10, 29));
        Assert.Equal("Január", Title(2026, 1, 5));
        Assert.Equal("2025", Title(2025, 12, 31));
        Assert.Equal("2019", Title(2019, 6, 1));
    }

    [Fact]
    public void Ranks_go_from_newest_to_oldest()
    {
        var ranks = new[]
        {
            new DateTime(2026, 11, 28), new DateTime(2026, 11, 27), new DateTime(2026, 11, 24), new DateTime(2026, 11, 10),
            new DateTime(2026, 9, 1), new DateTime(2026, 2, 1), new DateTime(2025, 5, 1), new DateTime(2020, 5, 1),
        }.Select(d => DateGroups.Of(new DateTimeOffset(d), Now).Rank).ToList();
        Assert.Equal(ranks.OrderBy(r => r), ranks);
        Assert.Equal(ranks.Count, ranks.Distinct().Count());
    }

    [Fact]
    public void Future_dates_count_as_today()
    {
        Assert.Equal("Dnes", Title(2027, 1, 1));
    }
}

public class ItemComparerDateTests
{
    [Fact]
    public void Sorting_by_date_mixes_folders_and_files()
    {
        static Finder.Core.Models.FileSystemItem Item(string name, bool dir, int day) =>
            new(name, @"C:\" + name, dir, 0, new DateTimeOffset(2026, 11, day, 12, 0, 0, TimeSpan.Zero));
        var items = new[] { Item("old folder", true, 1), Item("new file", false, 20), Item("mid folder", true, 10) };
        var newestFirst = items.OrderBy(i => i, new ItemComparer(SortField.Modified, descending: true)).Select(i => i.Name);
        Assert.Equal(new[] { "new file", "mid folder", "old folder" }, newestFirst);
        var byName = items.OrderBy(i => i, new ItemComparer(SortField.Name, descending: false)).Select(i => i.Name);
        Assert.Equal(new[] { "mid folder", "old folder", "new file" }, byName);
    }
}

public class ItemGroupsTests
{
    private static Finder.Core.Models.FileSystemItem File(string name, long size) =>
        new(name, @"C:\" + name, false, size, DateTimeOffset.Now);

    [Fact]
    public void Auto_groups_by_date_only_when_sorted_by_date()
    {
        Assert.Equal(Finder.Core.Navigation.GroupMode.Date,
            Finder.Core.Navigation.ItemGroups.Effective(Finder.Core.Navigation.GroupMode.Auto, Finder.Core.Navigation.SortField.Modified));
        Assert.Equal(Finder.Core.Navigation.GroupMode.None,
            Finder.Core.Navigation.ItemGroups.Effective(Finder.Core.Navigation.GroupMode.Auto, Finder.Core.Navigation.SortField.Name));
        Assert.Equal(Finder.Core.Navigation.GroupMode.Kind,
            Finder.Core.Navigation.ItemGroups.Effective(Finder.Core.Navigation.GroupMode.Kind, Finder.Core.Navigation.SortField.Name));
    }

    [Fact]
    public void Kind_and_size_groups()
    {
        var now = DateTime.Now;
        Assert.Equal("Obrázky", Finder.Core.Navigation.ItemGroups.Of(File("a.png", 1), Finder.Core.Navigation.GroupMode.Kind, now).Title);
        Assert.Equal("Dokumenty PDF", Finder.Core.Navigation.ItemGroups.Of(File("a.pdf", 1), Finder.Core.Navigation.GroupMode.Kind, now).Title);
        Assert.Equal("1 MB – 10 MB", Finder.Core.Navigation.ItemGroups.Of(File("a", 5L << 20), Finder.Core.Navigation.GroupMode.Size, now).Title);
        Assert.Equal("Prázdne", Finder.Core.Navigation.ItemGroups.Of(File("a", 0), Finder.Core.Navigation.GroupMode.Size, now).Title);
        var big = Finder.Core.Navigation.ItemGroups.SizeGroup(File("a", 2L << 30));
        var small = Finder.Core.Navigation.ItemGroups.SizeGroup(File("b", 10));
        Assert.True(big.Rank < small.Rank);
    }
}
