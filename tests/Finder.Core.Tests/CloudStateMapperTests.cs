using Finder.Core.Cloud;
using Finder.Core.Models;

namespace Finder.Core.Tests;

public class CloudStateMapperTests
{
    [Theory]
    [InlineData(0, CloudState.None)]
    [InlineData(0x00400000, CloudState.OnlineOnly)]
    [InlineData(0x00040000, CloudState.OnlineOnly)]
    [InlineData(0x00080000, CloudState.AlwaysKeep)]
    [InlineData(0x00100000, CloudState.AvailableLocally)]
    [InlineData(0x00080000 | 0x00400000, CloudState.OnlineOnly)]
    public void Maps_attributes_to_cloud_state(int attributes, CloudState expected)
    {
        Assert.Equal(expected, CloudStateMapper.FromAttributes(attributes));
    }
}
