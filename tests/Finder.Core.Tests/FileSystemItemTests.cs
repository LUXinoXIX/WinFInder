using Finder.Core.Models;
using Xunit;

namespace Finder.Core.Tests;

public class FileSystemItemTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Same_file_after_folder_refresh_is_recognised()
    {
        var a = new FileSystemItem("a.docx", @"C:\Docs\a.docx", false, 100, When);
        var b = new FileSystemItem("a.docx", @"c:\docs\A.docx", false, 100, When);
        Assert.True(FileSystemItem.SameFile(a, b));
    }

    [Fact]
    public void Changed_file_is_not_the_same()
    {
        var a = new FileSystemItem("a.docx", @"C:\Docs\a.docx", false, 100, When);
        Assert.False(FileSystemItem.SameFile(a, a with { Size = 101 }));
        Assert.False(FileSystemItem.SameFile(a, a with { Modified = When.AddSeconds(1) }));
        Assert.False(FileSystemItem.SameFile(a, a with { Cloud = CloudState.OnlineOnly }));
        Assert.False(FileSystemItem.SameFile(a, a with { FullPath = @"C:\Docs\b.docx" }));
        Assert.False(FileSystemItem.SameFile(a, null));
        Assert.False(FileSystemItem.SameFile(a with { IsDirectory = true }, a with { IsDirectory = true }));
    }
}
