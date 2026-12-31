using System.Runtime.CompilerServices;
using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Core.Archives;

/// <summary>
/// Archív (ZIP, 7z, RAR, TAR…) ako priečinok (ako v Prieskumníkovi): cesty typu <c>C:\D\archív.zip\priečinok</c> sa čítajú z archívu,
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

    /// <summary>Rozdelí cestu na archív a cestu vnútri (s '/'), ak niektorá jej časť je súbor archívu.</summary>
    public static (string Archive, string Inner)? Split(string path, Func<string, bool> fileExists)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var start = 0;
        while (start < trimmed.Length)
        {
            var end = trimmed.IndexOfAny(['\\', '/'], start);
            if (end < 0) end = trimmed.Length;
            // Disk sa pýta len pri časti cesty s príponou archívu.
            if (ArchiveFormats.IsArchive(trimmed[start..end]) && fileExists(trimmed[..end]))
                return (trimmed[..end], end < trimmed.Length ? trimmed[(end + 1)..].Replace('\\', '/') : "");
            start = end + 1;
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
        var prefix = inner.Length == 0 ? "" : inner.TrimEnd('/') + "/";
        var folders = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        var files = new List<FileSystemItem>();
        var anyInside = inner.Length == 0;

        foreach (var entry in ArchiveReader.List(archive, token))
        {
            token.ThrowIfCancellationRequested();
            var name = entry.Name;
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            anyInside = true;
            var rest = name[prefix.Length..];
            if (rest.Length == 0) continue;
            var slash = rest.IndexOf('/');
            if (slash >= 0)
            {
                var folder = rest[..slash];
                if (!folders.ContainsKey(folder) || rest.Length == slash + 1) folders[folder] = entry.Modified;
                continue;
            }
            if (!includeHidden && rest.StartsWith('.')) continue;
            files.Add(new FileSystemItem(rest, folderPath + "\\" + rest, false, entry.Size, entry.Modified));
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
    public static async Task<string> ExtractAsync(string path, string tempRoot, Func<string, bool>? fileExists = null,
        string? password = null, CancellationToken token = default)
    {
        if (Split(path, fileExists ?? File.Exists) is not { } archive || archive.Inner.Length == 0)
            throw new FileNotFoundException(path);
        return await Task.Run(() =>
        {
            var folder = Path.Combine(tempRoot, Convert.ToHexString(BitConverter.GetBytes(archive.Archive.GetHashCode())));
            string? target = null;
            ArchiveReader.Read(archive.Archive, password, (entry, content) =>
            {
                if (content is null || !entry.Name.Equals(archive.Inner, StringComparison.OrdinalIgnoreCase)) return true;
                target = ZipExtractor.SafePath(folder, entry.Name[(entry.Name.LastIndexOf('/') + 1)..]) ?? throw new FileNotFoundException(path);
                Directory.CreateDirectory(folder);
                using var file = File.Create(target);
                content.CopyTo(file);
                return false;
            }, token);
            if (target is null) throw new FileNotFoundException(path);
            MarkOfTheWeb.Write(target, MarkOfTheWeb.ForExtracted(MarkOfTheWeb.Read(archive.Archive), archive.Archive));
            return target;
        }, token).ConfigureAwait(false);
    }
}
