namespace Finder.Core.Remote;

/// <summary>Súbory na jednom serveri cez <see cref="RemoteConnections"/>. Cesty majú tvar servera (<c>/priečinok/súbor</c>).</summary>
public sealed class RemoteStore(RemoteConnections connections, RemoteAddress address) : IFileStore
{
    public RemoteAddress Address => address;

    public StringComparer NameComparer => StringComparer.Ordinal;

    public string Combine(string folder, string name) => folder.TrimEnd('/') + "/" + name;

    /// <summary>
    /// Výpis sa na serveri vždy dokončí (rýchle preklikávanie stĺpcami by inak pripojenie zakaždým zahodilo);
    /// volajúci sa pri zrušení uvoľní hneď.
    /// </summary>
    public Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token) =>
        connections.RunAsync(address, client => client.ListAsync(folder, CancellationToken.None), token).WaitAsync(token);

    public Task<StoreEntry?> StatAsync(string path, CancellationToken token) =>
        connections.RunAsync(address, client => client.StatAsync(path, CancellationToken.None), token).WaitAsync(token);

    public Task CreateDirectoryAsync(string path, CancellationToken token) =>
        connections.RunAsync(address, client => client.CreateDirectoryAsync(path, token), token);

    public Task ReadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token) =>
        connections.RunAsync(address, client => client.DownloadAsync(path, target, progress, token), token);

    public Task RenameAsync(string from, string to, CancellationToken token) =>
        connections.RunAsync(address, client => client.RenameAsync(from, to, token), token);

    public Task DeleteFileAsync(string path, CancellationToken token) =>
        connections.RunAsync(address, client => client.DeleteFileAsync(path, token), token);

    public Task DeleteDirectoryAsync(string path, CancellationToken token) =>
        connections.RunAsync(address, client => client.DeleteDirectoryAsync(path, token), token);

    public async Task WriteAsync(string path, Func<Stream, Task> fill, DateTimeOffset? modified, IProgress<long>? progress, CancellationToken token)
    {
        await using var buffer = TemporaryStream();
        await fill(buffer).ConfigureAwait(false);
        buffer.Position = 0;
        await UploadAsync(buffer, path, modified, progress, token).ConfigureAwait(false);
    }

    internal static FileStream TemporaryStream() => new(Path.Combine(Path.GetTempPath(), "finder-" + Guid.NewGuid().ToString("N") + ".tmp"),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);

    /// <summary>
    /// Nahrá súbor pod dočasným názvom a až hotový ho premenuje, takže prerušený prenos nepoškodí pôvodný súbor.
    /// Ak server nedovolí vytvoriť v priečinku nový súbor, prepíše existujúci priamo.
    /// </summary>
    public async Task UploadAsync(Stream source, string path, DateTimeOffset? modified, IProgress<long>? progress, CancellationToken token)
    {
        var existing = await StatAsync(path, token).ConfigureAwait(false);
        if (existing is { IsDirectory: true }) throw new IOException(F("Na serveri je priečinok s názvom „{0}“.", existing.Name));
        var slash = path.LastIndexOf('/') + 1;
        var part = path[..slash] + "." + path[slash..] + "." + Guid.NewGuid().ToString("N")[..8] + LocalFileStore.PartSuffix;
        var direct = existing is { IsLink: true };   // premenovanie by nahradilo odkaz súborom
        if (!direct)
        {
            try
            {
                await connections.RunAsync(address, client => client.UploadAsync(source, part, progress, token), token).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException) when (existing is not null && source.CanSeek)
            {
                direct = true;
                source.Position = 0;
            }
            catch (Exception ex)
            {
                await DiscardAsync(part, interrupted: ex is OperationCanceledException).ConfigureAwait(false);
                throw;
            }
        }
        if (direct)
        {
            await connections.RunAsync(address, client => client.UploadAsync(source, path, progress, token), token).ConfigureAwait(false);
        }
        else
        {
            try
            {
                token.ThrowIfCancellationRequested();
                await connections.RunAsync(address, client => existing is null
                    ? client.RenameAsync(part, path, CancellationToken.None)
                    : client.ReplaceAsync(part, path, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Pôvodný súbor už na serveri nemusí byť (FTP ho pred premenovaním maže): vtedy hotovú kópiu nechať.
                var original = existing is null;
                try
                {
                    original = original || await StatAsync(path, CancellationToken.None).ConfigureAwait(false) is not null;
                }
                catch (Exception stat) when (stat is IOException or UnauthorizedAccessException or OperationCanceledException)
                {
                }
                if (!original) throw new IOException(F("Súbor sa na serveri nepodarilo premenovať. Nahratá kópia je tam pod názvom „{0}“.", part[slash..]), ex);
                await DiscardAsync(part).ConfigureAwait(false);
                throw;
            }
        }
        if (modified is { } time)
        {
            try
            {
                await connections.RunAsync(address, client => client.SetModifiedAsync(path, time, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                // Dátum zmeny nie každý server dovolí nastaviť; súbor je nahratý.
            }
        }
    }

    /// <summary>
    /// Zmaže nedokončený súbor. Po prerušenom nahrávaní (<paramref name="interrupted"/>) ho server ešte chvíľu drží otvorený alebo
    /// ho len ide vytvoriť, preto viac pokusov a kontrola, že naozaj zmizol.
    /// </summary>
    private async Task DiscardAsync(string part, bool interrupted = false)
    {
        foreach (var wait in interrupted ? (int[])[0, 300, 1000, 2000] : [0])
        {
            await Task.Delay(wait).ConfigureAwait(false);
            try
            {
                await DeleteFileAsync(part, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                if (!interrupted || await StatAsync(part, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false) is null) return;
            }
            catch (Exception ex) when (ex is RemoteConnectionException or RemoteAuthenticationException or OperationCanceledException or TimeoutException)
            {
                return;   // server nie je dostupný, ďalšie pokusy by len zdržali
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
