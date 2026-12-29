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

public class VirtualPlacesTests
{
    [Theory]
    [InlineData("shell:MyComputerFolder", "Tento počítač")]
    [InlineData("shell:NetworkPlacesFolder", "Sieť")]
    [InlineData("SHELL:RecycleBinFolder", "Kôš")]
    public void Virtual_place_is_single_segment(string path, string title)
    {
        var segments = PathSegments.Split(path);
        Assert.Single(segments);
        Assert.Equal(title, segments[0].Name);
        Assert.Null(PathSegments.Parent(path));
    }

    [Fact]
    public void Network_computer_is_under_network()
    {
        var segments = PathSegments.Split(@"\\Mac");
        Assert.Equal(new[] { "Sieť", "Mac" }, segments.Select(s => s.Name));
        Assert.Equal(VirtualPlaces.Network, PathSegments.Parent(@"\\Mac\"));
    }

    [Fact]
    public void Share_path_unchanged() => Assert.Equal(@"\\Mac\Home", PathSegments.Split(@"\\Mac\Home\Docs")[0].Name);

    [Theory]
    [InlineData(@"\\Mac", true)]
    [InlineData(@"\\Mac\", true)]
    [InlineData(@"\\Mac\Home", false)]
    [InlineData(@"\\?\C:\", false)]
    [InlineData(@"C:\", false)]
    public void Unc_server(string path, bool expected) => Assert.Equal(expected, VirtualPlaces.IsUncServer(path));
}

/// <summary>Linux (WSL): \\wsl.localhost je miesto s distribúciami, nie počítač v sieti.</summary>
public sealed class LinuxPlaceTests
{
    [Theory]
    [InlineData(@"\\wsl.localhost")]
    [InlineData(@"\\WSL.localhost\")]
    [InlineData(@"\\wsl$")]
    [InlineData(@"\\wsl$\")]
    public void Linux_is_single_segment_place(string path)
    {
        var segment = Assert.Single(PathSegments.Split(path));
        Assert.Equal("Linux", segment.Name);
        Assert.True(VirtualPlaces.Is(segment.FullPath, VirtualPlaces.Linux));
        Assert.True(VirtualPlaces.IsVirtual(path));
        Assert.False(VirtualPlaces.IsInLinux(path));
        Assert.Null(PathSegments.Parent(path));
    }

    [Theory]
    [InlineData(@"\\wsl.localhost\Ubuntu\home\martin")]
    [InlineData(@"\\wsl$\Ubuntu\home\martin")]
    [InlineData("//wsl.localhost/Ubuntu/home/martin")]
    public void Distribution_is_under_linux(string path)
    {
        var segments = PathSegments.Split(path);
        Assert.Equal(new[] { "Linux", "Ubuntu", "home", "martin" }, segments.Select(s => s.Name));
        Assert.Equal(@"\\wsl.localhost\Ubuntu\home\martin", segments[^1].FullPath);
        Assert.True(VirtualPlaces.IsInLinux(segments[1].FullPath));
    }

    [Fact]
    public async Task Up_from_distribution_shows_all_distributions()
    {
        var nav = new ColumnNavigator(new FakeFolderProvider()
            .Add(@"\\wsl.localhost\Ubuntu", true)
            .Add(@"\\wsl.localhost\Ubuntu\home", true));
        await nav.OpenAsync(@"\\wsl.localhost\Ubuntu");
        await nav.GoUpAsync();
        Assert.Equal(VirtualPlaces.Linux, nav.CurrentPath);
        Assert.Equal("Ubuntu", Assert.Single(nav.Columns[0].Items).Name);
    }

    [Fact]
    public void Linux_favorite_is_not_a_network_computer() => Assert.Empty(VirtualPlaces.MergeServers(
        Array.Empty<Finder.Core.Models.FileSystemItem>(), new[] { @"\\wsl.localhost\Ubuntu\home", @"\\wsl$\Debian", @"\\wsl.localhost" }));

    [Fact]
    public void Similar_server_name_is_not_linux() => Assert.False(VirtualPlaces.IsInLinux(@"\\wsl.localhost2\x"));
}

public sealed class NetworkServersTests
{
    [Theory]
    [InlineData(@"\\Mac\Home\Fotky", @"\\Mac")]
    [InlineData(@"\\Mac\Home", @"\\Mac")]
    [InlineData(@"\\Mac", @"\\Mac")]
    [InlineData(@"\\Mac\", @"\\Mac")]
    [InlineData(@"C:\Users", null)]
    [InlineData(@"\\?\C:\x", null)]
    public void UncServer(string path, string? expected) =>
        Assert.Equal(expected, Finder.Core.Navigation.VirtualPlaces.UncServer(path));

    [Fact]
    public void MergeServers_AddsServersFromShares_WithoutDuplicates()
    {
        var found = new[] { new Finder.Core.Models.FileSystemItem("NAS", @"\\NAS", true, 0, DateTimeOffset.MinValue) };
        var merged = Finder.Core.Navigation.VirtualPlaces.MergeServers(found,
            new[] { @"\\Mac\Home", @"\\mac\Dropbox", @"\\nas\Video", @"C:\x" });
        Assert.Equal(new[] { @"\\NAS", @"\\Mac" }, merged.Select(i => i.FullPath));
        Assert.Equal("Mac", merged[1].Name);
        Assert.True(merged[1].IsDirectory);
    }
}

public class GoToPathTests
{
    [Fact]
    public void Expand_handles_tilde_slashes_and_quotes()
    {
        Assert.Equal(@"C:\Users\luky", Finder.Core.Navigation.GoToPath.Expand("~", @"C:\Users\luky"));
        Assert.Equal(@"C:\Users\luky\Docs\a", Finder.Core.Navigation.GoToPath.Expand("\"~/Docs/a\"", @"C:\Users\luky\"));
        Assert.Equal(@"D:\x", Finder.Core.Navigation.GoToPath.Expand(" D:/x ", @"C:\Users\luky"));
    }

    [Fact]
    public void Complete_unique_and_common_prefix()
    {
        var children = new[] { "Dokumenty", "Downloads", "Desktop" };
        Assert.Equal(@"C:\u\Desktop\", Finder.Core.Navigation.GoToPath.Complete(@"C:\u\de", children));
        Assert.Equal(@"C:\u\Do", Finder.Core.Navigation.GoToPath.Complete(@"C:\u\d", new[] { "Dokumenty", "Downloads" }));
        Assert.Null(Finder.Core.Navigation.GoToPath.Complete(@"C:\u\Do", new[] { "Dokumenty", "Downloads" }));
        Assert.Null(Finder.Core.Navigation.GoToPath.Complete(@"C:\u\x", children));
    }
}
