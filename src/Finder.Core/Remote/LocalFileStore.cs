using Finder.Core.Archives;

namespace Finder.Core.Remote;

/// <summary>Disk ako druhá strana prenosu so serverom.</summary>
/// <param name="zone">Značka „Mark of the Web" pre stiahnuté súbory (<see cref="ZoneFor"/>), null = bez značky.</param>
public sealed class LocalFileStore(string? zone = null) : IFileStore
{
    public const string PartSuffix = ".finder-part";

    public StringComparer NameComparer => StringComparer.OrdinalIgnoreCase;

    public string Combine(string folder, string name) => Path.Combine(folder, name);

    /// <summary>
    /// Súbor stiahnutý z internetu dostane rovnakú značku ako z prehliadača (SmartScreen, chránené zobrazenie Office).
    /// Server v miestnej sieti nie.
    /// </summary>
    public static string? ZoneFor(RemoteAddress address) =>
        IsLocalNetwork(address.Host) ? null : $"[ZoneTransfer]\r\nZoneId=3\r\nHostUrl={address.Scheme}://{address.Host}/\r\n";

    internal static bool IsLocalNetwork(string host)
    {
        if (!System.Net.IPAddress.TryParse(host, out var ip))
            return !host.Contains('.') || host.EndsWith(".local", StringComparison.Ordinal) || host.EndsWith(".lan", StringComparison.Ordinal);
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal) return true;
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 169 && b[1] == 254);
    }

    private static StoreEntry Entry(FileSystemInfo info) => new(info.Name, info.FullName, info is DirectoryInfo,
        info is FileInfo file ? file.Length : 0, info.LastWriteTimeUtc, info.LinkTarget is not null);

    public Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token) => Task.Run<IReadOnlyList<StoreEntry>>(
        () => new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(Entry).ToList(), token);

    public Task<StoreEntry?> StatAsync(string path, CancellationToken token) => Task.Run(() =>
        Directory.Exists(path) ? Entry(new DirectoryInfo(path)) : File.Exists(path) ? Entry(new FileInfo(path)) : null, token);

    public Task CreateDirectoryAsync(string path, CancellationToken token) => Task.Run(() => { Directory.CreateDirectory(path); }, token);

    public async Task ReadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token)
    {
        await using var source = OpenRead(path);
        await source.CopyToAsync(target, token).ConfigureAwait(false);
        progress?.Report(source.Length);
    }

    public static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);

    public async Task WriteAsync(string path, Func<Stream, Task> fill, DateTimeOffset? modified, IProgress<long>? progress, CancellationToken token)
    {
        var part = path + PartSuffix;
        for (var i = 2; Path.Exists(part); i++) part = path + "." + i + PartSuffix;   // cudzí alebo nedokončený súbor sa neprepíše
        try
        {
            await using (var stream = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
                await fill(stream).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            MarkOfTheWeb.Write(part, zone);
            if (modified is { Year: > 1980 } time) File.SetLastWriteTimeUtc(part, time.UtcDateTime);
            File.Move(part, path, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(part);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            throw;
        }
    }

    public Task RenameAsync(string from, string to, CancellationToken token) => Task.Run(() => Directory.Move(from, to), token);
    public Task DeleteFileAsync(string path, CancellationToken token) => Task.Run(() => File.Delete(path), token);
    public Task DeleteDirectoryAsync(string path, CancellationToken token) => Task.Run(() => Directory.Delete(path), token);
}
