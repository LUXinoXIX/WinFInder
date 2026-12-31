using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class NameFilterTests
{
    [Theory]
    [InlineData("Školenia.docx", "skol", true)]
    [InlineData("Zmluva 2025 podpis.pdf", "2025 zmluva", true)]
    [InlineData("Zmluva 2024.pdf", "2025 zmluva", false)]
    [InlineData("Faktúra.PDF", "*.pdf", true)]
    [InlineData("Faktúra.pdf.txt", "*.pdf", false)]
    [InlineData("foto1.jpg", "foto?.jpg", true)]
    [InlineData("foto12.jpg", "foto?.jpg", false)]
    [InlineData("a.txt", "  ", true)]
    [InlineData("a.txt", null, true)]
    public void Matches_names(string name, string? filter, bool expected) => Assert.Equal(expected, NameFilter.Matches(name, filter));

    private static async Task<ColumnNavigator> OpenAsync(string path, string root)
    {
        var nav = new ColumnNavigator(ColumnNavigatorTests.Tree());
        await nav.OpenAsync(path, root);
        return nav;
    }

    private const string Home = @"C:\Users\luky";

    [Fact]
    public async Task Filter_hides_items_and_clearing_it_brings_them_back()
    {
        var nav = await OpenAsync(Home, Home);
        nav.SetFilter(Home, "doc");
        Assert.Equal(new[] { "Docs" }, nav.Columns[0].Items.Select(i => i.Name));
        Assert.Equal(3, nav.Columns[0].AllItems.Count);

        nav.SetFilter(Home, "");
        Assert.Equal(3, nav.Columns[0].Items.Count);
        Assert.NotNull(nav.FilterPath);
        nav.SetFilter(null);
        Assert.Null(nav.FilterPath);
    }

    [Fact]
    public async Task Selection_hidden_by_the_filter_is_cleared_with_its_columns()
    {
        var nav = await OpenAsync(Home + @"\Docs", Home);
        nav.SetFilter(Home, "doc");
        Assert.Equal(2, nav.Columns.Count);
        nav.SetFilter(Home, "music");
        Assert.Single(nav.Columns);
        Assert.Null(nav.Columns[0].Selected);
        Assert.Null(nav.PreviewItem);
    }

    [Fact]
    public async Task Multi_selection_keeps_only_visible_items()
    {
        var nav = await OpenAsync(Home, Home);
        await nav.SelectManyAsync(0, nav.Columns[0].Items);
        nav.SetFilter(Home, "c");   // Docs, Music
        Assert.Equal(2, nav.Columns[0].SelectedItems.Count);
        nav.SetFilter(Home, "docs");
        Assert.Equal("Docs", Assert.Single(nav.Columns[0].SelectedItems).Name);
    }

    [Fact]
    public async Task Filter_survives_refresh_and_selection_but_not_leaving_the_folder()
    {
        var nav = await OpenAsync(Home, Home);
        nav.SetFilter(Home, "doc");
        await nav.RefreshAsync();
        Assert.Single(nav.Columns[0].Items);
        await nav.SelectAsync(0, nav.Columns[0].Items[0]);
        Assert.Equal("doc", nav.FilterText);
        Assert.Equal(2, nav.Columns.Count);

        await nav.OpenAsync(Home);
        Assert.Null(nav.FilterPath);
        Assert.Equal(3, nav.Columns[0].Items.Count);
    }

    [Fact]
    public async Task Filter_ends_when_its_column_disappears()
    {
        var nav = await OpenAsync(Home + @"\Docs", Home);
        nav.SetFilter(Home + @"\Docs", "b");
        await nav.SelectAsync(0, nav.Columns[0].Items.First(i => i.Name == "Music"));
        Assert.Null(nav.FilterPath);
        Assert.Equal("", nav.FilterText);
    }
}
