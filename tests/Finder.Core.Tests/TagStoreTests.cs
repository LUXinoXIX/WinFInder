using Finder.Core.Tags;

namespace Finder.Core.Tests;

public class TagStoreTests
{
    [Fact]
    public void Toggle_adds_and_removes_a_tag_in_tag_order()
    {
        var store = new TagStore();
        store.Toggle(@"C:\D\a.txt", "Zelená");
        store.Toggle(@"C:\D\a.txt", "Červená");
        Assert.Equal(new[] { "Červená", "Zelená" }, store.GetTags(@"c:\d\A.TXT").Select(t => t.Name));
        store.Toggle(@"C:\D\a.txt", "Zelená");
        store.Toggle(@"C:\D\a.txt", "Červená");
        Assert.Empty(store.GetTags(@"C:\D\a.txt"));
    }

    [Fact]
    public void Move_carries_tags_including_folder_contents()
    {
        var store = new TagStore();
        store.Toggle(@"C:\D\Projekty", "Modrá");
        store.Toggle(@"C:\D\Projekty\a.txt", "Žltá");
        store.Toggle(@"C:\D\ProjektyX\b.txt", "Žltá");
        store.Move(@"C:\D\Projekty", @"C:\E\Hotové");
        Assert.True(store.Has(@"C:\E\Hotové", "Modrá"));
        Assert.True(store.Has(@"C:\E\Hotové\a.txt", "Žltá"));
        Assert.True(store.Has(@"C:\D\ProjektyX\b.txt", "Žltá"));
        Assert.Empty(store.GetTags(@"C:\D\Projekty"));
    }

    [Fact]
    public void Remove_and_PathsWith()
    {
        var store = new TagStore();
        store.Toggle(@"C:\D\a", "Sivá");
        store.Toggle(@"C:\D\a\b", "Sivá");
        store.Toggle(@"C:\X", "Sivá");
        Assert.Equal(3, store.PathsWith("Sivá").Count);
        store.Remove(@"C:\D\a");
        Assert.Equal(new[] { @"C:\X" }, store.PathsWith("Sivá"));
    }

    [Fact]
    public void Round_trips_through_json()
    {
        var store = new TagStore();
        store.Toggle(@"C:\D\a.txt", "Fialová");
        var copy = TagStore.Deserialize(store.Serialize());
        Assert.True(copy.Has(@"C:\D\a.txt", "Fialová"));
        Assert.Equal(7, copy.Tags.Count);
    }
}

public class TagStoreFileSyncTests
{
    [Fact]
    public void Toggle_raises_item_event_and_import_fills_only_unknown_paths()
    {
        var store = new Finder.Core.Tags.TagStore();
        string? changed = null;
        store.ItemTagsChanged += (_, path) => changed = path;
        store.Toggle(@"C:\a.txt", "Červená");
        Assert.Equal(@"C:\a.txt", changed);
        Assert.Equal(new[] { "Červená" }, store.NamesOf(@"C:\a.txt"));

        changed = null;
        Assert.True(store.Import(@"C:\b.txt", new[] { "modrá", "Neznámy" }));
        Assert.Null(changed);   // import nezapisuje späť
        Assert.True(store.Has(@"C:\b.txt", "Modrá"));
        Assert.False(store.Import(@"C:\a.txt", new[] { "Zelená" }));   // aplikácia má novšie
        Assert.False(store.Import(@"C:\c.txt", new[] { "Neznámy" }));
    }
}
