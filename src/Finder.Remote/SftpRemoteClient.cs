using System.Net.Sockets;
using Finder.Core.Remote;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace Finder.Remote;

/// <summary>SFTP cez SSH.NET.</summary>
internal sealed class SftpRemoteClient : IRemoteClient
{
    private readonly SftpClient _client;
    private readonly IDisposable? _key;

    private SftpRemoteClient(SftpClient client, IDisposable? key)
    {
        _client = client;
        _key = key;
    }

    public string HomeDirectory => _client.WorkingDirectory;

    public static async Task<SftpRemoteClient> ConnectAsync(RemoteAddress address, RemoteCredentials credentials, string? trusted, CancellationToken token)
    {
        PrivateKeyFile? key = null;
        SftpClient? client = null;
        string? rejected = null;
        try
        {
            var methods = new List<AuthenticationMethod>();
            if (credentials.KeyFile is { } file)
            {
                key = LoadKey(file, credentials.Password);
                methods.Add(new PrivateKeyAuthenticationMethod(address.User, key));
            }
            else
            {
                methods.Add(new PasswordAuthenticationMethod(address.User, credentials.Password));
                // Servery, ktoré heslo pýtajú otázkou (časté pri PAM).
                var interactive = new KeyboardInteractiveAuthenticationMethod(address.User);
                interactive.AuthenticationPrompt += (_, e) =>
                {
                    foreach (var prompt in e.Prompts.Where(p => !p.IsEchoed)) prompt.Response = credentials.Password;
                };
                methods.Add(interactive);
            }
            var info = new ConnectionInfo(address.Host, address.Port, address.User, methods.ToArray()) { Timeout = TimeSpan.FromSeconds(15) };
            client = new SftpClient(info) { OperationTimeout = TimeSpan.FromSeconds(30), KeepAliveInterval = TimeSpan.FromSeconds(30) };
            client.HostKeyReceived += (_, e) =>
            {
                var fingerprint = $"{e.HostKeyName} SHA256:{e.FingerPrintSHA256}";
                e.CanTrust = fingerprint == trusted;
                if (!e.CanTrust) rejected = fingerprint;
            };
            await client.ConnectAsync(token).ConfigureAwait(false);
            return new SftpRemoteClient(client, key);
        }
        catch (Exception ex)
        {
            client?.Dispose();
            key?.Dispose();
            if (rejected is not null) throw new RemoteIdentityException(rejected);
            throw ex switch
            {
                SshAuthenticationException => new RemoteAuthenticationException(credentials.KeyFile is null
                    ? T("Server odmietol meno alebo heslo.") : T("Server odmietol tento kľúč."), ex),
                SshException or SocketException or ObjectDisposedException => RemoteClients.Unreachable(address, ex),
                OperationCanceledException when !token.IsCancellationRequested => RemoteClients.Unreachable(address, ex),
                _ => ex,
            };
        }
    }

    private static PrivateKeyFile LoadKey(string file, string passphrase)
    {
        try
        {
            return new PrivateKeyFile(file, passphrase);
        }
        catch (SshPassPhraseNullOrEmptyException ex)
        {
            throw new RemoteAuthenticationException(T("Súkromný kľúč je chránený heslom. Zadajte ho."), ex);
        }
        catch (Exception ex) when (ex is SshException or InvalidOperationException or NotSupportedException or FormatException or IOException or UnauthorizedAccessException
                                       or System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            throw new RemoteAuthenticationException(F("Súkromný kľúč sa nepodarilo načítať: {0}", ex.Message), ex);
        }
    }

