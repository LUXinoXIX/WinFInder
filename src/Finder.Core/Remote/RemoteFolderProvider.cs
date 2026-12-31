using System.Runtime.CompilerServices;
using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Core.Remote;

/// <summary>Priečinky na serveroch SFTP / FTPS / FTP; ostatné cesty idú do vnútorného providera.</summary>
public sealed class RemoteFolderProvider(IFolderProvider inner, RemoteConnections connections) : IFolderProvider
{
    public async IAsyncEnumerable<FileSystemItem> EnumerateAsync(string path, bool includeHidden,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!RemotePath.IsRemote(path))
        {
            await foreach (var item in inner.EnumerateAsync(path, includeHidden, cancellationToken)) yield return item;
            yield break;
        }
        if (RemotePath.Parse(path) is not { } remote) throw new IOException(T("Neplatná adresa servera."));
        var folder = RemotePath.From(remote.Address, remote.ServerPath);
        foreach (var entry in await connections.StoreFor(remote.Address).ListAsync(remote.ServerPath, cancellationToken).ConfigureAwait(false))
        {
            var hidden = entry.Name.StartsWith('.');
            if (hidden && !includeHidden) continue;
            yield return new FileSystemItem(entry.Name, RemotePath.Combine(folder, entry.Name), entry.IsDirectory,
                Math.Max(0, entry.Size), entry.Modified, IsHidden: hidden);
        }
    }
}
