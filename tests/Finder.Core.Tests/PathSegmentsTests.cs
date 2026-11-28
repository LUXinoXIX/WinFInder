using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class PathSegmentsTests
{
    [Fact]
    public void Split_drive_path_gives_root_and_each_folder()
    {
        var s = PathSegments.Split(@"C:\Users\luky\Documents");
        Assert.Equal(4, s.Count);
        Assert.Equal(("C:", @"C:\"), (s[0].Name, s[0].FullPath));
        Assert.Equal(("Users", @"C:\Users"), (s[1].Name, s[1].FullPath));
        Assert.Equal(("Documents", @"C:\Users\luky\Documents"), (s[3].Name, s[3].FullPath));
    }

    [Fact]
    public void Split_accepts_forward_slashes_and_trailing_slash()
    {
        var s = PathSegments.Split("C:/Users/luky/");
        Assert.Equal(3, s.Count);
        Assert.Equal(@"C:\Users\luky", s[2].FullPath);
    }

    [Fact]
    public void Split_unc_path_uses_server_and_share_as_root()
    {
        var s = PathSegments.Split(@"\\srv\share\a\b");
        Assert.Equal(3, s.Count);
        Assert.Equal(@"\\srv\share", s[0].Name);
        Assert.Equal(@"\\srv\share\", s[0].FullPath);
        Assert.Equal(@"\\srv\share\a\b", s[2].FullPath);
    }

    [Fact]
    public void Split_invalid_path_throws()
    {
        Assert.Throws<ArgumentException>(() => PathSegments.Split("relative\\path"));
    }

    [Fact]
    public void Parent_of_root_is_null_and_of_folder_is_previous_segment()
    {
        Assert.Null(PathSegments.Parent(@"C:\"));
        Assert.Equal(@"C:\Users", PathSegments.Parent(@"C:\Users\luky"));
    }
}