    /// <summary>Chyby knižnice ako bežné výnimky súborov, s ktorými Finder vie pracovať.</summary>
    private static async Task<T> Guard<T>(string path, Func<Task<T>> operation)
    {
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

    private static Exception? Translate(string path, Exception ex) => ex switch
    {
        SftpPathNotFoundException => new FileNotFoundException(F("Na serveri neexistuje: {0}", path), ex),
        SftpPermissionDeniedException => new UnauthorizedAccessException(F("Server nedovolil prístup: {0}", path), ex),
        SshConnectionException or SocketException or ObjectDisposedException => new RemoteConnectionException(T("Pripojenie na server sa prerušilo."), ex),
        SshOperationTimeoutException => new RemoteConnectionException(T("Server prestal odpovedať."), ex),
        SshException => new IOException(F("Server odmietol operáciu: {0}", ex.Message), ex),
        _ => null,
    };

    public async Task<bool> PingAsync(CancellationToken token)
    {
        if (!_client.IsConnected) return false;
        try
        {
            await _client.GetAttributesAsync("/", token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is SftpPermissionDeniedException or SftpPathNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is SshException or SocketException or ObjectDisposedException)
        {
            return false;
        }
    }

    public Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token) => Guard<IReadOnlyList<StoreEntry>>(folder, async () =>
    {
        var result = new List<StoreEntry>();
        await foreach (var file in _client.ListDirectoryAsync(folder, token).ConfigureAwait(false))
        {
            if (file.Name is "." or ".." || file.Name.Contains('/')) continue;
            result.Add(await EntryAsync(file.Name, folder.TrimEnd('/') + "/" + file.Name, file.Attributes, token).ConfigureAwait(false));
        }
        return result;
    });

    /// <summary>Pri odkaze údaje cieľa; odkaz do prázdna ostane súborom.</summary>
    private async Task<StoreEntry> EntryAsync(string name, string path, SftpFileAttributes attributes, CancellationToken token)
    {
        var link = attributes.IsSymbolicLink;
        if (link)
        {
            try
            {
                attributes = await _client.GetAttributesAsync(path, token).ConfigureAwait(false);
            }
            catch (SftpPathNotFoundException)
            {
            }
            catch (SftpPermissionDeniedException)
            {
            }
            catch (SftpException)
            {
                // Odkaz v kruhu a pod.
            }
        }
        return new StoreEntry(name, path, attributes.IsDirectory, attributes.IsDirectory ? 0 : attributes.Size,
            new DateTimeOffset(DateTime.SpecifyKind(attributes.LastWriteTimeUtc, DateTimeKind.Utc)), link);
    }

    public Task<StoreEntry?> StatAsync(string path, CancellationToken token) => Guard<StoreEntry?>(path, async () =>
    {
        if (path == "/") return new StoreEntry("/", "/", true, 0, DateTimeOffset.MinValue);
        try
        {
            var file = await _client.GetAsync(path, token).ConfigureAwait(false);
            return await EntryAsync(path[(path.LastIndexOf('/') + 1)..], path, file.Attributes, token).ConfigureAwait(false);
        }
        catch (SftpPathNotFoundException)
        {
            return null;
        }
    });

    public Task CreateDirectoryAsync(string path, CancellationToken token) => Guard(path, () => _client.CreateDirectoryAsync(path, token));

    public Task DownloadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token) => Guard(path, () =>
        _client.DownloadFileAsync(path, target, progress is null ? null : new Relay<DownloadFileProgressReport>(r => progress.Report((long)r.TotalBytesDownloaded)), token));

    public Task UploadAsync(Stream source, string path, IProgress<long>? progress, CancellationToken token) => Guard(path, () =>
        _client.UploadFileAsync(source, path, progress is null ? null : new Relay<UploadFileProgressReport>(r => progress.Report((long)r.TotalBytesUploaded)), token));

    public Task SetModifiedAsync(string path, DateTimeOffset modified, CancellationToken token) =>
        Guard(path, () => Task.Run(() => _client.SetLastWriteTimeUtc(path, modified.UtcDateTime), token));

    public Task RenameAsync(string from, string to, CancellationToken token) => Guard(from, () => _client.RenameFileAsync(from, to, token));

    public Task ReplaceAsync(string temporary, string target, CancellationToken token) => Guard(target, async () =>
    {
        try
        {
            var original = await _client.GetAttributesAsync(target, token).ConfigureAwait(false);
            await Task.Run(() => _client.ChangePermissions(temporary, OctalMode(original)), token).ConfigureAwait(false);
        }
        catch (SftpException)
        {
            // Oprávnenia sa nepodarilo prevziať: súbor sa nahradí s predvolenými.
        }
        try
        {
            await Task.Run(() => _client.RenameFile(temporary, target, isPosix: true), token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is NotSupportedException or SftpException and not SftpPermissionDeniedException)
        {
            // Server bez rozšírenia posix-rename: obyčajné premenovanie existujúci súbor neprepíše.
            await _client.DeleteFileAsync(target, token).ConfigureAwait(false);
            await _client.RenameFileAsync(temporary, target, token).ConfigureAwait(false);
        }
    });

    /// <summary>ChangePermissions berie číslice ako pri príkaze chmod (755), nie bity.</summary>
    private static short OctalMode(SftpFileAttributes a)
    {
        static int Digit(bool read, bool write, bool execute) => (read ? 4 : 0) + (write ? 2 : 0) + (execute ? 1 : 0);
        return (short)(Digit(a.OwnerCanRead, a.OwnerCanWrite, a.OwnerCanExecute) * 100
                       + Digit(a.GroupCanRead, a.GroupCanWrite, a.GroupCanExecute) * 10
                       + Digit(a.OthersCanRead, a.OthersCanWrite, a.OthersCanExecute));
    }

    public Task DeleteFileAsync(string path, CancellationToken token) => Guard(path, () => _client.DeleteFileAsync(path, token));

    public Task DeleteDirectoryAsync(string path, CancellationToken token) => Guard(path, () => _client.DeleteDirectoryAsync(path, token));

    public async ValueTask DisposeAsync() => await Task.Run(() =>
    {
        _client.Dispose();
        _key?.Dispose();
    }).ConfigureAwait(false);
}

/// <summary>IProgress bez prepínania vlákna (Progress&lt;T&gt; by hlásenia preusporiadal).</summary>
internal sealed class Relay<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
