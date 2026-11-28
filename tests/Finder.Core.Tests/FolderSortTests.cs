using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class FolderSortTests
{
    private const string Downloads = @"C:\Users\Me\Downloads";
    private const string Recent = @"C:\Users\Me\AppData\Roaming\Microsoft\Windows\Recent";
    private static readonly string?[] NewestFirst = { Downloads, null, Recent };

    [Fact]
    public void Recent_default_newest_first() =>
        Assert.Equal(SortChoice.NewestFirst, FolderSort.For(Recent + "\\", new Dictionary<string, string>(), NewestFirst));

    [Fact]
    public void Downloads_default_newest_first() =>
        Assert.Equal(SortChoice.NewestFirst, FolderSort.For(@"c:\users\me\downloads\", new Dictionary<string, string>(), NewestFirst));

    [Fact]
    public void Other_folders_default_by_name() =>
        Assert.Equal(SortChoice.ByName, FolderSort.For(@"C:\Users\Me\Documents", new Dictionary<string, string>(), NewestFirst));

    [Fact]
    public void Remembered_choice_wins_and_default_is_not_stored()
    {
        var saved = new Dictionary<string, string>();
        FolderSort.Remember(saved, @"D:\Fotky", new SortChoice(SortField.Size, true), NewestFirst);
        Assert.Equal(new SortChoice(SortField.Size, true), FolderSort.For(@"d:\fotky\", saved, NewestFirst));

        FolderSort.Remember(saved, @"D:\Fotky", SortChoice.ByName, NewestFirst);
        Assert.Empty(saved);

        FolderSort.Remember(saved, Downloads, SortChoice.ByName, NewestFirst);   // Stiahnuté ručne podľa názvu
        Assert.Equal(SortChoice.ByName, FolderSort.For(Downloads, saved, NewestFirst));
    }

    [Theory]
    [InlineData("Modified|desc", SortField.Modified, true)]
    [InlineData("name|asc", SortField.Name, false)]
    public void Parse(string text, SortField field, bool descending) =>
        Assert.Equal(new SortChoice(field, descending), SortChoice.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Foo|asc")]
    public void Parse_invalid(string? text) => Assert.Null(SortChoice.Parse(text));
}
