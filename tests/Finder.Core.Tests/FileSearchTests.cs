using Finder.Core.Search;

namespace Finder.Core.Tests;

public class FileSearchTests
{
    private static FakeFolderProvider Tree() => new FakeFolderProvider()
        .Add(@"C:\D", true)
        .Add(@"C:\D\Súbor.txt")
        .Add(@"C:\D\iné.md")
        .Add(@"C:\D\.skrytý súbor", hidden: true)
        .Add(@"C:\D\Projekty", true)
        .Add(@"C:\D\Projekty\plán súboru.docx")
        .Add(@"C:\D\Projekty\Zamknuté", true)
        .Add(@"C:\D\Projekty\Zamknuté\subor tajný.txt");

    private static async Task<List<string>> Search(FakeFolderProvider tree, string query, bool hidden = false, int max = 100)
    {
        var list = new List<string>();
        await foreach (var item in new FileSearch(tree).SearchAsync(@"C:\D", query, hidden, max)) list.Add(item.Name);
        return list;
    }

    [Fact]
    public async Task Finds_names_in_subfolders_ignoring_case_and_diacritics()
    {
        var names = await Search(Tree(), "SUBOR");
        Assert.Equal(new[] { "Súbor.txt", "plán súboru.docx", "subor tajný.txt" }, names);
    }

    [Fact]
    public async Task All_words_must_match()
    {
        Assert.Equal(new[] { "plán súboru.docx" }, await Search(Tree(), "subor plan"));
    }

    [Fact]
    public async Task Hidden_items_only_when_requested()
    {
        Assert.DoesNotContain(".skrytý súbor", await Search(Tree(), "skryty"));
        Assert.Contains(".skrytý súbor", await Search(Tree(), "skryty", hidden: true));
    }

    [Fact]
    public async Task Inaccessible_folders_are_skipped()
    {
        var tree = Tree();
        tree.Deny(@"C:\D\Projekty\Zamknuté");
        Assert.Equal(new[] { "Súbor.txt", "plán súboru.docx" }, await Search(tree, "subor"));
    }

    [Fact]
    public async Task Stops_at_max_results_and_empty_query_finds_nothing()
    {
        Assert.Single(await Search(Tree(), "subor", max: 1));
        Assert.Empty(await Search(Tree(), "   "));
    }

    [Fact]
    public async Task Cancellation_stops_the_search()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new FileSearch(Tree()).SearchAsync(@"C:\D", "subor", false, 100, cts.Token)) { }
        });
    }
}
