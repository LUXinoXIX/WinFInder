using System.IO.Compression;
using System.Runtime.CompilerServices;
using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Core.Archives;

/// <summary>
/// ZIP ako priečinok (ako v Prieskumníkovi): cesty typu <c>C:\D\archív.zip\priečinok</c> sa čítajú z archívu,
/// ostatné idú do vnútorného providera. Len na čítanie; súbory sa nerozbaľujú, kým ich používateľ neotvorí.
/// </summary>
public sealed class ZipFolderProvider : IFolderProvider
{
    private readonly IFolderProvider _inner;
    private readonly Func<string, bool> _fileExists;

    public ZipFolderProvider(IFolderProvider inner, Func<string, bool>? fileExists = null)
    {
        _inner = inner;
        _fileExists = fileExists ?? File.Exists;
    }

    /// <summary>Rozdelí cestu na archív a cestu vnútri (s '/'), ak niektorá jej časť je .zip súbor.</summary>
    public static (string Archive, string Inner)? Split(string path, Func<string, bool> fileExists)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var index = 0;
        while ((index = trimmed.IndexOf(".zip", index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var end = index + 4;
            index = end;
            if (end < trimmed.Length && trimmed[end] is not ('\\' or '/')) continue;
            var archive = trimmed[..end];
            if (!fileExists(archive)) continue;
            var inner = end < trimmed.Length ? trimmed[(end + 1)..].Replace('\\', '/') : "";
            return (archive, inner);
        }
        return null;
    }

    public bool IsArchivePath(string path) => Split(path, _fileExists) is not null;

    public async IAsyncEnumerable<FileSystemItem> EnumerateAsync(
        string path,
        bool includeHidden,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (Split(path, _fileExists) is not { } zip)
        {
            await foreach (var item in _inner.EnumerateAsync(path, includeHidden, cancellationToken)) yield return item;
            yield break;
        }

        var items = await Task.Run(() => List(zip.Archive, zip.Inner, path.TrimEnd('\\', '/'), includeHidden, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        foreach (var item in items) yield return item;
    }

    private static List<FileSystemItem> List(string archive, string inner, string folderPath, bool includeHidden, CancellationToken token)
    {
        using var stream = File.OpenRead(archive);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var prefix = inner.Length == 0 ? "" : inner.TrimEnd('/') + "/";
        var folders = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        var files = new List<FileSystemItem>();
        var anyInside = inner.Length == 0;

        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            var name = entry.FullName.Replace('\\', '/');
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            anyInside = true;
            var rest = name[prefix.Length..];
            if (rest.Length == 0) continue;
            var slash = rest.IndexOf('/');
            if (slash >= 0)
            {
                var folder = rest[..slash];
                if (!folders.ContainsKey(folder) || rest.Length == slash + 1) folders[folder] = entry.LastWriteTime;
                continue;
            }
            if (!includeHidden && rest.StartsWith('.')) continue;
            files.Add(new FileSystemItem(rest, folderPath + "\\" + rest, false, entry.Length, entry.LastWriteTime));
        }
        if (!anyInside) throw new DirectoryNotFoundException(folderPath);

        var result = folders
            .Where(f => includeHidden || !f.Key.StartsWith('.'))
            .Select(f => new FileSystemItem(f.Key, folderPath + "\\" + f.Key, true, 0, f.Value))
            .ToList();
        result.AddRange(files);
        return result;
    }

    /// <summary>Rozbalí jeden súbor z archívu do dočasného priečinka (na otvorenie / náhľad). Vráti cestu.</summary>
    public static async Task<string> ExtractAsync(string path, string tempRoot, Func<string, bool>? fileExists = null, CancellationToken token = default)
    {
        if (Split(path, fileExists ?? File.Exists) is not { } zip || zip.Inner.Length == 0)
            throw new FileNotFoundException(path);
        return await Task.Run(() =>
        {
            using var stream = File.OpenRead(zip.Archive);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var entry = archive.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals(zip.Inner, StringComparison.OrdinalIgnoreCase))
                        ?? throw new FileNotFoundException(path);
            var folder = Path.Combine(tempRoot, Convert.ToHexString(BitConverter.GetBytes(zip.Archive.GetHashCode())));
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, Path.GetFileName(entry.Name));
            entry.ExtractToFile(target, overwrite: true);
            MarkOfTheWeb.Write(target, MarkOfTheWeb.ForExtracted(MarkOfTheWeb.Read(zip.Archive), zip.Archive));
            return target;
        }, token).ConfigureAwait(false);
    }
}
