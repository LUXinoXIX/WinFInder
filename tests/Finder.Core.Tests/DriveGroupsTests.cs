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
    [InlineData(@"T:\", @"\\enas.eis.local\nav_objednavky", "(T:) nav_objednavky")]
    [InlineData(@"U:\", @"\\enas.eis.local\nav_faktury\", "(U:) nav_faktury")]
    [InlineData(@"W:\", @"\\Mac\vsetko\Fotky", "(W:) Fotky")]
    [InlineData(@"X:\", null, "Dropbox (X:)")]
    public void Network_drive_title_letter_first_without_server(string root, string? remote, string expected) =>
        Assert.Equal(expected, DriveGroups.NetworkDriveTitle(root, remote, "Dropbox (X:)"));

    [Fact]
    public void Share_name_without_server() => Assert.Equal("Home", DriveGroups.ShareName(@"\\Mac\Home"));
}
