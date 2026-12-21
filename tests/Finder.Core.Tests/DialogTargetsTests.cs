using Finder.Core.Integration;
using Xunit;

namespace Finder.Core.Tests;

public class DialogTargetsTests
{
    [Fact]
    public void Groups_in_order_without_duplicates()
    {
        var result = DialogTargets.Build(
            @"C:\Projekty\Finder",
            [@"C:\Projekty\Finder", @"D:\Fotky", null, @"\\enas\nav_objednavky"],
            [@"C:\Users\m\Documents", @"d:\fotky\"],
            [@"C:\Users\m\Downloads", @"C:\Users\m\Documents"],
            _ => true);

        Assert.Equal(
            [
                (DialogTargetGroup.Current, @"C:\Projekty\Finder"),
                (DialogTargetGroup.Tabs, @"D:\Fotky"),
                (DialogTargetGroup.Tabs, @"\\enas\nav_objednavky"),
                (DialogTargetGroup.Pinned, @"C:\Users\m\Documents"),
                (DialogTargetGroup.Frequent, @"C:\Users\m\Downloads"),
            ],
            result.Select(t => (t.Group, t.Path)));
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData(@"C:\Users\m", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData("shell:MyComputerFolder", false)]
    [InlineData(@"C:\Stiahnuté\balik.zip\priečinok", false)]
    [InlineData(@"C:\Stiahnuté\balik.zip", false)]
    [InlineData(@"\\?\C:\x", false)]
    [InlineData("relatívna", false)]
    public void Only_typeable_paths(string path, bool expected) => Assert.Equal(expected, DialogTargets.IsTypeable(path));

    [Fact]
    public void Missing_folders_and_group_limit()
    {
        var many = Enumerable.Range(0, 30).Select(i => $@"C:\p{i}").ToList();
        var result = DialogTargets.Build(@"C:\zmazany", many, [], [], p => p != @"C:\zmazany");
        Assert.DoesNotContain(result, t => t.Group == DialogTargetGroup.Current);
        Assert.Equal(DialogTargets.MaxPerGroup, result.Count);
    }
}
