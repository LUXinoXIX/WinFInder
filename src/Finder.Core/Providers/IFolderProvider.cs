using Finder.Core.Models;

namespace Finder.Core.Providers;

/// <summary>Zdroj obsahu priečinka. Core o systéme súborov nič nevie, implementácie sú vo Finder.Shell.</summary>
public interface IFolderProvider
{
    IAsyncEnumerable<FileSystemItem> EnumerateAsync(
        string path,
        bool includeHidden,
        CancellationToken cancellationToken = default);
}
