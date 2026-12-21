using Finder.Core.Integration;
using Xunit;

namespace Finder.Core.Tests;

public class CloudLocationsTests
{
    [Theory]
    [InlineData("OneDrive!S-1-5-21-1!Personal|abc", CloudService.OneDrive)]
    [InlineData("OneDrive!S-1-5-21-1!Business1|abc", CloudService.OneDriveBusiness)]
    [InlineData("Dropbox!S-1-5-21-1!12345", CloudService.Dropbox)]
    [InlineData("GoogleDriveFS!S-1-5-21-1!x", CloudService.GoogleDrive)]
    [InlineData("iCloudDrive!S-1-5-21-1!x", CloudService.ICloud)]
    [InlineData("SynologyDrive!S-1-5-21-1!x", CloudService.SynologyDrive)]
    [InlineData("Box!S-1-5-21-1!x", CloudService.Box)]
    [InlineData("ProtonDrive!S-1-5-21-1!x", CloudService.ProtonDrive)]
    [InlineData("Nextcloud!S-1-5-21-1!x", CloudService.Nextcloud)]
    [InlineData("MEGA", CloudService.Mega)]
    [InlineData("Sync", CloudService.Sync)]
    [InlineData("NiecoIne!S-1-5-21-1!x", CloudService.Other)]
    public void Classifies_providers(string id, CloudService expected) => Assert.Equal(expected, CloudLocations.Classify(id));

    [Fact]
    public void Sync_root_user_is_second_part() =>
        Assert.Equal("S-1-5-21-1", CloudLocations.SyncRootUser("OneDrive!S-1-5-21-1!Personal|abc"));

    [Fact]
    public void Dropbox_info_json_personal_and_business()
    {
        var json = """{"personal":{"path":"C:\\Users\\m\\Dropbox","host":1},"business":{"path":"C:\\Users\\m\\Dropbox (Firma)","team_name":"Firma"}}""";
        var paths = CloudLocations.DropboxPaths(json);
        Assert.Equal([("Dropbox", @"C:\Users\m\Dropbox"), ("Dropbox – Firma", @"C:\Users\m\Dropbox (Firma)")], paths);
        Assert.Empty(CloudLocations.DropboxPaths("nezmysel"));
    }

    [Fact]
    public void Nextcloud_config_local_paths()
    {
        var cfg = "[Accounts]\n0\\Folders\\1\\localPath=C:/Users/m/Nextcloud/\n0\\Folders\\1\\targetPath=/\n1\\Folders\\2\\localPath=D:/Praca/\n";
        Assert.Equal([@"C:\Users\m\Nextcloud", @"D:\Praca"], CloudLocations.ClientConfigPaths(cfg));
    }

    [Fact]
    public void Merge_dedupes_and_puts_onedrive_first()
    {
        var merged = CloudLocations.Merge(
        [
            new(CloudService.SynologyDrive, "Synology Drive", @"C:\Users\m\SynologyDrive"),
            new(CloudService.Dropbox, "Dropbox", @"C:\Users\m\Dropbox"),
            new(CloudService.OneDriveBusiness, "OneDrive – Firma", @"C:\Users\m\OneDrive - Firma"),
            new(CloudService.Other, "Dropbox", @"C:\Users\m\Dropbox\"),
            new(CloudService.OneDrive, "OneDrive", @"C:\Users\m\OneDrive"),
        ]);
        Assert.Equal(["OneDrive", "OneDrive – Firma", "Dropbox", "Synology Drive"], merged.Select(m => m.Title));
    }

    [Fact]
    public void OneDrive_business_title_has_organization()
    {
        Assert.Equal("OneDrive – EIS s.r.o.", CloudLocations.OneDriveTitle(true, "EIS s.r.o."));
        Assert.Equal("OneDrive", CloudLocations.OneDriveTitle(false, "x"));
    }
}
