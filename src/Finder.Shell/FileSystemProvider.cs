using System.IO.Enumeration;
using System.Runtime.CompilerServices;
using Finder.Core.Cloud;
using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Shell;

/// <summary>
/// Základná implementácia pre bežné cesty (disky, priečinky). Rýchle managed vyčítanie.
/// Virtuálne miesta (Tento počítač, Sieť, Kôš, MTP) sem NEPATRIA, tie rieši Shell API (spike S2).
/// ZATIAĽ: vyčíta celý priečinok naraz (mimo UI vlákna). TODO: streamovanie po dávkach.
/// </summary>
public sealed class FileSystemProvider : IFolderProvider
{
    public async IAsyncEnumerable<FileSystemItem> EnumerateAsync(
        string path,
        bool includeHidden,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            // Ako Prieskumník: skrývajú sa len položky s atribútom Hidden (chránené systémové súbory ho majú tiež).
            // Samotný atribút System položku neskrýva (niektoré sieťové a zdieľané priečinky, napr. Parallels \\Mac,
            // môžu ho nastaviť aj bežným súborom, ktoré by potom chýbali).
            AttributesToSkip = includeHidden ? (FileAttributes)0 : FileAttributes.Hidden,
            BufferSize = 64 * 1024,
        };

        var cloud = CloudFiles.IsInSyncRoot(path);
        var items = await Task.Run(() =>
        {
            var list = new List<FileSystemItem>();
            foreach (var item in new FileSystemEnumerable<FileSystemItem>(path, ToItem, options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Ako Finder: súbory začínajúce bodkou (.git, .gitkeep…) sú skryté, aj keď nemajú atribút Hidden.
                if (!includeHidden && item.Name.StartsWith('.')) continue;
                // OneDrive: stav synchronizácie z Cloud Files API (len otvorenie atribútov, nič sa nesťahuje).
                list.Add(cloud ? CloudFiles.Enrich(item, item.Attributes) : item);
            }
            return list;
        }, cancellationToken).ConfigureAwait(false);

        foreach (var item in items) yield return item;
    }

    private static FileSystemItem ToItem(ref FileSystemEntry entry)
    {
        var attributes = entry.Attributes;
        var isDirectory = entry.IsDirectory;
        return new FileSystemItem(
            Name: entry.FileName.ToString(),
            FullPath: entry.ToFullPath(),
            IsDirectory: isDirectory,
            Size: isDirectory ? 0 : entry.Length,
            Modified: entry.LastWriteTimeUtc,
            IsHidden: (attributes & FileAttributes.Hidden) != 0,
            Cloud: CloudStateMapper.FromAttributes((int)attributes),
            Created: entry.CreationTimeUtc,
            Attributes: (int)attributes);
    }
}
