using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using Finder.Core.Remote;
using FluentFTP;
using FluentFTP.Exceptions;

namespace Finder.Remote;

/// <summary>FTP a FTPS cez FluentFTP.</summary>
internal sealed class FtpRemoteClient : IRemoteClient
{
    private const int ImplicitTlsPort = 990;

    private readonly AsyncFtpClient _client;

    private FtpRemoteClient(AsyncFtpClient client, string home)
    {
        _client = client;
        HomeDirectory = home;
    }

    public string HomeDirectory { get; }

    public static async Task<FtpRemoteClient> ConnectAsync(RemoteAddress address, RemoteCredentials credentials, string? trusted, CancellationToken token)
    {
        var anonymous = address.User.Length == 0;
        var client = new AsyncFtpClient(address.Host, anonymous ? "anonymous" : address.User, anonymous ? "anonymous" : credentials.Password, address.Port);
        client.Config.EncryptionMode = address.Protocol == RemoteProtocol.Ftp ? FtpEncryptionMode.None
            : address.Port == ImplicitTlsPort ? FtpEncryptionMode.Implicit : FtpEncryptionMode.Explicit;
        client.Config.ConnectTimeout = client.Config.DataConnectionConnectTimeout = 15_000;
        client.Config.ReadTimeout = client.Config.DataConnectionReadTimeout = 30_000;
        client.Config.TimeConversion = FtpDate.UTC;
        client.Config.RetryAttempts = 1;
        string? rejected = null;
        client.ValidateCertificate += (_, e) =>
        {
            // Certifikát, ktorému dôveruje Windows, netreba potvrdzovať; iný (vlastný certifikát NAS-u) raz podľa odtlačku.
            var fingerprint = "SHA256:" + Convert.ToHexString(SHA256.HashData(e.Certificate.GetRawCertData()));
            e.Accept = e.PolicyErrors == SslPolicyErrors.None || fingerprint == trusted;
            if (!e.Accept) rejected = fingerprint;
        };
        try
        {
            await client.Connect(token).ConfigureAwait(false);
            return new FtpRemoteClient(client, await client.GetWorkingDirectory(token).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            await client.DisposeAsync().ConfigureAwait(false);
            if (rejected is not null) throw new RemoteIdentityException(rejected);
            throw ex switch
            {
                FtpAuthenticationException => new RemoteAuthenticationException(T("Server odmietol meno alebo heslo."), ex),
                FtpSecurityNotAvailableException => new RemoteConnectionException(F("Server {0} nepodporuje šifrované FTP (FTPS).", address.Host), ex),
                OperationCanceledException when token.IsCancellationRequested => ex,
                _ => RemoteClients.Unreachable(address, ex.InnerException is SocketException inner ? inner : ex),
            };
        }
    }

    private static async Task<T> Guard<T>(string path, Func<Task<T>> operation)
    {
        // Riadok navyše v názve by server vykonal ako ďalší príkaz.
        if (path.Any(char.IsControl)) throw new IOException(F("Názov obsahuje znaky, ktoré FTP nedovoľuje: {0}", path));
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception ex) when (Translate(path, ex) is { } translated)
        {
            throw translated;
        }
    }

    private static Task Guard(string path, Func<Task> operation) => Guard(path, async () =>
    {
        await operation().ConfigureAwait(false);
        return true;
    });

