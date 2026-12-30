namespace Finder.Core.Remote;

/// <param name="Path">Cesta tak, ako ju pozná úložisko (na serveri <c>/a/b</c>, na disku <c>C:\a\b</c>).</param>
/// <param name="Size">-1 = server veľkosť neposlal.</param>
/// <param name="IsLink">Symbolický odkaz. Pri mazaní sa zmaže odkaz, nie to, na čo ukazuje.</param>
public sealed record StoreEntry(string Name, string Path, bool IsDirectory, long Size, DateTimeOffset Modified, bool IsLink = false);

/// <summary>Súbory na jednom mieste (disk alebo server), medzi ktorými vie <see cref="FileTransfer"/> kopírovať.</summary>
public interface IFileStore
{
    StringComparer NameComparer { get; }
    string Combine(string folder, string name);
    Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token);
    /// <summary>Null = neexistuje.</summary>
    Task<StoreEntry?> StatAsync(string path, CancellationToken token);
    Task CreateDirectoryAsync(string path, CancellationToken token);
    /// <summary>Obsah súboru do prúdu; <paramref name="progress"/> dostáva počet prenesených bajtov od začiatku súboru.</summary>
    Task ReadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token);
    /// <summary>
    /// Zapíše súbor; existujúci nahradí až vtedy, keď je nový celý. <paramref name="fill"/> doň zapíše obsah.
    /// </summary>
    Task WriteAsync(string path, Func<Stream, Task> fill, DateTimeOffset? modified, IProgress<long>? progress, CancellationToken token);
    Task RenameAsync(string from, string to, CancellationToken token);
    Task DeleteFileAsync(string path, CancellationToken token);
    /// <summary>Prázdny priečinok.</summary>
    Task DeleteDirectoryAsync(string path, CancellationToken token);
}

/// <summary>Jedno pripojenie na server. Naraz robí len jednu operáciu, o zdieľanie sa stará <see cref="RemoteConnections"/>.</summary>
public interface IRemoteClient : IAsyncDisposable
{
    /// <summary>Priečinok, v ktorom server používateľa po prihlásení nechá.</summary>
    string HomeDirectory { get; }
    /// <summary>Overí, že pripojenie ešte žije (server ho po čase nečinnosti zavrie).</summary>
    Task<bool> PingAsync(CancellationToken token);
    Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token);
    Task<StoreEntry?> StatAsync(string path, CancellationToken token);
    Task CreateDirectoryAsync(string path, CancellationToken token);
    Task DownloadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token);
    Task UploadAsync(Stream source, string path, IProgress<long>? progress, CancellationToken token);
    Task SetModifiedAsync(string path, DateTimeOffset modified, CancellationToken token);
    Task RenameAsync(string from, string to, CancellationToken token);
    /// <summary>Presunie hotový dočasný súbor na miesto existujúceho (a zachová jeho oprávnenia, ak to protokol vie).</summary>
    Task ReplaceAsync(string temporary, string target, CancellationToken token);
    Task DeleteFileAsync(string path, CancellationToken token);
    Task DeleteDirectoryAsync(string path, CancellationToken token);
}

/// <summary>Prihlásenie zlyhalo (heslo, kľúč). Finder sa opýta znova.</summary>
public sealed class RemoteAuthenticationException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>Server sa nedá dosiahnuť alebo spadlo pripojenie.</summary>
public sealed class RemoteConnectionException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>Server sa preukázal kľúčom alebo certifikátom, ktorý používateľ ešte nepotvrdil. Heslo sa mu ešte neposlalo.</summary>
public sealed class RemoteIdentityException(string fingerprint) : IOException(T("Totožnosť servera nie je overená."))
{
    public string Fingerprint { get; } = fingerprint;
}
