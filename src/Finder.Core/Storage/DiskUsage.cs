using System.Diagnostics;
using Finder.Core.Cloud;

namespace Finder.Core.Storage;

/// <summary>Priečinok alebo súbor vo výsledku „Čo zaberá miesto".</summary>
public sealed class UsageEntry
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public bool IsDirectory { get; init; }

    /// <summary>Miesto na disku. Súbor, ktorý je len online (OneDrive), má 0.</summary>
    public long Size { get; internal set; }
    public int Files { get; internal set; }
    public UsageEntry? Parent { get; init; }

    /// <summary>Obsah priečinka od najväčšieho. Malé súbory nad limit sú len v <see cref="OtherSize"/>.</summary>
    public IReadOnlyList<UsageEntry> Children { get; internal set; } = [];
    public long OtherSize { get; internal set; }
    public int OtherFiles { get; internal set; }
}

public sealed record UsageProgress(int Files, long Size, string Folder);

/// <summary>Celý výsledok. <paramref name="Skipped"/> = priečinky, do ktorých sa nedalo pozrieť (chýba povolenie).</summary>
public sealed record UsageResult(UsageEntry Root, IReadOnlyList<UsageEntry> LargestFiles, int Skipped, int OnlineOnly);

/// <summary>
/// Spočíta, čo zaberá miesto v priečinku. Číta len výpisy priečinkov, obsah súborov nikdy (z OneDrive sa nič nesťahuje).
/// Odkazy na iné priečinky (junction, symlink) sa neprechádzajú, aby sa nič nerátalo dvakrát.
/// </summary>
public static class DiskUsage
{
    /// <summary>Koľko najväčších súborov sa pamätá v jednom priečinku; disk môže mať milióny súborov.</summary>
    public const int FilesPerFolder = 100;
    public const int LargestCount = 200;

    private const int OnlineOnlyMask = CloudStateMapper.RecallOnDataAccess | CloudStateMapper.RecallOnOpen | (int)FileAttributes.Offline;

    private static readonly EnumerationOptions Options = new() { AttributesToSkip = 0, IgnoreInaccessible = false, ReturnSpecialDirectories = false };

    private sealed class State
    {
        public required CancellationToken Token { get; init; }
        public IProgress<UsageProgress>? Progress { get; init; }
        public PriorityQueue<UsageEntry, long> Largest { get; } = new();
        public Stopwatch Clock { get; } = Stopwatch.StartNew();
        public int Files, Skipped, OnlineOnly;
        public long Size;
    }

    public static Task<UsageResult> ScanAsync(string root, IProgress<UsageProgress>? progress, CancellationToken token) =>
        Task.Run(() => Scan(root, progress, token), token);

    public static UsageResult Scan(string root, IProgress<UsageProgress>? progress = null, CancellationToken token = default)
    {
        var directory = new DirectoryInfo(root);
        if (!directory.Exists) throw new DirectoryNotFoundException(root);
        var state = new State { Token = token, Progress = progress };
        var entry = new UsageEntry { Name = directory.Name, Path = directory.FullName, IsDirectory = true };
        Fill(entry, directory, state);
        var largest = state.Largest.UnorderedItems.Select(i => i.Element).OrderByDescending(e => e.Size).ToList();
        return new UsageResult(entry, largest, state.Skipped, state.OnlineOnly);
    }

    private static void Fill(UsageEntry entry, DirectoryInfo directory, State state)
    {
        var folders = new List<(UsageEntry Entry, DirectoryInfo Info)>();
        var files = new PriorityQueue<UsageEntry, long>();
        try
        {
            foreach (var info in directory.EnumerateFileSystemInfos("*", Options))
            {
                state.Token.ThrowIfCancellationRequested();
                if (info is DirectoryInfo folder)
                {
                    if (IsLink(folder)) continue;
                    folders.Add((new UsageEntry { Name = folder.Name, Path = folder.FullName, IsDirectory = true, Parent = entry }, folder));
                    continue;
                }
                AddFile(entry, (FileInfo)info, files, state);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            state.Skipped++;
        }

        if (state.Clock.ElapsedMilliseconds >= 100)
        {
            state.Progress?.Report(new UsageProgress(state.Files, state.Size, entry.Path));
            state.Clock.Restart();
        }

        foreach (var (child, info) in folders)
        {
            Fill(child, info, state);
            entry.Size += child.Size;
            entry.Files += child.Files;
        }
        entry.Children = folders.Select(f => f.Entry).Concat(files.UnorderedItems.Select(i => i.Element))
            .OrderByDescending(e => e.Size).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void AddFile(UsageEntry folder, FileInfo info, PriorityQueue<UsageEntry, long> files, State state)
    {
        long size;
        var online = ((int)info.Attributes & OnlineOnlyMask) != 0;
        try
        {
            size = online ? 0 : info.Length;
        }
        catch (IOException)
        {
            return;   // súbor medzitým zmizol
        }
        if (online) state.OnlineOnly++;
        state.Files++;
        state.Size += size;
        folder.Files++;
        folder.Size += size;

        var isLargest = state.Largest.Count < LargestCount || (state.Largest.TryPeek(out _, out var smallest) && size > smallest);
        var isKept = files.Count < FilesPerFolder || (files.TryPeek(out _, out var least) && size > least);
        if (!isKept && !isLargest)
        {
            folder.OtherFiles++;
            folder.OtherSize += size;
            return;
        }
        var entry = new UsageEntry { Name = info.Name, Path = info.FullName, Size = size, Files = 1, Parent = folder };
        if (isLargest && size > 0)
        {
            state.Largest.Enqueue(entry, size);
            if (state.Largest.Count > LargestCount) state.Largest.Dequeue();
        }
        files.Enqueue(entry, size);
        if (files.Count <= FilesPerFolder) return;
        var dropped = files.Dequeue();
        folder.OtherFiles++;
        folder.OtherSize += dropped.Size;
    }

    /// <summary>Junction alebo symlink. Priečinok OneDrive je tiež reparse point, ale nikam neodkazuje, preto sa prejde.</summary>
    private static bool IsLink(DirectoryInfo folder)
    {
        if (!folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        try
        {
            return folder.LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
