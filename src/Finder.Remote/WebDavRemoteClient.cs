using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text;
using Finder.Core.Remote;

namespace Finder.Remote;

/// <summary>WebDAV cez HTTP(S): Nextcloud, ownCloud, NAS, Apache, IIS. Spojenia drží HttpClient, server nemá prihlásenú reláciu.</summary>
internal sealed class WebDavRemoteClient : IRemoteClient
{
    private static readonly HttpMethod PropFind = new("PROPFIND"), PropPatch = new("PROPPATCH"), MkCol = new("MKCOL"), Move = new("MOVE");
    private static readonly TimeSpan ReplyLimit = TimeSpan.FromSeconds(60);
    /// <summary>Prenos bez jediného bajtu; server po nahratí veľkého súboru chvíľu mlčí, kým ho uloží.</summary>
    private static readonly TimeSpan TransferLimit = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly RemoteAddress _address;
    private readonly string _origin;

    private WebDavRemoteClient(RemoteAddress address, HttpClient http, string origin) => (_address, _http, _origin) = (address, http, origin);

    public string HomeDirectory { get; private set; } = "/";

    public static async Task<WebDavRemoteClient> ConnectAsync(RemoteAddress address, RemoteCredentials credentials, string? trusted, CancellationToken token)
    {
        var secure = address.Protocol == RemoteProtocol.Davs;
        var origin = $"{(secure ? "https" : "http")}://{(address.Host.Contains(':') ? $"[{address.Host}]" : address.Host)}:{address.Port}";
        string? rejected = null;
        var handler = new SocketsHttpHandler
        {
            // Presmerovanie by mohlo heslo alebo súbor poslať na iný server.
            AllowAutoRedirect = false,
            PreAuthenticate = true,
            UseCookies = true,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            Credentials = address.User.Length == 0 ? null : new NetworkCredential(address.User, credentials.Password),
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
        {
            // Certifikát, ktorému dôveruje Windows, netreba potvrdzovať; iný (vlastný certifikát NAS-u) raz podľa odtlačku.
            if (errors == SslPolicyErrors.None) return true;
            if (certificate is null) return false;
            var fingerprint = "SHA256:" + Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
            if (fingerprint == trusted) return true;
            rejected = fingerprint;
            return false;
        };
        var client = new WebDavRemoteClient(address, new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan }, origin);
        try
        {
            await client.FindHomeAsync(token).ConfigureAwait(false);
            return client;
        }
        catch (Exception ex)
        {
            await client.DisposeAsync().ConfigureAwait(false);
            if (rejected is not null) throw new RemoteIdentityException(rejected);
            throw ex is RemoteConnectionException { InnerException: { } inner } ? RemoteClients.Unreachable(address, inner) : ex;
        }
    }

    /// <summary>
    /// WebDAV býva v podpriečinku: vyskúša obvyklé miesta (Nextcloud a ownCloud ich majú pevné) a overí na nich aj heslo.
    /// Keď nič nenájde, priečinok musí napísať používateľ.
    /// </summary>
    private async Task FindHomeAsync(CancellationToken token)
    {
        string[] candidates = ["/", "/remote.php/dav/files/" + _address.User, "/remote.php/webdav", "/webdav", "/dav"];
        foreach (var candidate in candidates)
        {
            if (candidate.EndsWith('/') && candidate != "/") continue;   // bez mena
            using var response = await SendAsync(() => Request(PropFind, candidate, true, WebDavXml.PropFind, "0"), token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw Failure(candidate, response);
            if (response.StatusCode != HttpStatusCode.MultiStatus) continue;
            HomeDirectory = candidate;
            return;
        }
    }

    // ---- požiadavky

    private Uri Address(string path, bool folder)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        // „..“ by adresa HTTP vyhodnotila a operácia by zasiahla iný priečinok.
        if (parts.Any(p => p is "." or "..")) throw new IOException(T("Neplatná adresa servera."));
        var text = "/" + string.Join('/', parts.Select(Uri.EscapeDataString));
        return new Uri(_origin + (folder && text != "/" ? text + "/" : text));
    }

