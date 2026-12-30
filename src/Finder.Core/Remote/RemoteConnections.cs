namespace Finder.Core.Remote;

/// <param name="KeyFile">Súkromný kľúč SSH; <paramref name="Password"/> je potom heslo ku kľúču (môže byť prázdne).</param>
public sealed record RemoteCredentials(string Password, string? KeyFile = null);

/// <summary>Otázky pre používateľa. Volajú sa z ľubovoľného vlákna.</summary>
public interface IRemotePrompts
{
    /// <summary>Heslo alebo kľúč: uložené, inak od používateľa. <paramref name="error"/> = predchádzajúci pokus server odmietol. Null = zrušené.</summary>
    Task<RemoteCredentials?> GetCredentialsAsync(RemoteAddress address, string? error);

    /// <summary>Odtlačok, ktorý používateľ potvrdil naposledy. Null = server je nový.</summary>
    string? TrustedFingerprint(RemoteAddress address);

    /// <summary>Potvrdenie totožnosti servera; <paramref name="previous"/> nie je null, keď sa odtlačok od minula zmenil.</summary>
    Task<bool> ConfirmIdentityAsync(RemoteAddress address, string fingerprint, string? previous);
}

public delegate Task<IRemoteClient> RemoteConnect(RemoteAddress address, RemoteCredentials credentials, string? trustedFingerprint, CancellationToken token);

/// <summary>
/// Pripojenia na servery, spoločné pre všetky okná. Na server vedú najviac tri naraz, takže prenos súborov nezdrží
/// prezeranie priečinkov. Nečinné pripojenie sa pred použitím overí a podľa potreby nahradí novým.
/// </summary>
public sealed class RemoteConnections(RemoteConnect connect, IRemotePrompts prompts, TimeProvider? time = null)
{
    private const int MaxPerServer = 3;
    private static readonly TimeSpan CheckAfter = TimeSpan.FromSeconds(15);

    private sealed class Server
    {
        public readonly Stack<(IRemoteClient Client, DateTimeOffset Used)> Idle = new();
        public readonly SemaphoreSlim Slots = new(MaxPerServer);
        public readonly SemaphoreSlim Connecting = new(1);
        public RemoteCredentials? Credentials;
        public int Generation;   // zvýši sa pri odpojení: rozbehnuté pripojenia sa už do zásoby nevrátia
    }

    private readonly Dictionary<string, Server> _servers = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private Server ServerFor(RemoteAddress address)
    {
        lock (_servers)
        {
            if (!_servers.TryGetValue(address.Key, out var server)) _servers[address.Key] = server = new Server();
            return server;
        }
    }

    public bool IsConnected(RemoteAddress address)
    {
        lock (_servers) return _servers.TryGetValue(address.Key, out var server) && server.Credentials is not null;
    }

    /// <summary>Prihlasovacie údaje z okna pripojenia: použijú sa bez ďalšej otázky.</summary>
    public void SetCredentials(RemoteAddress address, RemoteCredentials credentials) => ServerFor(address).Credentials = credentials;

    public IFileStore StoreFor(RemoteAddress address) => new RemoteStore(this, address);

    public Task<string> HomeDirectoryAsync(RemoteAddress address, CancellationToken token) =>
        RunAsync(address, client => Task.FromResult(client.HomeDirectory), token);

