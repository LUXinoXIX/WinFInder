using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Finder.Core.Storage;

public sealed record DuplicateFile(string Path, long Size, DateTime Created, DateTime Modified)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>Súbory s rovnakým obsahom. Prvý je pravdepodobný originál (najskôr vytvorený, potom najkratšia cesta).</summary>
public sealed record DuplicateGroup(long Size, IReadOnlyList<DuplicateFile> Files)
{
    /// <summary>Koľko miesta sa uvoľní, ak ostane jeden.</summary>
    public long Wasted => Size * (Files.Count - 1);
}

public sealed record DuplicateProgress(int Files, long Compared, long ToCompare);

/// <param name="Skipped">Súbory a priečinky, ktoré sa nedali prečítať.</param>
public sealed record DuplicateResult(IReadOnlyList<DuplicateGroup> Groups, int Files, int Skipped, int OnlineOnly);

/// <summary>
/// Hľadá súbory s rovnakým obsahom: najprv podľa veľkosti, potom podľa začiatku súboru a nakoniec SHA-256 celého obsahu.
/// Súbory len online sa vynechajú (nič sa nesťahuje). Skryté a systémové položky, odkazy a zadané priečinky (Windows,
/// Program Files) sa vynechajú tiež: rovnaké súbory programov nie sú kópie, ktoré by mal niekto mazať.
/// </summary>
public static class DuplicateFinder
{
    private const int HeadLength = 64 * 1024;

    public static Task<DuplicateResult> ScanAsync(string root, IReadOnlyCollection<string> excluded, IProgress<DuplicateProgress>? progress, CancellationToken token) =>
        Task.Run(() => Scan(root, excluded, progress, token), token);

    public static DuplicateResult Scan(string root, IReadOnlyCollection<string>? excluded = null, IProgress<DuplicateProgress>? progress = null, CancellationToken token = default)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var skip = new HashSet<string>((excluded ?? []).Select(System.IO.Path.TrimEndingDirectorySeparator), StringComparer.OrdinalIgnoreCase);
        var bySize = new Dictionary<long, List<DuplicateFile>>();
        int files = 0, skipped = 0, online = 0;
        var clock = Stopwatch.StartNew();

        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        while (pending.TryPop(out var folder))
        {
            try
            {
                foreach (var info in folder.EnumerateFileSystemInfos("*", FolderWalk.Options))
                {
                    token.ThrowIfCancellationRequested();
                    if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || FolderWalk.IsLink(info)) continue;
                    if (info is DirectoryInfo child)
                    {
                        if (!skip.Contains(System.IO.Path.TrimEndingDirectorySeparator(child.FullName))) pending.Push(child);
                        continue;
                    }
                    if (FolderWalk.IsOnlineOnly(info))
                    {
                        online++;
                        continue;
                    }
                    var file = (FileInfo)info;
                    files++;
                    if (file.Length == 0) continue;   // prázdne súbory miesto nezaberajú
                    if (!bySize.TryGetValue(file.Length, out var same)) bySize[file.Length] = same = [];
                    same.Add(new DuplicateFile(file.FullName, file.Length, file.CreationTimeUtc, file.LastWriteTimeUtc));
                }
            }
            catch (Exception ex) when (FolderWalk.IsAccessProblem(ex))
            {
                skipped++;
            }
            Report(0, 0);
        }

        var candidates = bySize.Values.Where(g => g.Count > 1).OrderByDescending(g => g[0].Size).ToList();
        var total = candidates.Sum(g => g[0].Size * g.Count);
        long compared = 0;
        var groups = new List<DuplicateGroup>();
        foreach (var candidate in candidates)
        {
            var size = candidate[0].Size;
            foreach (var head in Split(candidate, HeadLength))
            {
                if (size <= HeadLength) Add(head);
                else foreach (var full in Split(head, long.MaxValue)) Add(full);
            }
            compared += size * candidate.Count;
            Report(compared, total);

            void Add(List<DuplicateFile> same) => groups.Add(new DuplicateGroup(size,
                same.OrderBy(f => f.Created).ThenBy(f => f.Path.Length).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList()));
        }
        return new DuplicateResult(groups.OrderByDescending(g => g.Wasted).ToList(), files, skipped, online);

        List<List<DuplicateFile>> Split(List<DuplicateFile> same, long length)
        {
            var byHash = new Dictionary<string, List<DuplicateFile>>();
            foreach (var file in same)
            {
                try
                {
                    var hash = Hash(file.Path, length, token);
                    if (!byHash.TryGetValue(hash, out var list)) byHash[hash] = list = [];
                    list.Add(file);
                }
                catch (Exception ex) when (FolderWalk.IsAccessProblem(ex))
                {
                    skipped++;
                }
                Report(compared, total);
            }
            return byHash.Values.Where(l => l.Count > 1).ToList();
        }

        void Report(long done, long all)
        {
            if (progress is null || clock.ElapsedMilliseconds < 100) return;
            progress.Report(new DuplicateProgress(files, done, all));
            clock.Restart();
        }
    }

    internal static string Hash(string path, long length, CancellationToken token)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(256 * 1024);
        try
        {
            while (length > 0)
            {
                token.ThrowIfCancellationRequested();
                var read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
                if (read == 0) break;
                hash.AppendData(buffer, 0, read);
                length -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>
    /// Čo z označených kópií sa smie zmazať. Z každej skupiny musí ostať aspoň jeden neoznačený súbor, ktorý stále existuje
    /// a od hľadania sa nezmenil; označený súbor, ktorý sa medzitým zmenil, sa vynechá.
    /// </summary>
    public static IReadOnlyList<string> SafeToDelete(IEnumerable<DuplicateGroup> groups, IReadOnlySet<string> selected)
    {
        var result = new List<string>();
        foreach (var group in groups)
        {
            if (!group.Files.Any(f => !selected.Contains(f.Path) && Unchanged(f))) continue;
            result.AddRange(group.Files.Where(f => selected.Contains(f.Path) && Unchanged(f)).Select(f => f.Path));
        }
        return result;
    }

    private static bool Unchanged(DuplicateFile file)
    {
        var info = new FileInfo(file.Path);
        return info.Exists && info.Length == file.Size && info.LastWriteTimeUtc == file.Modified;
    }
}
