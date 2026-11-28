using Finder.Core.Sidebar;

namespace Finder.Core.Tests;

public class SidebarListsTests
{
    [Fact]
    public void Apply_uses_saved_order_and_appends_new()
    {
        var result = SidebarLists.Apply(new[] { "C:\\", "D:\\", "E:\\" }, new[] { "e:\\", "C:\\", "X:\\" });
        Assert.Equal(new[] { "E:\\", "C:\\", "D:\\" }, result);
    }

    [Fact]
    public void Apply_without_saved_keeps_order() =>
        Assert.Equal(new[] { "a", "b" }, SidebarLists.Apply(new[] { "a", "b" }, null));

    [Theory]
    [InlineData("a", 3, "b,c,a")]   // na koniec
    [InlineData("c", 0, "c,a,b")]   // na začiatok
    [InlineData("a", 2, "b,a,c")]   // pred „c"
    [InlineData("b", 1, "a,b,c")]   // na rovnaké miesto
    [InlineData("x", 0, "a,b,c")]   // neznáma položka
    public void Move_item(string key, int index, string expected) =>
        Assert.Equal(expected.Split(','), SidebarLists.Move(new[] { "a", "b", "c" }, key, index));

    [Fact]
    public void Insert_adds_and_deduplicates()
    {
        var favs = new[] { @"C:\Users\Me\Desktop", @"C:\Users\Me\Documents" };
        var result = SidebarLists.Insert(favs, new[] { @"D:\Projekty\", @"c:\users\me\desktop" }, 1);
        Assert.Equal(new[] { @"D:\Projekty", @"c:\users\me\desktop", @"C:\Users\Me\Documents" }, result);
    }

    [Fact]
    public void Remove_ignores_case_and_trailing_slash() =>
        Assert.Equal(new[] { "b" }, SidebarLists.Remove(new[] { @"D:\A", "b" }, @"d:\a\"));

    [Theory]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:", @"C:\")]
    [InlineData(@"D:\x\", @"D:\x")]
    [InlineData(@"\\Mac\Home\", @"\\Mac\Home")]
    public void Normalize_paths(string input, string expected) => Assert.Equal(expected, SidebarLists.Normalize(input));
}
