using Finder.Core.Navigation;
using Xunit;

namespace Finder.Core.Tests;

public class NetworkDevicesTests
{
    [Theory]
    [InlineData("Mac", NetworkDevice.Mac)]
    [InlineData("Janas-MacBook-Pro", NetworkDevice.Mac)]
    [InlineData("iMac.local", NetworkDevice.Mac)]
    [InlineData("nas.local", NetworkDevice.Server)]
    [InlineData("DiskStation", NetworkDevice.Server)]
    [InlineData("SRV-FILE01", NetworkDevice.Server)]
    [InlineData("HP-LaserJet-M404", NetworkDevice.Printer)]
    [InlineData("Samsung-TV", NetworkDevice.Media)]
    [InlineData("iPhone-Jana", NetworkDevice.Phone)]
    [InlineData("DESKTOP-4F2K9LQ", NetworkDevice.Computer)]
    [InlineData("UCTOVNICTVO-PC", NetworkDevice.Computer)]
    [InlineData("Tomas", NetworkDevice.Computer)]
    public void Classifies_by_name(string name, NetworkDevice expected) => Assert.Equal(expected, NetworkDevices.Classify(name));
}