    /// <summary>
    /// Spustí operáciu na voľnom pripojení. <paramref name="token"/> ruší len čakanie na pripojenie; či sa dá zrušiť
    /// samotná operácia, určuje <paramref name="operation"/>.
    /// </summary>
    public async Task<T> RunAsync<T>(RemoteAddress address, Func<IRemoteClient, Task<T>> operation, CancellationToken token)
    {
        var server = ServerFor(address);
        await server.Slots.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var generation = server.Generation;
            var client = await TakeIdleAsync(server).ConfigureAwait(false) ?? await ConnectAsync(server, address, token).ConfigureAwait(false);
            var healthy = false;
            try
            {
                var result = await operation(client).ConfigureAwait(false);
                healthy = true;
                return result;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or FileNotFoundException or DirectoryNotFoundException)
            {
                healthy = true;   // odmietol to server, pripojenie je v poriadku
                throw;
            }
            finally
            {
                if (healthy)
                {
                    lock (server.Idle)
                    {
                        if (healthy = generation == server.Generation) server.Idle.Push((client, _time.GetUtcNow()));
                    }
                }
                if (!healthy) await DisposeQuietlyAsync(client).ConfigureAwait(false);
            }
        }
        finally
        {
            server.Slots.Release();
        }
    }

    public Task RunAsync(RemoteAddress address, Func<IRemoteClient, Task> operation, CancellationToken token) =>
        RunAsync(address, async client =>
        {
            await operation(client).ConfigureAwait(false);
            return true;
        }, token);

    /// <summary>Zavrie pripojenia a zabudne heslo (uložené heslo ostane uložené).</summary>
    public async Task DisconnectAsync(RemoteAddress address)
    {
        Server? server;
        lock (_servers)
        {
            if (!_servers.TryGetValue(address.Key, out server)) return;
        }
        List<IRemoteClient> clients;
        lock (server.Idle)
        {
            server.Generation++;
            server.Credentials = null;
            clients = server.Idle.Select(i => i.Client).ToList();
            server.Idle.Clear();
        }
        foreach (var client in clients) await DisposeQuietlyAsync(client).ConfigureAwait(false);
    }

    private async Task<IRemoteClient?> TakeIdleAsync(Server server)
    {
        while (true)
        {
            (IRemoteClient Client, DateTimeOffset Used) idle;
            lock (server.Idle)
            {
                if (!server.Idle.TryPop(out idle)) return null;
            }
            if (_time.GetUtcNow() - idle.Used < CheckAfter) return idle.Client;
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                if (await idle.Client.PingAsync(limit.Token).ConfigureAwait(false)) return idle.Client;
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidOperationException)
            {
            }
            await DisposeQuietlyAsync(idle.Client).ConfigureAwait(false);
        }
    }

    private async Task<IRemoteClient> ConnectAsync(Server server, RemoteAddress address, CancellationToken token)
    {
        // Pripája sa po jednom, aby sa Finder na heslo ani na odtlačok nepýtal viackrát naraz.
        await server.Connecting.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var credentials = server.Credentials;
            var asked = credentials is null;
            credentials ??= await prompts.GetCredentialsAsync(address, null).ConfigureAwait(false) ?? throw new OperationCanceledException();
            string? accepted = null;
            while (true)
            {
                try
                {
                    var client = await connect(address, credentials, accepted ?? prompts.TrustedFingerprint(address), token).ConfigureAwait(false);
                    server.Credentials = credentials;
                    return client;
                }
                catch (RemoteIdentityException ex) when (ex.Fingerprint != accepted)
                {
                    if (!await prompts.ConfirmIdentityAsync(address, ex.Fingerprint, prompts.TrustedFingerprint(address)).ConfigureAwait(false))
                    {
                        server.Credentials = null;
                        throw new OperationCanceledException();
                    }
                    accepted = ex.Fingerprint;
                }
                catch (RemoteAuthenticationException ex)
                {
                    server.Credentials = null;
                    credentials = await prompts.GetCredentialsAsync(address, ex.Message).ConfigureAwait(false) ?? throw new OperationCanceledException();
                }
                catch when (asked)
                {
                    server.Credentials = null;
                    throw;
                }
            }
        }
        finally
        {
            server.Connecting.Release();
        }
    }

    private static async Task DisposeQuietlyAsync(IRemoteClient client)
    {
        try
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Pripojenie sa zahadzuje: chyba pri odhlásení nikoho nezaujíma.
        }
    }
}
