using System.Diagnostics;

namespace Finder.Core.Storage;

public enum CompareKind
{
    OnlyLeft,
    OnlyRight,
    LeftNewer,
    RightNewer,
    /// <summary>Obsah sa líši, ale čas je rovnaký, alebo je na jednej strane súbor a na druhej priečinok.</summary>
    Different,
}

public sealed record CompareSide(string Path, bool IsDirectory, long Size, DateTime Modified);

/// <summary>Jeden rozdiel. Priečinok, ktorý na druhej strane chýba, je jeden riadok (jeho obsah sa nerozpisuje).</summary>
public sealed record CompareEntry(string RelativePath, CompareKind Kind, CompareSide? Left, CompareSide? Right)
{
    /// <summary>Dá sa skopírovať na druhú stranu? Novší súbor sa starším neprepíše a súbor nenahradí priečinok (ani naopak).</summary>
    public bool CanCopy(bool toRight) => (toRight ? Left : Right) is { } source
        && Kind != (toRight ? CompareKind.RightNewer : CompareKind.LeftNewer)
        && ((toRight ? Right : Left) is not { } target || target.IsDirectory == source.IsDirectory);
}

public sealed record CompareProgress(int Files, string Folder);

public sealed record CompareResult(IReadOnlyList<CompareEntry> Entries, int Same, int Skipped);

/// <summary>
/// Porovná obsah dvoch priečinkov vrátane podpriečinkov. Rovnaká veľkosť a čas = rovnaký súbor (tolerancia 2 s, FAT a sieť
/// ukladajú čas nepresne). Pri rovnakej veľkosti a inom čase rozhodne obsah; ak je súbor len online, neporovná sa, aby sa nesťahoval.
/// </summary>
public static class FolderCompare
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase) { "desktop.ini", "thumbs.db", ".DS_Store" };

    public static Task<CompareResult> CompareAsync(string left, string right, IProgress<CompareProgress>? progress, CancellationToken token) =>
        Task.Run(() => Compare(left, right, progress, token), token);

    public static CompareResult Compare(string left, string right, IProgress<CompareProgress>? progress = null, CancellationToken token = default)
    {
        foreach (var root in new[] { left, right })
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var entries = new List<CompareEntry>();
        int same = 0, skipped = 0, files = 0;
        var clock = Stopwatch.StartNew();
        Walk(new DirectoryInfo(left), new DirectoryInfo(right), "");
        return new CompareResult(entries, same, skipped);

        void Walk(DirectoryInfo a, DirectoryInfo b, string relative)
        {
            if (clock.ElapsedMilliseconds >= 100)
            {
                progress?.Report(new CompareProgress(files, relative));
                clock.Restart();
            }
            // Priečinok, ktorý sa nedá prečítať, sa vynechá na oboch stranách: inak by sa jeho obsah tváril ako chýbajúci.
            if (Read(a) is not { } leftItems || Read(b) is not { } rightItems)
            {
                skipped++;
                return;
            }
            foreach (var name in leftItems.Keys.Union(rightItems.Keys, StringComparer.OrdinalIgnoreCase)
                         .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                leftItems.TryGetValue(name, out var l);
                rightItems.TryGetValue(name, out var r);
                var path = relative.Length == 0 ? (l ?? r)!.Name : Path.Combine(relative, (l ?? r)!.Name);
                if (l is DirectoryInfo ld && r is DirectoryInfo rd)
                {
                    Walk(ld, rd, path);
                    continue;
                }
                files++;
                if (l is null || r is null) Add(l is null ? CompareKind.OnlyRight : CompareKind.OnlyLeft);
                else if (l is DirectoryInfo || r is DirectoryInfo) Add(CompareKind.Different);
                else if (Differs((FileInfo)l, (FileInfo)r) is { } kind) Add(kind);
                else same++;

                void Add(CompareKind k) => entries.Add(new CompareEntry(path, k, Side(l), Side(r)));
            }
        }

        CompareKind? Differs(FileInfo l, FileInfo r)
        {
            var age = l.LastWriteTimeUtc - r.LastWriteTimeUtc;
            var sameTime = age.Duration() <= Tolerance;
            if (l.Length == r.Length)
            {
                if (sameTime) return null;
                if (!FolderWalk.IsOnlineOnly(l) && !FolderWalk.IsOnlineOnly(r))
                {
                    try
                    {
                        if (SameContent(l.FullName, r.FullName, token)) return null;
                    }
                    catch (Exception ex) when (FolderWalk.IsAccessProblem(ex))
                    {
                        // nedá sa prečítať: rozhodne čas
                    }
                }
            }
            return sameTime ? CompareKind.Different : age > TimeSpan.Zero ? CompareKind.LeftNewer : CompareKind.RightNewer;
        }
    }

    private static CompareSide? Side(FileSystemInfo? info) => info switch
    {
        null => null,
        FileInfo file => new CompareSide(file.FullName, false, file.Length, file.LastWriteTimeUtc),
        _ => new CompareSide(info.FullName, true, 0, info.LastWriteTimeUtc),
    };

    private static Dictionary<string, FileSystemInfo>? Read(DirectoryInfo folder)
    {
        try
        {
            var items = new Dictionary<string, FileSystemInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var info in folder.EnumerateFileSystemInfos("*", FolderWalk.Options))
                if (!Ignored.Contains(info.Name) && !info.Attributes.HasFlag(FileAttributes.System) && !FolderWalk.IsLink(info)) items[info.Name] = info;
            return items;
        }
        catch (Exception ex) when (FolderWalk.IsAccessProblem(ex))
        {
            return null;
        }
    }

    private static bool SameContent(string a, string b, CancellationToken token)
    {
        using var left = Open(a);
        using var right = Open(b);
        var one = new byte[128 * 1024];
        var two = new byte[128 * 1024];
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var read = left.ReadAtLeast(one, one.Length, throwOnEndOfStream: false);
            if (right.ReadAtLeast(two, two.Length, throwOnEndOfStream: false) != read) return false;
            if (read == 0) return true;
            if (!one.AsSpan(0, read).SequenceEqual(two.AsSpan(0, read))) return false;
        }

        static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
    }
}
