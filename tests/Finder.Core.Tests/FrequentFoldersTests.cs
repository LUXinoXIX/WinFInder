using Finder.Core.History;
using Xunit;

namespace Finder.Core.Tests;

public class FrequentFoldersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static HistoryEntry Folder(string path, double daysAgo) =>
        new(Now.AddDays(-daysAgo), HistoryKind.Folder, path, Path.GetFileName(path));

    [Fact]
    public void MoreVisitsRankHigher()
    {
        var history = new[] { Folder(@"C:\A", 1), Folder(@"C:\B", 1), Folder(@"C:\B", 2), Folder(@"c:\b\", 3) };
        Assert.Equal(new[] { @"C:\B", @"C:\A" }, FrequentFolders.Rank(history, Array.Empty<string>(), 10, Now));
    }

    [Fact]
    public void OldVisitsFade()
    {
        var history = new[] { Folder(@"C:\Old", 120), Folder(@"C:\Old", 121), Folder(@"C:\Old", 122), Folder(@"C:\New", 0) };
        Assert.Equal(@"C:\New", FrequentFolders.Rank(history, Array.Empty<string>(), 10, Now)[0]);
    }

    [Fact]
    public void SkipsPinnedFilesAndLimits()
    {
        var history = new List<HistoryEntry>
        {
            Folder(@"C:\Pinned", 0),
            new(Now, HistoryKind.File, @"C:\a.txt", "a.txt"),
        };
        for (var i = 0; i < 12; i++) history.Add(Folder($@"C:\F{i}", i));
        var ranked = FrequentFolders.Rank(history, new[] { @"C:\Pinned\" }, 8, Now);
        Assert.Equal(8, ranked.Count);
        Assert.DoesNotContain(@"C:\Pinned", ranked);
        Assert.DoesNotContain(@"C:\a.txt", ranked);
    }
}
