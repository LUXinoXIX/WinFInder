using Finder.Core.Navigation;
using Finder.Core.Operations;
using Finder.Core.Remote;

namespace Finder.Core.Tests;

public sealed class RemotePathTests
{
    [Theory]
    [InlineData("sftp://meno@Server.sk/home/a b", @"sftp:\meno@server.sk\home\a b", "sftp://meno@server.sk/home/a b")]
    [InlineData("SFTP://meno@server:22/", @"sftp:\meno@server", "sftp://meno@server/")]
    [InlineData("ftp://server:2121/x/", @"ftp:\server:2121\x", "ftp://server:2121/x")]
    [InlineData("ftps://ja@firma.sk@server/x", @"ftps:\ja@firma.sk@server\x", "ftps://ja@firma.sk@server/x")]
    [InlineData("sftp://a@[fe80::1]:2222/x", @"sftp:\a@[fe80::1]:2222\x", "sftp://a@[fe80::1]:2222/x")]
    [InlineData("davs://ja@cloud.sk:443/x", @"davs:\ja@cloud.sk\x", "davs://ja@cloud.sk/x")]
    [InlineData("dav://nas:5005/x", @"dav:\nas:5005\x", "dav://nas:5005/x")]
    [InlineData(@"sftp:\\meno@server\x", @"sftp:\meno@server\x", "sftp://meno@server/x")]
    public void Normalize_And_Display(string input, string path, string display)
    {
        Assert.Equal(path, RemotePath.Normalize(input));
        Assert.Equal(path, RemotePath.Normalize(path));
        Assert.Equal(display, RemotePath.Display(path));
        Assert.Equal(path, GoToPath.Expand(input, @"C:\Users\x"));
    }

    [Theory]
    [InlineData("https://cloud.sk/remote.php/dav/files/ja/Moje%20veci/?x=1", "davs://cloud.sk/remote.php/dav/files/ja/Moje veci/")]
    [InlineData("http://nas:5005", "dav://nas:5005")]
    [InlineData("sftp://a@server/x%20y", "sftp://a@server/x%20y")]
    public void WebAddress_BecomesWebDav(string text, string expected) => Assert.Equal(expected, RemotePath.FromWebAddress(text));

    [Fact]
    public void Password_InUrl_IsDropped() => Assert.Equal(@"sftp:\meno@server\x", RemotePath.Normalize("sftp://meno:tajne@server/x"));

    [Theory]
    [InlineData("sftp://")]
    [InlineData("sftp://a@server:99999/")]
    [InlineData("sftp://a@ser ver/")]
    [InlineData("ftp://a%0D%0ADELE x@server/")]
    [InlineData(@"C:\ftp\x")]
    [InlineData("ftpx://server")]
    public void Invalid_IsNotParsed(string input) => Assert.Null(RemotePath.Parse(input));

    [Fact]
    public void User_WithDomain_RoundTrips()
    {
        var address = new RemoteAddress(RemoteProtocol.Sftp, "server", 22, @"FIRMA\ján");
        Assert.Equal(address, RemotePath.Parse(address.Key)!.Value.Address);
        Assert.Equal(address, RemotePath.Parse(address.Url + "/x")!.Value.Address);
    }

    [Fact]
    public void Backslash_InServerName_StaysInName()
    {
        var address = new RemoteAddress(RemoteProtocol.Sftp, "server", 22, "a");
        var path = RemotePath.Combine(address.Key, @"a\b");
        Assert.Equal(2, PathSegments.Split(path).Count);
        Assert.Equal(@"/a\b", RemotePath.Parse(path)!.Value.ServerPath);
    }

    [Fact]
    public void Segments_AndParent()
    {
        var segments = PathSegments.Split(@"sftp:\a@server\home\x");
        Assert.Equal(new[] { "server", "home", "x" }, segments.Select(s => s.Name));
        Assert.Equal(@"sftp:\a@server", segments[0].FullPath);
        Assert.Equal(@"sftp:\a@server\home", PathSegments.Parent(@"sftp:\a@server\home\x"));
        Assert.Equal(@"sftp:\a@server", PathSegments.Parent(@"sftp:\a@server\home"));
        Assert.Null(PathSegments.Parent(@"sftp:\a@server"));
    }

    /// <summary>Windows v Path.GetDirectoryName spája viac „\" za sebou: tvar cesty to musí prežiť (beží aj v CI na Windowse).</summary>
    [Fact]
    public void PathHelpers_KeepTheForm()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(@"sftp:\a@server\home", Path.GetDirectoryName(@"sftp:\a@server\home\x.txt"));
        Assert.Equal("x.txt", Path.GetFileName(@"sftp:\a@server\home\x.txt"));
        Assert.Equal(@"sftp:\a@server\x", Path.Combine(@"sftp:\a@server", "x"));
    }

    [Theory]
    [InlineData("a.txt", "a.txt")]
    [InlineData("..", "__")]
    [InlineData(@"..\..\x", ".._.._x")]
    [InlineData("a:b?.txt", "a_b_.txt")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("com1.log", "_com1.log")]
    [InlineData("bodka.", "bodka_")]
    [InlineData("medzera ", "medzera_")]
    [InlineData(".bashrc", ".bashrc")]
    public void LocalName_IsSafeOnWindows(string server, string local) => Assert.Equal(local, RemotePath.LocalName(server));

    [Theory]
    [InlineData(@"C:\a.txt", @"sftp:\a@s\x", false, false, false, DropAction.Copy)]
    [InlineData(@"sftp:\a@s\y\a.txt", @"C:\x", false, false, false, DropAction.Copy)]
    [InlineData(@"sftp:\a@s\y\a.txt", @"sftp:\a@s\x", false, false, false, DropAction.Move)]
    [InlineData(@"sftp:\a@s\y\a.txt", @"sftp:\b@s\x", false, false, false, DropAction.Copy)]
    [InlineData(@"C:\a.txt", @"sftp:\a@s\x", false, true, false, DropAction.Move)]
    [InlineData(@"C:\a.txt", @"sftp:\a@s\x", false, false, true, DropAction.None)]
    [InlineData(@"sftp:\a@s\x", @"sftp:\a@s\x\y", false, false, false, DropAction.None)]
    public void Drop_OnServer(string source, string target, bool ctrl, bool shift, bool alt, DropAction expected) =>
        Assert.Equal(expected, DropRules.Decide(new[] { source }, target, ctrl, shift, alt));

    [Theory]
    [InlineData("192.168.1.5", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("nas", false)]
    [InlineData("nas.local", false)]
    [InlineData("example.com", true)]
    [InlineData("8.8.8.8", true)]
    public void MarkOfTheWeb_OnlyFromInternet(string host, bool marked) =>
        Assert.Equal(marked, LocalFileStore.ZoneFor(new RemoteAddress(RemoteProtocol.Sftp, host, 22, "a")) is not null);
}
