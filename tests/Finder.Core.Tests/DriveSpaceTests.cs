using Finder.Core.Models;
using Xunit;

namespace Finder.Core.Tests;

public class DriveSpaceTests
{
    [Fact]
    public void Used_fraction_and_low_space()
    {
        var disk = new DriveSpace(500, 100);
        Assert.Equal(400, disk.Used);
        Assert.Equal(0.8, disk.UsedFraction, 3);
        Assert.False(disk.IsLow);
        Assert.True(new DriveSpace(500, 40).IsLow);
    }

    [Fact]
    public void Odd_values_stay_in_range()
    {
        Assert.Equal(0, new DriveSpace(0, 0).UsedFraction);
        Assert.False(new DriveSpace(0, 0).IsLow);
        Assert.Equal(0, new DriveSpace(100, 150).UsedFraction);
        Assert.Equal(1, new DriveSpace(100, 0).UsedFraction);
    }
}