    private static Exception? Translate(string path, Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is OperationCanceledException) return null;
            if (e is FtpCommandException command)
            {
                var text = command.Message;
                if (command.CompletionCode is "421" or "425" or "426") return new RemoteConnectionException(F("Server prerušil prenos: {0}", text), ex);
                if (text.Contains("denied", StringComparison.OrdinalIgnoreCase) || text.Contains("permission", StringComparison.OrdinalIgnoreCase)
                    || text.Contains("not permitted", StringComparison.OrdinalIgnoreCase) || command.CompletionCode is "530" or "532")
                    return new UnauthorizedAccessException(F("Server nedovolil prístup: {0}", path), ex);
                if (command.CompletionCode == "550") return new FileNotFoundException(F("Server odmietol operáciu: {0}", $"{path} ({text})"), ex);
                return new IOException(F("Server odmietol operáciu: {0}", text), ex);
            }
        }
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is SocketException or TimeoutException or IOException or ObjectDisposedException or AuthenticationException)
                return new RemoteConnectionException(T("Pripojenie na server sa prerušilo."), ex);
        return ex is FtpException or InvalidOperationException ? new IOException(ex.Message, ex) : null;
    }

    public async Task<bool> PingAsync(CancellationToken token)
    {
        try
        {
            return _client.IsConnected && (await _client.Execute("NOOP", token).ConfigureAwait(false)).Success;
        }
        catch (Exception ex) when (ex is FtpException or IOException or SocketException or TimeoutException or ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
    }

    public Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token) => Guard<IReadOnlyList<StoreEntry>>(folder, async () =>
    {
        // Pracovný priečinok sa nemení: keby ho niekto zmazal, niektoré servery prestanú na spojení odpovedať.
        var items = await _client.GetListing(folder, FtpListOption.AllFiles, token).ConfigureAwait(false);
        // Na výpis neexistujúceho priečinka niektoré servery vrátia prázdny zoznam.
        if (items.Length == 0 && !await _client.DirectoryExists(folder, token).ConfigureAwait(false))
            throw new FileNotFoundException(F("Na serveri neexistuje: {0}", folder));
        var result = new List<StoreEntry>();
        foreach (var item in items)
        {
            if (item.Name is "." or ".." or "" || item.Name.Contains('/')) continue;
            var path = folder.TrimEnd('/') + "/" + item.Name;
            var link = item.Type == FtpObjectType.Link;
            // Výpis nepovie, či odkaz vedie na priečinok: dá sa doň vojsť?
            var directory = item.Type == FtpObjectType.Directory || link && await _client.DirectoryExists(path, token).ConfigureAwait(false);
            result.Add(new StoreEntry(item.Name, path, directory, directory ? 0 : link ? -1 : item.Size, Utc(item.Modified), link));
        }
        return result;
    });

    private static DateTimeOffset Utc(DateTime value) =>
        value.Year < 1980 ? DateTimeOffset.MinValue : new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>FTP nemá spoľahlivý príkaz na údaje o jednej položke, preto sa hľadá vo výpise nadradeného priečinka.</summary>
    public async Task<StoreEntry?> StatAsync(string path, CancellationToken token)
    {
        if (path == "/") return new StoreEntry("/", "/", true, 0, DateTimeOffset.MinValue);
        var slash = path.LastIndexOf('/');
        try
        {
            return (await ListAsync(slash == 0 ? "/" : path[..slash], token).ConfigureAwait(false)).FirstOrDefault(e => e.Path == path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Priamy príkaz: pomocné metódy knižnice pred ním ešte zisťujú, čo na serveri je.</summary>
    private Task CommandAsync(string path, string command, CancellationToken token) => Guard(path, async () =>
    {
        var reply = await _client.Execute(command + " " + path, token).ConfigureAwait(false);
        if (!reply.Success) throw new FtpCommandException(reply);
    });

    public Task CreateDirectoryAsync(string path, CancellationToken token) => CommandAsync(path, "MKD", token);

    public Task DeleteDirectoryAsync(string path, CancellationToken token) => CommandAsync(path, "RMD", token);

    public Task DeleteFileAsync(string path, CancellationToken token) => CommandAsync(path, "DELE", token);

    public Task DownloadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token) => Guard(path, async () =>
    {
        if (!await _client.DownloadStream(target, path, 0, Relay(progress), token).ConfigureAwait(false))
            throw new IOException(T("Súbor sa nepreniesol celý."));
    });

    public Task UploadAsync(Stream source, string path, IProgress<long>? progress, CancellationToken token) => Guard(path, async () =>
    {
        // Prepísať bez kontroly a bez vytvárania priečinkov: o to sa stará FileTransfer.
        if (await _client.UploadStream(source, path, FtpRemoteExists.OverwriteInPlace, false, Relay(progress), token).ConfigureAwait(false) != FtpStatus.Success)
            throw new IOException(T("Súbor sa nepreniesol celý."));
    });

    private static IProgress<FtpProgress>? Relay(IProgress<long>? progress) =>
        progress is null ? null : new Relay<FtpProgress>(p => progress.Report(p.TransferredBytes));

    public Task SetModifiedAsync(string path, DateTimeOffset modified, CancellationToken token) => Guard(path, () =>
        _client.SetModifiedTime(path, modified.UtcDateTime, token));

    public Task RenameAsync(string from, string to, CancellationToken token) => Guard(from + to, async () =>
    {
        var reply = await _client.Execute("RNFR " + from, token).ConfigureAwait(false);
        if (reply.Success) reply = await _client.Execute("RNTO " + to, token).ConfigureAwait(false);
        if (!reply.Success) throw new FtpCommandException(reply);
    });

    public async Task ReplaceAsync(string temporary, string target, CancellationToken token)
    {
        try
        {
            await RenameAsync(temporary, target, token).ConfigureAwait(false);   // väčšina serverov existujúci súbor prepíše
        }
        catch (Exception ex) when (ex is IOException and not RemoteConnectionException or UnauthorizedAccessException)
        {
            await DeleteFileAsync(target, token).ConfigureAwait(false);
            await RenameAsync(temporary, target, token).ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => _client.DisposeAsync();
}
