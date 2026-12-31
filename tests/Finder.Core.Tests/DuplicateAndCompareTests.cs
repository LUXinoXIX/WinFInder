using Finder.Core.Storage;

namespace Finder.Core.Tests;

public sealed class DuplicateAndCompareTests : IDisposable
{
    private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Directory.CreateTempSubdirectory("finder-dup").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Write(string relative, byte[] content, DateTime? modified = null)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        File.SetLastWriteTimeUtc(path, modified ?? Old);
        return path;
    }

    private static byte[] Bytes(int length, byte last = 0)
    {
        var data = new byte[length];
        data[^1] = last;
        return data;
    }

    [Fact]
    public void Finds_same_content_and_ignores_same_size()
    {
        Write("a.txt", [1, 2, 3]);
        Write("sub/kopia.txt", [1, 2, 3]);
        Write("iny.txt", [1, 2, 4]);
        Write("prazdny1.txt", []);
        Write("prazdny2.txt", []);

        var group = Assert.Single(DuplicateFinder.Scan(_root).Groups);
        Assert.Equal(new[] { "a.txt", "kopia.txt" }, group.Files.Select(f => f.Name).Order());
        Assert.Equal(3, group.Wasted);
    }

    [Fact]
    public void Large_files_that_differ_only_at_the_end_are_not_duplicates()
    {
        Write("1.bin", Bytes(200_000, 1));
        Write("2.bin", Bytes(200_000, 2));
        Write("3.bin", Bytes(200_000, 2));

        var group = Assert.Single(DuplicateFinder.Scan(_root).Groups);
        Assert.Equal(new[] { "2.bin", "3.bin" }, group.Files.Select(f => f.Name).Order());
    }

    [Fact]
    public void Excluded_folders_are_skipped()
    {
        Write("a.txt", [1]);
        Write("Windows/a.txt", [1]);
        Assert.Empty(DuplicateFinder.Scan(_root, [Path.Combine(_root, "Windows")]).Groups);
    }

    [Fact]
    public void One_unchanged_file_always_stays()
    {
        var a = Write("a.txt", [1, 2, 3]);
        var b = Write("b.txt", [1, 2, 3]);
        var c = Write("c.txt", [1, 2, 3]);
        var groups = DuplicateFinder.Scan(_root).Groups;

        Assert.Equal(new[] { b, c }, DuplicateFinder.SafeToDelete(groups, new HashSet<string> { b, c }).Order());
        Assert.Empty(DuplicateFinder.SafeToDelete(groups, new HashSet<string> { a, b, c }));

        File.WriteAllText(b, "zmenené");   // zmenená kópia sa nezmaže
        Assert.Equal(new[] { c }, DuplicateFinder.SafeToDelete(groups, new HashSet<string> { b, c }));
        File.Delete(a);                    // originál zmizol: nezmaže sa nič
        Assert.Empty(DuplicateFinder.SafeToDelete(groups, new HashSet<string> { b, c }));
    }

    private CompareResult Compare() => FolderCompare.Compare(Path.Combine(_root, "L"), Path.Combine(_root, "R"));

    [Fact]
    public void Compare_lists_differences_only()
    {
        Write("L/rovnaky.txt", [1]);
        Write("R/rovnaky.txt", [1]);
        Write("L/iny-cas.txt", [1, 2], Old.AddDays(3));
        Write("R/iny-cas.txt", [1, 2]);
        Write("L/novsi.txt", [1, 2, 3], Old.AddDays(1));
        Write("R/novsi.txt", [1]);
        Write("L/sub/starsi.txt", [1]);
        Write("R/sub/starsi.txt", [2], Old.AddDays(1));
        Write("L/len-vlavo/x.txt", [1]);
        Write("R/len-vpravo.txt", [1]);

        var result = Compare();

        Assert.Equal(2, result.Same);
        Assert.Equal(new Dictionary<string, CompareKind>
        {
            ["novsi.txt"] = CompareKind.LeftNewer,
            [Path.Combine("sub", "starsi.txt")] = CompareKind.RightNewer,
            ["len-vlavo"] = CompareKind.OnlyLeft,
            ["len-vpravo.txt"] = CompareKind.OnlyRight,
        }, result.Entries.ToDictionary(e => e.RelativePath, e => e.Kind));
        Assert.True(result.Entries.Single(e => e.RelativePath == "len-vlavo").Left!.IsDirectory);
    }

    [Fact]
    public void Small_time_difference_is_ignored_and_a_file_never_replaces_a_folder()
    {
        Write("L/a.txt", [1]);
        Write("R/a.txt", [2], Old.AddSeconds(1));
        Write("L/b", [1]);
        Write("R/b/x.txt", [1]);

        var entry = Assert.Single(Compare().Entries);
        Assert.Equal(CompareKind.Different, entry.Kind);
        Assert.False(entry.CanCopy(toRight: true));
        Assert.False(entry.CanCopy(toRight: false));
    }

    [Fact]
    public void Newer_file_is_never_overwritten_by_an_older_one()
    {
        Write("L/a.txt", [1, 2], Old.AddDays(1));
        Write("R/a.txt", [1]);
        var entry = Assert.Single(Compare().Entries);
        Assert.True(entry.CanCopy(toRight: true));
        Assert.False(entry.CanCopy(toRight: false));
    }

    [Fact]
    public void Copy_is_offered_only_from_the_side_that_has_the_item()
    {
        Write("L/a.txt", [1]);
        Directory.CreateDirectory(Path.Combine(_root, "R"));
        var entry = Assert.Single(Compare().Entries);
        Assert.True(entry.CanCopy(toRight: true));
        Assert.False(entry.CanCopy(toRight: false));
    }
}
