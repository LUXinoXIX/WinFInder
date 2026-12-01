using Finder.Core.Archives;
using Xunit;

namespace Finder.Core.Tests;

public class MarkOfTheWebTests
{
    [Fact]
    public void Internet_zone_is_propagated_with_referrer_and_host()
    {
        var zone = "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://github.com/\r\nHostUrl=https://example.com/a.zip\r\n";
        var result = MarkOfTheWeb.ForExtracted(zone, @"C:\Users\m\Downloads\a.zip");
        Assert.NotNull(result);
        Assert.Contains("ZoneId=3", result);
        Assert.Contains(@"ReferrerUrl=C:\Users\m\Downloads\a.zip", result);
        Assert.Contains("HostUrl=https://example.com/a.zip", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("[ZoneTransfer]\nZoneId=1")]
    [InlineData("[ZoneTransfer]\nZoneId=2")]
    [InlineData("nezmysel")]
    public void Local_and_intranet_are_not_marked(string? zone) =>
        Assert.Null(MarkOfTheWeb.ForExtracted(zone, @"C:\a.zip"));

    [Fact]
    public void Restricted_zone_is_kept() =>
        Assert.Contains("ZoneId=4", MarkOfTheWeb.ForExtracted("[ZoneTransfer]\nZoneId=4\n", @"C:\a.zip"));
}