    private HttpRequestMessage Request(HttpMethod method, string path, bool folder, string? xml = null, string? depth = null)
    {
        var request = new HttpRequestMessage(method, Address(path, folder));
        if (depth is not null) request.Headers.Add("Depth", depth);
        if (xml is not null) request.Content = new StringContent(xml, Encoding.UTF8, "application/xml");
        return request;
    }

    /// <summary>Odošle a vráti odpoveď s akýmkoľvek stavom; chyby siete preloží.</summary>
    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> create, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(ReplyLimit);
        return await Guard(async () =>
        {
            using var request = create();
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, limit.Token).ConfigureAwait(false);
            return response;
        }, token).ConfigureAwait(false);
    }

    private async Task<TResult> Guard<TResult>(Func<Task<TResult>> operation, CancellationToken token)
    {
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
        {
            throw new RemoteConnectionException(F("Server {0} neodpovedá.", _address.Host), ex);
        }
        catch (HttpRequestException ex)
        {
            throw new RemoteConnectionException(T("Pripojenie na server sa prerušilo."), ex.InnerException ?? ex);
        }
        catch (HttpIOException ex)
        {
            throw new RemoteConnectionException(T("Pripojenie na server sa prerušilo."), ex);
        }
    }

    private static Exception Failure(string path, HttpResponseMessage response) => Failure(path, (int)response.StatusCode, response.ReasonPhrase);

    private static Exception Failure(string path, int status, string? reason) => status switch
    {
        401 => new RemoteAuthenticationException(T("Server odmietol meno alebo heslo.")),
        403 => new UnauthorizedAccessException(F("Server nedovolil prístup: {0}", path)),
        404 or 410 => new FileNotFoundException(F("Na serveri neexistuje: {0}", path)),
        423 => new IOException(F("Súbor na serveri práve používa niekto iný: {0}", path)),
        507 => new IOException(T("Na serveri nie je dosť miesta.")),
        _ => new IOException(F("Server odmietol operáciu: {0}", $"{path} ({status} {reason})".Replace(" )", ")"))),
    };

    /// <summary>Zmena na serveri. Stav 207 znamená, že niečo z nej neprešlo.</summary>
    private async Task ChangeAsync(string path, Func<HttpRequestMessage> create, CancellationToken token)
    {
        using var response = await SendAsync(create, token).ConfigureAwait(false);
        await CheckAsync(path, response, token).ConfigureAwait(false);
    }

    private static async Task CheckAsync(string path, HttpResponseMessage response, CancellationToken token)
    {
        if (response.StatusCode == HttpStatusCode.MultiStatus)
        {
            var error = await WebDavXml.FirstErrorAsync(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false), token).ConfigureAwait(false);
            if (error != 0) throw Failure(path, error, null);
        }
        else if (!response.IsSuccessStatusCode) throw Failure(path, response);
    }

    // ---- operácie

    public Task<bool> PingAsync(CancellationToken token) => Task.FromResult(true);   // každá požiadavka je samostatná

    public async Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token)
    {
        using var response = await SendAsync(() => Request(PropFind, folder, true, WebDavXml.PropFind, "1"), token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.MultiStatus)
            throw (int)response.StatusCode is 401 or 403 or 404 or 410 ? Failure(folder, response)
                : new IOException(F("V tomto priečinku server neponúka WebDAV: {0}", folder));
        return await WebDavXml.ParseListAsync(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false), folder, token).ConfigureAwait(false);
    }

    public async Task<StoreEntry?> StatAsync(string path, CancellationToken token)
    {
        if (path == "/") return new StoreEntry("/", "/", true, 0, DateTimeOffset.MinValue);
        foreach (var folder in new[] { false, true })
        {
            using var response = await SendAsync(() => Request(PropFind, path, folder, WebDavXml.PropFind, "0"), token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return null;
            if (!folder && (int)response.StatusCode is >= 300 and < 400) continue;   // priečinok chce lomku na konci
            if (response.StatusCode != HttpStatusCode.MultiStatus) throw Failure(path, response);
            var found = (await WebDavXml.ParseAsync(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false), token).ConfigureAwait(false)).FirstOrDefault();
            return found is null ? null : found with { Name = path[(path.LastIndexOf('/') + 1)..], Path = path };
        }
        return null;
    }

    public Task CreateDirectoryAsync(string path, CancellationToken token) => ChangeAsync(path, () => Request(MkCol, path, true), token);

    public Task DeleteFileAsync(string path, CancellationToken token) => ChangeAsync(path, () => Request(HttpMethod.Delete, path, false), token);

    /// <summary>DELETE zmaže priečinok aj s obsahom, preto sa najprv overí, že je prázdny.</summary>
    public async Task DeleteDirectoryAsync(string path, CancellationToken token)
    {
        if ((await ListAsync(path, token).ConfigureAwait(false)).Count > 0) throw new IOException(F("Priečinok na serveri nie je prázdny: {0}", path));
        await ChangeAsync(path, () => Request(HttpMethod.Delete, path, true), token).ConfigureAwait(false);
    }

    public async Task DownloadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TransferLimit);
        await Guard(async () =>
        {
            using var request = Request(HttpMethod.Get, path, false);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) throw Failure(path, response);
            await using var source = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            var buffer = new byte[128 * 1024];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, limit.Token).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                limit.CancelAfter(TransferLimit);
                done += read;
                progress?.Report(done);
            }
            if (response.Content.Headers.ContentLength is { } expected && expected != done) throw new IOException(T("Súbor sa nepreniesol celý."));
            return true;
        }, token).ConfigureAwait(false);
    }

    public async Task UploadAsync(Stream source, string path, IProgress<long>? progress, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TransferLimit);
        await Guard(async () =>
        {
            using var request = Request(HttpMethod.Put, path, false);
            request.Content = new UploadContent(source, sent =>
            {
                limit.CancelAfter(TransferLimit);
                progress?.Report(sent);
            });
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var response = await _http.SendAsync(request, limit.Token).ConfigureAwait(false);
            await CheckAsync(path, response, token).ConfigureAwait(false);
            return true;
        }, token).ConfigureAwait(false);
    }

    /// <summary>Obsah súboru s hlásením postupu. Server si môže vypýtať heslo až po ňom, vtedy sa pošle znova od začiatku.</summary>
    private sealed class UploadContent(Stream source, Action<long> sent) : HttpContent
    {
        private readonly long _start = source.CanSeek ? source.Position : 0;
        private bool _used;

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, default);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken token)
        {
            if (_used)
            {
                if (!source.CanSeek) throw new IOException(T("Súbor sa nepreniesol celý."));
                source.Position = _start;
            }
            _used = true;
            var buffer = new byte[128 * 1024];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                sent(done += read);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = source.CanSeek ? source.Length - _start : 0;
            return source.CanSeek;
        }
    }

    public Task SetModifiedAsync(string path, DateTimeOffset modified, CancellationToken token) =>
        ChangeAsync(path, () => Request(PropPatch, path, false, WebDavXml.SetModified(modified)), token);

    public Task RenameAsync(string from, string to, CancellationToken token) => MoveAsync(from, to, false, token);

    public Task ReplaceAsync(string temporary, string target, CancellationToken token) => MoveAsync(temporary, target, true, token);

    private async Task MoveAsync(string from, string to, bool overwrite, CancellationToken token)
    {
        foreach (var folder in new[] { false, true })
        {
            using var response = await SendAsync(() =>
            {
                var request = Request(Move, from, folder);
                request.Headers.Add("Destination", Address(to, folder).AbsoluteUri);
                request.Headers.Add("Overwrite", overwrite ? "T" : "F");
                return request;
            }, token).ConfigureAwait(false);
            if (!folder && (int)response.StatusCode is >= 300 and < 400) continue;   // priečinok chce lomku na konci
            if (response.StatusCode == HttpStatusCode.PreconditionFailed) throw new IOException(F("Na serveri už existuje: {0}", to));
            await CheckAsync(from, response, token).ConfigureAwait(false);
            return;
        }
    }

    public ValueTask DisposeAsync()
    {
        _http.Dispose();
        return ValueTask.CompletedTask;
    }
}
