using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class ColumnNavigatorTests
{
    private static FakeFolderProvider Tree() => new FakeFolderProvider()
        .Add(@"C:\Users", true)
        .Add(@"C:\Users\jana", true)
        .Add(@"C:\Users\jana\a.txt")
        .Add(@"C:\Users\jana\Docs", true)
        .Add(@"C:\Users\jana\Docs\b.txt");

    [Fact]
    public async Task Open_builds_a_column_per_segment_with_selected_ancestors()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\jana");

        Assert.Equal(3, nav.Columns.Count);
        Assert.Equal("Users", nav.Columns[0].Selected?.Name);
        Assert.Equal("jana", nav.Columns[1].Selected?.Name);
        Assert.Null(nav.Columns[2].Selected);
        Assert.Equal(@"C:\Users\jana", nav.CurrentPath);
    }

    [Fact]
    public async Task Items_are_sorted_folders_first()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\jana");

        Assert.Equal(new[] { "Docs", "a.txt" }, nav.Columns[2].Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Selecting_a_folder_appends_a_column()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\jana");
        var docs = nav.Columns[2].Items.Single(i => i.Name == "Docs");

        await nav.SelectAsync(2, docs);

        Assert.Equal(4, nav.Columns.Count);
        Assert.Equal(@"C:\Users\jana\Docs", nav.CurrentPath);
        Assert.Equal(docs, nav.PreviewItem);
    }

    [Fact]
    public async Task Selecting_a_file_in_an_earlier_column_truncates_later_columns()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\jana");
        await nav.SelectAsync(2, nav.Columns[2].Items.Single(i => i.Name == "Docs"));
        var file = nav.Columns[2].Items.Single(i => i.Name == "a.txt");

        await nav.SelectAsync(2, file);

        Assert.Equal(3, nav.Columns.Count);
        Assert.Equal(file, nav.PreviewItem);
        Assert.Equal(@"C:\Users\jana", nav.CurrentPath);
    }

    [Fact]
    public async Task Back_forward_and_up_navigate_between_folders()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\jana");
        await nav.OpenAsync(@"C:\Users");

        Assert.True(nav.CanGoBack);
        await nav.GoBackAsync();
        Assert.Equal(@"C:\Users\jana", nav.CurrentPath);

        Assert.True(nav.CanGoForward);
        await nav.GoForwardAsync();
        Assert.Equal(@"C:\Users", nav.CurrentPath);

        await nav.GoUpAsync();
        Assert.Equal(@"C:\", nav.CurrentPath);
        Assert.False(nav.CanGoUp);
    }

    [Fact]
    public async Task Failed_open_keeps_the_previous_state()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\jana");

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => nav.OpenAsync(@"C:\Users\neexistuje"));

        Assert.Equal(@"C:\Users\jana", nav.CurrentPath);
        Assert.Equal(3, nav.Columns.Count);
    }
}
