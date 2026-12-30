using System.Formats.Tar;
using System.IO.Compression;
using SharpCompress.Common;
using SharpCompress.Writers.SevenZip;

namespace Finder.Core.Archives;

/// <summary>Zabalí súbory a priečinky do 7z, TAR.GZ alebo TAR vedľa nich. Nedokončený archív sa zmaže.</summary>
public static class ArchivePacker
{
    public static string Extension(PackFormat format) => format switch
    {
        PackFormat.SevenZip => ".7z",
        PackFormat.TarGz => ".tar.gz",
        _ => ".tar",
    };

    public static Task<string> PackAsync(IReadOnlyList<string> paths, PackFormat format, IProgress<double>? progress = null, CancellationToken token = default) =>
        Task.Run(() => Pack(paths, format, progress, token), token);

    /// <summary>Vráti cestu k archívu: „Fotky.7z" (názov prvej položky), ak už existuje, „Fotky 2.7z".</summary>
    public static string Pack(IReadOnlyList<string> paths, PackFormat format, IProgress<double>? progress = null, CancellationToken token = default)
    {
        if (paths.Count == 0) throw new ArgumentException("paths");
        var folder = Path.GetDirectoryName(paths[0]) ?? throw new ArgumentException(T("Archív nemá priečinok."), nameof(paths));
        var name = Directory.Exists(paths[0]) ? Path.GetFileName(paths[0]) : Path.GetFileNameWithoutExtension(paths[0]);
        if (name.Length == 0) name = Path.GetFileName(paths[0]);
        var target = UniqueFile(folder, name, Extension(format));
        var temp = Path.Combine(folder, "." + Path.GetFileName(target) + ".balí-sa-" + Guid.NewGuid().ToString("N")[..8]);
        var counter = new Counter(progress, progress is null ? 0 : Walk(paths, temp, token).Where(e => !e.Directory).Sum(e => new FileInfo(e.Path).Length));
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16))
            {
                if (OperatingSystem.IsWindows()) File.SetAttributes(temp, FileAttributes.Hidden);
                if (format == PackFormat.SevenZip) WriteSevenZip(file, paths, temp, counter, token);
                else WriteTar(file, paths, temp, format == PackFormat.TarGz, counter, token);
            }
            if (OperatingSystem.IsWindows()) File.SetAttributes(temp, FileAttributes.Normal);
            File.Move(temp, target);
            return target;
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            throw;
        }
    }

    /// <summary>„Fotky.pdf", ak neexistuje; inak „Fotky 2.pdf", „Fotky 3.pdf"…</summary>
    public static string UniqueFile(string folder, string name, string extension)
    {
        var path = Path.Combine(folder, name + extension);
        for (var i = 2; File.Exists(path) || Directory.Exists(path); i++) path = Path.Combine(folder, $"{name} {i}{extension}");
        return path;
    }

    private static void WriteSevenZip(Stream file, IReadOnlyList<string> paths, string skip, Counter counter, CancellationToken token)
    {
        // LZMA, nie LZMA2: zapisovač LZMA2 v SharpCompress 0.50 komprimuje sotva na polovicu (merané).
        using var writer = new SevenZipWriter(file, new SevenZipWriterOptions(CompressionType.LZMA) 
        {
            LeaveStreamOpen = true,
            LzmaProperties = new SharpCompress.Compressors.LZMA.LzmaEncoderProperties(false, 1 << 20, 32),   // o pätinu rýchlejšie, rovnaká veľkosť
        });
        foreach (var (path, name, directory) in Walk(paths, skip, token))
        {
            var time = File.GetLastWriteTimeUtc(path);
            if (directory)
            {
                writer.WriteDirectory(name, time);
                continue;
            }
            using var source = new SourceFile(path, counter, token);
            writer.Write(name, source, time);
        }
    }

    private static void WriteTar(Stream file, IReadOnlyList<string> paths, string skip, bool gzip, Counter counter, CancellationToken token)
    {
        using var zip = gzip ? new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true) : null;
        using var tar = new TarWriter(zip ?? file, TarEntryFormat.Pax, leaveOpen: true);
        foreach (var (path, name, directory) in Walk(paths, skip, token))
        {
            var entry = new PaxTarEntry(directory ? TarEntryType.Directory : TarEntryType.RegularFile, directory ? name + "/" : name)
            {
                ModificationTime = new DateTimeOffset(File.GetLastWriteTimeUtc(path)),
                Mode = directory ? (UnixFileMode)0b111_101_101 : (UnixFileMode)0b110_100_100,
            };
            using var source = directory ? null : new SourceFile(path, counter, token);
            if (source is not null) entry.DataStream = source;
            tar.WriteEntry(entry);
        }
    }

    /// <summary>Položky s cestou v archíve. Odkazy na priečinky (junction, symlink) sa nenasledujú, aby balenie neobišlo pol disku.</summary>
    private static IEnumerable<(string Path, string Name, bool Directory)> Walk(IReadOnlyList<string> paths, string skip, CancellationToken token)
    {
        var stack = new Stack<(string Path, string Name)>(paths.Reverse().Select(p => (p, Path.GetFileName(p.TrimEnd('\\', '/')))));
        while (stack.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var (path, name) = stack.Pop();
            if (path.Equals(skip, StringComparison.OrdinalIgnoreCase)) continue;
            var info = new DirectoryInfo(path);
            if (!info.Exists)
            {
                yield return (path, name, false);
                continue;
            }
            yield return (path, name, true);
            if (info.LinkTarget is not null) continue;
            foreach (var child in Directory.EnumerateFileSystemEntries(path).OrderDescending(StringComparer.OrdinalIgnoreCase))
                stack.Push((child, name + "/" + Path.GetFileName(child)));
        }
    }

    private sealed class Counter(IProgress<double>? progress, long total)
    {
        private long _done;
        private int _reported = -1;

        public int Add(int bytes)
        {
            _done += bytes;
            if (progress is null || total <= 0) return bytes;
            var percent = (int)Math.Min(100, _done * 100 / total);
            if (percent == _reported) return bytes;
            _reported = percent;
            progress.Report(percent / 100.0);
            return bytes;
        }
    }

    /// <summary>Čítanie súboru, ktoré hlási postup a dá sa zrušiť aj uprostred veľkého súboru.</summary>
    private sealed class SourceFile(string path, Counter counter, CancellationToken token)
        : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            token.ThrowIfCancellationRequested();
            return counter.Add(base.Read(buffer, offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            token.ThrowIfCancellationRequested();
            return counter.Add(base.Read(buffer));
        }
    }
}
