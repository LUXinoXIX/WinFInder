using System.Net;
using System.Net.Sockets;
using System.Text;
using Finder.Core.Remote;
using Finder.Remote;

namespace Finder.Core.Tests;

public sealed class WebDavTests
{
    private static MemoryStream Xml(string body) => new(Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?>{body}"));

    /// <summary>Tvar odpovede Nextcloudu: cesty zakódované, neznáme vlastnosti v bloku 404.</summary>
    private const string Listing = """
        <d:multistatus xmlns:d="DAV:" xmlns:oc="http://owncloud.org/ns">
          <d:response><d:href>/remote.php/dav/files/ja/</d:href><d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>
          <d:response><d:href>/remote.php/dav/files/ja/Moje%20fotky/</d:href><d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype><d:getlastmodified>Tue, 06 May 2025 07:08:09 GMT</d:getlastmodified></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat><d:propstat><d:prop><d:getcontentlength/></d:prop><d:status>HTTP/1.1 404 Not Found</d:status></d:propstat></d:response>
          <d:response><d:href>https://cloud.sk/remote.php/dav/files/ja/%C3%BA%C4%8Det%20100%25.txt</d:href><d:propstat><d:prop><d:resourcetype/><d:getcontentlength>12</d:getcontentlength></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>
          <d:response><d:href>/remote.php/dav/files/ja/..%2F..%2Fzle.txt</d:href><d:propstat><d:prop><d:resourcetype/></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>
        </d:multistatus>
        """;

    [Fact]
    public async Task Listing_IsParsed()
    {
        var items = await WebDavXml.ParseListAsync(Xml(Listing), "/remote.php/dav/files/ja", default);
        Assert.Equal(2, items.Count);
        Assert.Equal(new StoreEntry("Moje fotky", "/remote.php/dav/files/ja/Moje fotky", true, 0, new DateTimeOffset(2025, 5, 6, 7, 8, 9, TimeSpan.Zero)), items[0]);
        Assert.Equal(("účet 100%.txt", 12L, false), (items[1].Name, items[1].Size, items[1].IsDirectory));
    }

    [Theory]
    [InlineData("<html/>")]
    [InlineData("<d:multistatus xmlns:d=\"DAV:\">")]
    [InlineData("<!DOCTYPE x [<!ENTITY a \"b\">]><d:multistatus xmlns:d=\"DAV:\">&a;</d:multistatus>")]
    public async Task Other_Answers_AreRejected(string body) => await Assert.ThrowsAsync<IOException>(() => WebDavXml.ParseAsync(Xml(body), default));

    [Fact]
    public async Task Partial_Failure_IsFound()
    {
        const string body = "<d:multistatus xmlns:d=\"DAV:\"><d:response><d:href>/a</d:href><d:status>HTTP/1.1 423 Locked</d:status></d:response></d:multistatus>";
        Assert.Equal(423, await WebDavXml.FirstErrorAsync(Xml(body), default));
        Assert.Equal(0, await WebDavXml.FirstErrorAsync(Xml(Listing.Replace("404 Not Found", "200 OK")), default));
    }

    /// <summary>Nextcloud: na „/" je webová stránka s presmerovaním, WebDAV je inde. Plný priečinok sa nesmie zmazať celý.</summary>
    [Fact]
    public async Task Home_IsDiscovered_And_FullFolder_IsNotDeleted()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var server = new HttpListener { AuthenticationSchemes = AuthenticationSchemes.Anonymous };
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        var seen = new List<string>();
        var serving = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext context;
                try
                {
                    context = await server.GetContextAsync();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }
                var (request, response) = (context.Request, context.Response);
                lock (seen) seen.Add(request.HttpMethod + " " + request.RawUrl);
                if (!request.RawUrl!.StartsWith("/remote.php/dav/files/ja/", StringComparison.Ordinal))
                {
                    response.StatusCode = 302;
                    response.RedirectLocation = "/login";
                }
                else if (request.Headers["Authorization"] != "Basic " + Convert.ToBase64String("ja:tajne"u8))
                {
                    response.StatusCode = 401;
                    response.AddHeader("WWW-Authenticate", "Basic realm=\"cloud\"");
                }
                else
                {
                    response.StatusCode = 207;
                    await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(Listing));
                }
                response.Close();
            }
        });

        var address = new RemoteAddress(RemoteProtocol.Dav, "127.0.0.1", port, "ja");
        await Assert.ThrowsAsync<RemoteAuthenticationException>(() => RemoteClients.ConnectAsync(address, new RemoteCredentials("zle"), null, default));
        await using (var client = await RemoteClients.ConnectAsync(address, new RemoteCredentials("tajne"), null, default))
        {
            Assert.Equal("/remote.php/dav/files/ja", client.HomeDirectory);
            Assert.Equal(2, (await client.ListAsync(client.HomeDirectory, default)).Count);
            await Assert.ThrowsAsync<IOException>(() => client.DeleteDirectoryAsync(client.HomeDirectory, default));
            await Assert.ThrowsAsync<IOException>(() => client.DeleteFileAsync(client.HomeDirectory + "/../x", default));
        }
        server.Stop();
        await serving;
        Assert.DoesNotContain(seen, s => s.StartsWith("DELETE", StringComparison.Ordinal) || s.Contains("login"));
    }
}
