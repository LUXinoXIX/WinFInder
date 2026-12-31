using Finder.Core.Operations;

namespace Finder.Core.Tests;

public class BatchRenameTests
{
    private static readonly string[] Names = { "IMG_001.jpg", "IMG_002.JPG", "Fotky" };
    private static readonly bool[] Dirs = { false, false, true };

    [Fact]
    public void Replace_changes_only_the_name_without_extension()
    {
        var plan = BatchRename.Plan(Names, Dirs, new BatchRenameOptions(BatchRenameMode.Replace) { Find = "img_", ReplaceWith = "Dovolenka " });
        Assert.Equal(new[] { "Dovolenka 001.jpg", "Dovolenka 002.JPG", "Fotky" }, plan);
    }

    [Fact]
    public void Add_puts_text_before_or_after()
    {
        Assert.Equal("IMG_001 kópia.jpg", BatchRename.Plan(Names, Dirs, new BatchRenameOptions(BatchRenameMode.Add) { Text = " kópia" })[0]);
        Assert.Equal("2026 Fotky", BatchRename.Plan(Names, Dirs, new BatchRenameOptions(BatchRenameMode.Add) { Text = "2026 ", After = false })[2]);
    }

    [Fact]
    public void Format_numbers_items_in_order()
    {
        var plan = BatchRename.Plan(Names, Dirs, new BatchRenameOptions(BatchRenameMode.Format) { BaseName = "Leto", StartAt = 5 });
        Assert.Equal(new[] { "Leto 5.jpg", "Leto 6.JPG", "Leto 7" }, plan);

        var counter = BatchRename.Plan(Names, Dirs, new BatchRenameOptions(BatchRenameMode.Format)
            { BaseName = "Leto", NumberStyle = BatchNumberStyle.Counter, NumberAfter = false });
        Assert.Equal("00001 Leto.jpg", counter[0]);
    }

    [Fact]
    public void Validate_finds_duplicates_invalid_and_existing_names()
    {
        Assert.Null(BatchRename.Validate(Names, new[] { "a.jpg", "b.jpg", "c" }, new[] { "IMG_001.jpg", "iné.txt" }));
        Assert.NotNull(BatchRename.Validate(Names, new[] { "a.jpg", "A.jpg", "c" }));
        Assert.NotNull(BatchRename.Validate(Names, new[] { "a?.jpg", "b.jpg", "c" }));
        Assert.NotNull(BatchRename.Validate(Names, new[] { ".jpg", "b.jpg", "c" }));
        Assert.NotNull(BatchRename.Validate(Names, new[] { "iné.txt", "b.jpg", "c" }, new[] { "iné.txt" }));
        // Výmena názvov medzi vybranými položkami nie je kolízia s „ostatnými“.
        Assert.Null(BatchRename.Validate(Names, new[] { "IMG_002.JPG", "IMG_001.jpg", "c" }, Names));
    }

    [Fact]
    public void Regex_replaces_with_groups_and_reports_an_invalid_pattern()
    {
        var options = new BatchRenameOptions(BatchRenameMode.Replace) { Regex = true, Find = @"^img_0*(\d+)$", ReplaceWith = "Foto $1" };
        Assert.Equal("Foto 1.jpg", BatchRename.Plan(Names, Dirs, options)[0]);
        Assert.Null(BatchRename.Problem(options));
        Assert.NotNull(BatchRename.Problem(options with { Find = "(" }));
        Assert.Equal(Names, BatchRename.Plan(Names, Dirs, options with { Find = "(" }));
    }

    [Fact]
    public void Date_goes_first_once_and_the_same_second_gets_a_number()
    {
        var time = new DateTime(2026, 7, 4, 9, 5, 3);
        string[] names = ["a.jpg", "2026-07-04 b.jpg"];
        bool[] files = [false, false];
        var keep = new BatchRenameOptions(BatchRenameMode.Date);
        Assert.Equal(new[] { "2026-07-04 a.jpg", "2026-07-04 b.jpg" }, BatchRename.Plan(names, files, keep, [time, time]));
        Assert.Equal(new[] { "2026-07-04 09.05.03.jpg", "2026-07-04 09.05.03 (2).jpg" }, BatchRename.Plan(names, files, keep with { KeepName = false }, [time, time]));
    }
}
