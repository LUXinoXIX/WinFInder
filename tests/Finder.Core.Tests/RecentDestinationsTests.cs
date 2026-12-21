using Finder.Core.Operations;
using Xunit;

namespace Finder.Core.Tests;

public class RecentDestinationsTests
{
    [Fact]
    public void NewestFirstWithoutDuplicates()
    {
        var list = RecentDestinations.Add(new[] { @"C:\A", @"C:\B", @"C:\C" }, @"c:\b\");
        Assert.Equal(new[] { @"c:\b", @"C:\A", @"C:\C" }, list);
    }

    [Fact]
    public void KeepsAtMostMax()
    {
        var list = RecentDestinations.Add(new[] { "1", "2", "3", "4", "5" }, "6");
        Assert.Equal(new[] { "6", "1", "2", "3", "4" }, list);
    }

    [Fact]
    public void EmptyAndDriveRoot()
    {
        Assert.Equal(new[] { @"D:\" }, RecentDestinations.Add(null, @"D:\"));
        Assert.Equal(@"D:\", RecentDestinations.Normalize("D:"));
    }
}
