using System.Runtime.CompilerServices;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Providers;

namespace Finder.Core.Tests;

internal sealed class FakeFolderProvider : IFolderProvider
{
    private readonly Dictionary<string, List<FileSystemItem>> _tree = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TaskCompletionSource> _gates = new(StringComparer.OrdinalIgnoreCase);

    public FakeFolderProvider Add(string fullPath, bool isDirectory = false, bool hidden = false)
    {
        var segments = PathSegments.Split(fullPath);
        if (segments.Count == 1)
        {
            Ensure(fullPath);
            return this;
        }
        var parent = segments[^2].FullPath;
        Ensure(parent).Add(new FileSystemItem(segments[^1].Name, fullPath, isDirectory, 0, DateTimeOffset.UnixEpoch, hidden));
        if (isDirectory) Ensure(fullPath);
        return this;
    }

    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);

    public FakeFolderProvider AddItem(string folder, FileSystemItem item)
    {
        Ensure(folder).Add(item);
        if (item.IsDirectory) Ensure(item.FullPath);
        return this;
    }

    public void Deny(string path) => _denied.Add(path);

    /// <summary>Načítanie priečinka počká, kým test nezavolá <see cref="Release"/> (simulácia pomalého disku).</summary>
    public void Hold(string path) => _gates[path] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release(string path)
    {
        if (_gates.Remove(path, out var gate)) gate.SetResult();
    }

    private List<FileSystemItem> Ensure(string path)
    {
        if (!_tree.TryGetValue(path, out var list)) _tree[path] = list = new List<FileSystemItem>();
        return list;
    }

    public async IAsyncEnumerable<FileSystemItem> EnumerateAsync(
        string path,
        bool includeHidden,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        if (_gates.TryGetValue(path, out var gate)) await gate.Task;
        if (_denied.Contains(path)) throw new UnauthorizedAccessException(path);
        if (!_tree.TryGetValue(path, out var list)) throw new DirectoryNotFoundException(path);
        foreach (var item in list)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (includeHidden || !item.IsHidden) yield return item;
        }
    }
}
