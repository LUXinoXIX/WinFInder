using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class ColumnNavigatorTests
{
    internal static FakeFolderProvider Tree() => new FakeFolderProvider()
        .Add(@"C:\Users", true)
        .Add(@"C:\Users\luky", true)
        .Add(@"C:\Users\luky\a.txt")
        .Add(@"C:\Users\luky\.hidden", hidden: true)
        .Add(@"C:\Users\luky\Docs", true)
        .Add(@"C:\Users\luky\Docs\b.txt")
        .Add(@"C:\Users\luky\Docs\Projekty", true)
        .Add(@"C:\Users\luky\Docs\Projekty\c.txt")
        .Add(@"C:\Users\luky\Music", true);

    [Fact]
    public async Task Open_without_root_shows_the_opened_place_as_the_first_column()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky\Docs");

        Assert.Single(nav.Columns);
        Assert.Equal(@"C:\Users\luky\Docs", nav.RootPath);
        Assert.Equal(@"C:\Users\luky\Docs", nav.CurrentPath);
        Assert.Null(nav.Columns[0].Selected);
        Assert.Null(nav.PreviewItem);
    }

    [Fact]
    public async Task Open_with_root_builds_columns_from_the_root_with_selected_ancestors()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky\Docs\Projekty", root: @"C:\Users\luky");

        Assert.Equal(3, nav.Columns.Count);
        Assert.Equal(@"C:\Users\luky", nav.RootPath);
        Assert.Equal("Docs", nav.Columns[0].Selected?.Name);
        Assert.Equal("Projekty", nav.Columns[1].Selected?.Name);
        Assert.Null(nav.Columns[2].Selected);
    }

    [Fact]
    public async Task Open_with_drive_root_builds_a_column_per_segment()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky", root: @"C:\");

        Assert.Equal(3, nav.Columns.Count);
        Assert.Equal("Users", nav.Columns[0].Selected?.Name);
        Assert.Equal("luky", nav.Columns[1].Selected?.Name);
    }

    [Fact]
    public async Task Root_that_is_not_an_ancestor_is_ignored()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky\Docs", root: @"C:\Users\luky\Music");

        Assert.Single(nav.Columns);
        Assert.Equal(@"C:\Users\luky\Docs", nav.RootPath);
    }

    [Fact]
    public async Task Items_are_sorted_folders_first_and_hidden_items_are_skipped()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");

        Assert.Equal(new[] { "Docs", "Music", "a.txt" }, nav.Columns[0].Items.Select(i => i.Name));

        nav.IncludeHidden = true;
        await nav.RefreshAsync();
        Assert.Contains(nav.Columns[0].Items, i => i.Name == ".hidden");
    }

    [Fact]
    public async Task Selecting_a_folder_appends_a_column_and_keeps_the_root()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        var docs = nav.Columns[0].Items.Single(i => i.Name == "Docs");

        await nav.SelectAsync(0, docs);

        Assert.Equal(2, nav.Columns.Count);
        Assert.Equal(@"C:\Users\luky", nav.RootPath);
        Assert.Equal(@"C:\Users\luky\Docs", nav.CurrentPath);
        Assert.Equal(docs, nav.PreviewItem);
    }

    [Fact]
    public async Task Selecting_a_file_does_not_add_a_column()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        var file = nav.Columns[0].Items.Single(i => i.Name == "a.txt");

        await nav.SelectAsync(0, file);

        Assert.Single(nav.Columns);
        Assert.Equal(file, nav.PreviewItem);
    }

    [Fact]
    public async Task Selecting_another_item_in_an_earlier_column_truncates_later_columns()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        await nav.SelectAsync(0, nav.Columns[0].Items.Single(i => i.Name == "Docs"));
        await nav.SelectAsync(1, nav.Columns[1].Items.Single(i => i.Name == "Projekty"));
        Assert.Equal(3, nav.Columns.Count);

        var music = nav.Columns[0].Items.Single(i => i.Name == "Music");
        await nav.SelectAsync(0, music);

        Assert.Equal(2, nav.Columns.Count);
        Assert.Equal(@"C:\Users\luky\Music", nav.CurrentPath);
    }

    [Fact]
    public async Task Reselecting_the_selected_folder_keeps_its_column_and_clears_deeper_selection()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        var docs = nav.Columns[0].Items.Single(i => i.Name == "Docs");
        await nav.SelectAsync(0, docs);
        await nav.SelectAsync(1, nav.Columns[1].Items.Single(i => i.Name == "Projekty"));
        var docsColumn = nav.Columns[1];

        await nav.SelectAsync(0, docs);

        Assert.Equal(2, nav.Columns.Count);
        Assert.Same(docsColumn, nav.Columns[1]);
        Assert.Null(nav.Columns[1].Selected);
        Assert.Equal(docs, nav.PreviewItem);
    }

    [Fact]
    public async Task A_newer_selection_wins_over_a_slower_older_one()
    {
        var tree = Tree();
        var nav = new ColumnNavigator(tree);
        await nav.OpenAsync(@"C:\Users\luky");
        var docs = nav.Columns[0].Items.Single(i => i.Name == "Docs");
        var music = nav.Columns[0].Items.Single(i => i.Name == "Music");

        tree.Hold(@"C:\Users\luky\Docs");
        var slow = nav.SelectAsync(0, docs);
        await nav.SelectAsync(0, music);
        tree.Release(@"C:\Users\luky\Docs");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow);
        Assert.Equal(2, nav.Columns.Count);
        Assert.Equal(music, nav.Columns[0].Selected);
        Assert.Equal(@"C:\Users\luky\Music", nav.CurrentPath);
    }

    [Fact]
    public async Task A_selection_after_a_slow_open_cancels_the_open()
    {
        var tree = Tree();
        var nav = new ColumnNavigator(tree);
        await nav.OpenAsync(@"C:\Users\luky");

        tree.Hold(@"C:\Users");
        var slowOpen = nav.OpenAsync(@"C:\Users");
        await nav.SelectAsync(0, nav.Columns[0].Items.Single(i => i.Name == "a.txt"));
        tree.Release(@"C:\Users");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slowOpen);
        Assert.Equal(@"C:\Users\luky", nav.RootPath);
        Assert.Equal("a.txt", nav.PreviewItem?.Name);
    }

    [Fact]
    public async Task Back_and_forward_restore_the_root()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        await nav.SelectAsync(0, nav.Columns[0].Items.Single(i => i.Name == "Docs"));
        await nav.OpenAsync(@"C:\Users");

        Assert.True(nav.CanGoBack);
        await nav.GoBackAsync();
        Assert.Equal(@"C:\Users\luky\Docs", nav.CurrentPath);
        Assert.Equal(@"C:\Users\luky", nav.RootPath);
        Assert.Equal(2, nav.Columns.Count);

        Assert.True(nav.CanGoForward);
        await nav.GoForwardAsync();
        Assert.Equal(@"C:\Users", nav.CurrentPath);
        Assert.Equal(@"C:\Users", nav.RootPath);
    }

    [Fact]
    public async Task Up_inside_the_root_drops_the_last_column()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky\Docs\Projekty", root: @"C:\Users\luky");

        await nav.GoUpAsync();

        Assert.Equal(@"C:\Users\luky", nav.RootPath);
        Assert.Equal(@"C:\Users\luky\Docs", nav.CurrentPath);
        Assert.Equal(2, nav.Columns.Count);
    }

    [Fact]
    public async Task Up_at_the_root_moves_the_root_one_level_up()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");

        await nav.GoUpAsync();
        Assert.Equal(@"C:\Users", nav.RootPath);
        Assert.Single(nav.Columns);

        await nav.GoUpAsync();
        Assert.Equal(@"C:\", nav.CurrentPath);
        Assert.False(nav.CanGoUp);
    }

    [Fact]
    public async Task Failed_open_keeps_the_previous_state()
    {
        var nav = new ColumnNavigator(Tree());
        await nav.OpenAsync(@"C:\Users\luky");

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => nav.OpenAsync(@"C:\Users\neexistuje"));

        Assert.Equal(@"C:\Users\luky", nav.CurrentPath);
        Assert.Single(nav.Columns);
    }
}

