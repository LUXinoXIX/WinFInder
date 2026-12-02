using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class DriveGroupsTests
{
    [Theory]
    [InlineData(DriveKind.Fixed, false, DriveGroup.ThisPc)]
    [InlineData(DriveKind.Fixed, true, DriveGroup.Removable)]
    [InlineData(DriveKind.Removable, false, DriveGroup.Removable)]
    [InlineData(DriveKind.CDRom, false, DriveGroup.Removable)]
    [InlineData(DriveKind.Network, false, DriveGroup.Network)]
    public void Drives_go_to_expected_group(DriveKind kind, bool external, DriveGroup expected) =>
        Assert.Equal(expected, DriveGroups.Classify(kind, external));

    [Fact]
    public void Unknown_drives_are_skipped() => Assert.Null(DriveGroups.Classify(DriveKind.NoRootDirectory, false));

    [Theory]
    [InlineData(@"\\Mac\Home\Documents", @"\\Mac\Home")]
    [InlineData(@"\\Mac\Home", @"\\Mac\Home")]
    [InlineData("//nas/data/x", @"\\nas\data")]
    [InlineData(@"C:\Users", null)]
    [InlineData(@"\\?\C:\x", null)]
    [InlineData(@"\\server", null)]
    [InlineData(null, null)]
    public void Unc_share_root(string? path, string? expected) => Assert.Equal(expected, DriveGroups.UncShareRoot(path));

    [Fact]
    public void Share_title_like_explorer() => Assert.Equal(@"Home (\\Mac)", DriveGroups.ShareTitle(@"\\Mac\Home"));

    [Theory]
    [InlineData(@"T:\", @"\\enas.eis.local\nav_objednavky", "nav_objednavky (T:)")]
    [InlineData(@"U:\", @"\\enas.eis.local\nav_faktury\", "nav_faktury (U:)")]
    [InlineData(@"W:\", @"\\Mac\vsetko\Fotky", "Fotky (W:)")]
    [InlineData(@"X:\", null, "Dropbox (X:)")]
    public void Network_drive_title_letter_first_without_server(string root, string? remote, string expected) =>
        Assert.Equal(expected, DriveGroups.NetworkDriveTitle(root, remote, "Dropbox (X:)"));

    [Fact]
    public void Share_name_without_server() => Assert.Equal("Home", DriveGroups.ShareName(@"\\Mac\Home"));

    [Fact]
    public void This_pc_groups_fixed_then_removable_then_network_alphabetically()
    {
        Finder.Core.Models.FileSystemItem D(string name, DriveGroup group) => new(name, name, true, 0, DateTimeOffset.Now, Drive: group);
        var sorted = ItemGroups.SortDrives(new[]
        {
            D("nav_faktury (U:)", DriveGroup.Network), D("USB (E:)", DriveGroup.Removable), D("Windows (C:)", DriveGroup.ThisPc),
            D("Dáta (D:)", DriveGroup.ThisPc), D("nav_objednavky (T:)", DriveGroup.Network),
        });
        Assert.Equal(new[] { "Dáta (D:)", "Windows (C:)", "USB (E:)", "nav_faktury (U:)", "nav_objednavky (T:)" }, sorted.Select(d => d.Name));
        Assert.True(ItemGroups.AreDrives(sorted));
        Assert.Equal(ItemGroups.DriveGroupOf(sorted[0]).Title, ItemGroups.DriveGroupOf(sorted[1]).Title);
    }

    [Fact]
    public void Network_locations_sort_after_network_drives()
    {
        var items = new[]
        {
            new Finder.Core.Models.FileSystemItem("Zdieľané", @"\\nas\zdielane", true, 0, DateTimeOffset.MinValue, Drive: DriveGroup.NetworkLocation),
            new Finder.Core.Models.FileSystemItem("nav (T:)", @"T:\", true, 0, DateTimeOffset.MinValue, Drive: DriveGroup.Network),
            new Finder.Core.Models.FileSystemItem("Windows (C:)", @"C:\", true, 0, DateTimeOffset.MinValue, Drive: DriveGroup.ThisPc),
        };
        var sorted = ItemGroups.SortDrives(items);
        Assert.Equal(new[] { "Windows (C:)", "nav (T:)", "Zdieľané" }, sorted.Select(i => i.Name));
        Assert.NotEqual(ItemGroups.DriveGroupOf(sorted[1]).Title, ItemGroups.DriveGroupOf(sorted[2]).Title);
    }
}
