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

public class SearchQueryTests
{
    [Fact]
    public void Parse_extracts_kind_and_date_tokens()
    {
        var q = Finder.Core.Search.SearchQuery.Parse("faktúra druh:PDF zmenené:týždeň");
        Assert.Equal(new[] { "faktura" }, q.Terms);
        Assert.Equal(Finder.Core.Models.FileKind.Pdf, q.Kind);
        Assert.Equal(Finder.Core.Search.DateRange.Week, q.Modified);
        Assert.False(q.IsEmpty);
    }

    [Fact]
    public void Unknown_tokens_stay_as_terms_and_filter_alone_is_a_query()
    {
        Assert.Equal(new[] { "druh:xyz" }, Finder.Core.Search.SearchQuery.Parse("druh:xyz").Terms);
        var onlyKind = Finder.Core.Search.SearchQuery.Parse("kind:obrázok");
        Assert.Empty(onlyKind.Terms);
        Assert.False(onlyKind.IsEmpty);
        Assert.True(onlyKind.MatchesName("čokoľvek.jpg"));
    }

    [Fact]
    public void Filters_check_kind_and_modified_date()
    {
        var now = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        var q = new Finder.Core.Search.SearchQuery(Array.Empty<string>(), Finder.Core.Models.FileKind.Image, Finder.Core.Search.DateRange.Week);
        var recent = new Finder.Core.Models.FileSystemItem("a.JPG", @"C:\a.JPG", false, 1, now.AddDays(-2));
        var old = recent with { Modified = now.AddDays(-30) };
        var doc = recent with { Name = "a.docx" };
        Assert.True(q.MatchesFilters(recent, now));
        Assert.False(q.MatchesFilters(old, now));
        Assert.False(q.MatchesFilters(doc, now));
    }

    [Fact]
    public async Task Content_search_finds_text_inside_files_but_skips_cloud_placeholders()
    {
        var dir = Directory.CreateTempSubdirectory("finder-content-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "poznámky.txt"), "Stretnutie o rozpočte v piatok");
            File.WriteAllText(Path.Combine(dir.FullName, "iné.txt"), "nič");
            var items = new List<Finder.Core.Models.FileSystemItem>();
            var provider = new FakeFolderProvider();
            foreach (var file in dir.GetFiles())
                provider.AddItem(dir.FullName, new Finder.Core.Models.FileSystemItem(file.Name, file.FullName, false, file.Length, DateTimeOffset.Now));
            var search = new Finder.Core.Search.FileSearch(provider);
            await foreach (var item in search.SearchAsync(dir.FullName, Finder.Core.Search.SearchQuery.Parse("rozpocte", contents: true), false))
                items.Add(item);
            Assert.Single(items);
            Assert.Equal("poznámky.txt", items[0].Name);

            var placeholder = new Finder.Core.Models.FileSystemItem("x.txt", Path.Combine(dir.FullName, "poznámky.txt"), false, 10,
                DateTimeOffset.Now, Attributes: 0x400000);
            Assert.False(await Finder.Core.Search.TextContent.ContainsAllAsync(placeholder, new[] { "rozpocte" }, default));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}

public class FileKindsTests
{
    [Fact]
    public void Kinds_by_extension()
    {
        Assert.Equal(Finder.Core.Models.FileKind.Pdf, Finder.Core.Models.FileKinds.Of("A.PDF"));
        Assert.Equal(Finder.Core.Models.FileKind.Spreadsheet, Finder.Core.Models.FileKinds.Of("rozpočet.xlsx"));
        Assert.Equal(Finder.Core.Models.FileKind.Text, Finder.Core.Models.FileKinds.Of("build.cmd"));
        Assert.Equal(Finder.Core.Models.FileKind.Other, Finder.Core.Models.FileKinds.Of("bez prípony"));
        Assert.Equal(Finder.Core.Models.FileKind.Other, Finder.Core.Models.FileKinds.Of(".gitignore"));
    }
}
