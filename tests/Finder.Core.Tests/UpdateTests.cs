using System.Net;
using System.Security.Cryptography;
using System.Text;
using Finder.Core.Updates;
using Xunit;

namespace Finder.Core.Tests;

public sealed class UpdateTests : IDisposable
{
    private const string Feed = "https://example.test/owner/app/releases/download/latest-build";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "finder-update-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData("1.0.10", "1.0.9", true)]
    [InlineData("1.0.9", "1.0.10", false)]
    [InlineData("1.0.57", "1.0.57.0", false)]
    [InlineData("1.1.0", "1.0.99", true)]
    [InlineData("2.0", "1.9.9", true)]
    [InlineData("v1.0.58", "1.0.57", true)]
    [InlineData("1.0.58", "1.0.57+abcdef", true)]
    [InlineData("nie", "1.0.0", false)]
    [InlineData("1.0.1", "", false)]
    public void IsNewer_compares_numbers(string candidate, string current, bool expected) =>
        Assert.Equal(expected, UpdateVersion.IsNewer(candidate, current));

    [Fact]
    public void Display_shows_three_numbers() => Assert.Equal("1.0.57", UpdateVersion.Display("1.0.57.0"));

    [Fact]
    public void Parse_reads_manifest()
    {
        var m = UpdateManifest.Parse($$"""{"version":"1.0.57","file":"FinderForWindows-Setup-1.0.57.exe","sha256":"{{new string('A', 64)}}","size":123}""");
        Assert.NotNull(m);
        Assert.Equal("1.0.57", m.Version);
        Assert.Equal("FinderForWindows-Setup-1.0.57.exe", m.File);
        Assert.Equal(new string('a', 64), m.Sha256);
        Assert.Equal(123, m.Size);
    }

    [Theory]
    [InlineData("""{"version":"1.0.57","file":"..\\evil.exe","sha256":"HASH"}""")]
    [InlineData("""{"version":"1.0.57","file":"C:\\Windows\\x.exe","sha256":"HASH"}""")]
    [InlineData("""{"version":"1.0.57","file":"setup.msi","sha256":"HASH"}""")]
    [InlineData("""{"version":"1.0.57","file":"FinderForWindows-Setup.exe","sha256":"abc"}""")]
    [InlineData("""{"version":"x","file":"FinderForWindows-Setup.exe","sha256":"HASH"}""")]
    [InlineData("""[1,2]""")]
    [InlineData("""<html>""")]
    public void Parse_rejects_bad_manifest(string json) =>
        Assert.Null(UpdateManifest.Parse(json.Replace("HASH", new string('b', 64))));

    [Fact]
    public void ReleasePage_points_to_tag() =>
        Assert.Equal("https://example.test/owner/app/releases/tag/latest-build", UpdateClient.ReleasePage(Feed + "/"));

    [Fact]
    public void IsInstalled_needs_uninstaller_next_to_exe()
    {
        var exe = Path.Combine("C:", "Apps", "Finder", "FinderForWindows.exe");
        var uninstaller = Path.Combine(Path.GetDirectoryName(exe)!, "unins000.exe");
        Assert.True(UpdateInstaller.IsInstalled(exe, p => p == uninstaller));
        Assert.False(UpdateInstaller.IsInstalled(exe, _ => false));
        Assert.False(UpdateInstaller.IsInstalled(null, _ => true));
    }

    [Fact]
    public async Task Check_returns_only_newer_version()
    {
        var setup = Encoding.UTF8.GetBytes("setup");
        using var http = Client(setup, "1.0.60");
        var client = new UpdateClient(http, Feed);
        Assert.Equal("1.0.60", (await client.CheckAsync("1.0.59"))?.Version);
        Assert.Null(await client.CheckAsync("1.0.60"));
        Assert.Null(await client.CheckAsync("1.0.61"));
    }

    [Fact]
    public async Task Check_without_release_returns_null()
    {
        using var http = new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        Assert.Null(await new UpdateClient(http, Feed).CheckAsync("1.0.0"));
    }

    [Fact]
    public async Task Download_verifies_hash_and_removes_old_installers()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "FinderForWindows-Setup-1.0.50.exe"), "old");
        var setup = Encoding.UTF8.GetBytes("new installer bytes");
        using var http = Client(setup, "1.0.60");
        var client = new UpdateClient(http, Feed);
        var manifest = await client.CheckAsync("1.0.59");
        Assert.NotNull(manifest);

        var progress = new List<double>();
        var path = await client.DownloadAsync(manifest, _dir, new SyncProgress(progress.Add));

        Assert.Equal(Path.Combine(_dir, "FinderForWindows-Setup-1.0.60.exe"), path);
        Assert.Equal(setup, File.ReadAllBytes(path));
        Assert.Equal(1.0, progress.Last());
        Assert.Equal([Path.GetFileName(path)], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Download_with_wrong_hash_leaves_nothing()
    {
        var setup = Encoding.UTF8.GetBytes("tampered");
        using var http = Client(setup, "1.0.60", sha: new string('0', 64));
        var client = new UpdateClient(http, Feed);
        var manifest = (await client.CheckAsync("1.0.0"))!;

        await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(manifest, _dir));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Download_reuses_verified_file()
    {
        var setup = Encoding.UTF8.GetBytes("cached");
        var downloads = 0;
        using var http = Client(setup, "1.0.60", onSetup: () => downloads++);
        var client = new UpdateClient(http, Feed);
        var manifest = (await client.CheckAsync("1.0.0"))!;

        await client.DownloadAsync(manifest, _dir);
        await client.DownloadAsync(manifest, _dir);
        Assert.Equal(1, downloads);
    }

    private static HttpClient Client(byte[] setup, string version, string? sha = null, Action? onSetup = null)
    {
        var hash = sha ?? Convert.ToHexStringLower(SHA256.HashData(setup));
        var file = $"FinderForWindows-Setup-{version}.exe";
        return new HttpClient(new Handler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url == $"{Feed}/latest.json")
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"version":"{{version}}","file":"{{file}}","sha256":"{{hash}}","size":{{setup.Length}}}"""),
                };
            if (url == $"{Feed}/{file}")
            {
                onSetup?.Invoke();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(setup) };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    /// <summary>Progress&lt;T&gt; hlási cez SynchronizationContext (neskôr); tu hneď.</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