public class ColumnNavigatorSortAndErrorTests
{
    [Fact]
    public async Task Sorting_by_size_descending_keeps_folders_on_top()
    {
        var tree = new FakeFolderProvider();
        tree.AddItem(@"C:\D", new("small.txt", @"C:\D\small.txt", false, 10, DateTimeOffset.UnixEpoch));
        tree.AddItem(@"C:\D", new("big.txt", @"C:\D\big.txt", false, 1000, DateTimeOffset.UnixEpoch));
        tree.AddItem(@"C:\D", new("Zeta", @"C:\D\Zeta", true, 0, DateTimeOffset.UnixEpoch));
        var nav = new ColumnNavigator(tree);
        await nav.OpenAsync(@"C:\D");

        nav.Comparer = new ItemComparer(SortField.Size, descending: true);
        await nav.RefreshAsync();

        Assert.Equal(new[] { "Zeta", "big.txt", "small.txt" }, nav.Columns[0].Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Selecting_an_inaccessible_folder_shows_an_empty_column_with_an_error()
    {
        var tree = new FakeFolderProvider().Add(@"C:\D\Locked", true);
        tree.Deny(@"C:\D\Locked");
        var nav = new ColumnNavigator(tree);
        await nav.OpenAsync(@"C:\D");

        await nav.SelectAsync(0, nav.Columns[0].Items.Single());

        Assert.Equal(2, nav.Columns.Count);
        Assert.Empty(nav.Columns[1].Items);
        Assert.NotNull(nav.Columns[1].Error);
        Assert.Equal("Locked", nav.Columns[0].Selected?.Name);
    }

    [Fact]
    public async Task Select_many_removes_columns_to_the_right_and_keeps_column_order()
    {
        var nav = new ColumnNavigator(ColumnNavigatorTests.Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        var docs = nav.Columns[0].Items.Single(x => x.Name == "Docs");
        await nav.SelectAsync(0, docs);
        Assert.Equal(2, nav.Columns.Count);

        var music = nav.Columns[0].Items.Single(x => x.Name == "Music");
        var a = nav.Columns[0].Items.Single(x => x.Name == "a.txt");
        await nav.SelectManyAsync(0, new[] { music, a, docs }, primary: music);

        Assert.Single(nav.Columns);
        Assert.Equal(music, nav.Columns[0].Selected);
        Assert.Equal(nav.Columns[0].Items.Where(x => x == music || x == a || x == docs), nav.Columns[0].SelectedItems);
    }

    [Fact]
    public async Task Single_select_after_many_clears_the_multi_selection()
    {
        var nav = new ColumnNavigator(ColumnNavigatorTests.Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        var items = nav.Columns[0].Items;
        await nav.SelectManyAsync(0, items.ToList());
        Assert.Equal(items.Count, nav.Columns[0].SelectedItems.Count);

        await nav.SelectAsync(0, items.Single(x => x.Name == "Docs"));
        Assert.Null(nav.Columns[0].MultiSelection);
        Assert.Single(nav.Columns[0].SelectedItems);
        Assert.Equal(2, nav.Columns.Count);
    }

    [Fact]
    public async Task Select_many_with_one_item_is_a_normal_select()
    {
        var nav = new ColumnNavigator(ColumnNavigatorTests.Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        await nav.SelectManyAsync(0, new[] { nav.Columns[0].Items.Single(x => x.Name == "Docs") });
        Assert.Null(nav.Columns[0].MultiSelection);
        Assert.Equal(2, nav.Columns.Count);
    }

    [Fact]
    public async Task Refresh_keeps_the_multi_selection()
    {
        var nav = new ColumnNavigator(ColumnNavigatorTests.Tree());
        await nav.OpenAsync(@"C:\Users\luky");
        var items = nav.Columns[0].Items;
        await nav.SelectManyAsync(0, new[] { items[0], items[1] });
        await nav.RefreshAsync();
        Assert.Equal(2, nav.Columns[0].SelectedItems.Count);
        Assert.Single(nav.Columns);
    }

    [Fact]
    public async Task Sort_choice_for_a_folder_applies_only_to_its_own_column()
    {
        var nav = new ColumnNavigator(ColumnNavigatorTests.Tree())
        {
            // Len priečinok luky je radený zostupne podľa názvu; ostatné stĺpce ostávajú podľa abecedy.
            ComparerFor = path => path.EndsWith("luky", StringComparison.OrdinalIgnoreCase) ? new ItemComparer(SortField.Name, true) : null,
        };
        await nav.OpenAsync(@"C:\Users\luky\Docs\Projekty", root: @"C:\Users\luky");
        await nav.RefreshAsync();

        Assert.Equal(new[] { "Music", "Docs", "a.txt" }, nav.Columns[0].Items.Select(i => i.Name));   // luky: zostupne
        Assert.Equal("Docs", nav.Columns[0].Selected?.Name);                                            // výber ostal
        Assert.Equal(new[] { "Projekty", "b.txt" }, nav.Columns[1].Items.Select(i => i.Name));         // Docs: predvolene
    }
}
