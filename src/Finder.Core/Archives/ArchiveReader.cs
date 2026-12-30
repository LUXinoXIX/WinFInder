using System.Collections.Concurrent;
using System.Formats.Tar;
using System.IO.Compression;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace Finder.Core.Archives;

/// <summary>Položka archívu. <c>Name</c> má '/' a pri priečinku '/' na konci; <c>LinkTarget</c> = odkaz (nemá obsah).</summary>
public sealed record ArchiveEntry(string Name, bool IsDirectory, long Size, DateTimeOffset Modified, string? LinkTarget = null);

/// <summary>Archív je chránený heslom (<see cref="WrongPassword"/>: heslo bolo zadané, ale nesedí).</summary>
public sealed class ArchivePasswordException(bool wrongPassword)
    : IOException(wrongPassword ? T("Nesprávne heslo.") : T("Archív je chránený heslom."))
{
    public bool WrongPassword { get; } = wrongPassword;
}

/// <summary>
/// Jednotné čítanie ZIP, 7z, RAR a TAR (aj .gz, .bz2, .xz, .zst). ZIP a TAR číta .NET, ostatné SharpCompress.
/// Poškodený archív = IOException so zrozumiteľným textom, chýbajúce heslo = <see cref="ArchivePasswordException"/>.
/// </summary>
public static class ArchiveReader
{
    private sealed record Listing(long Length, DateTime Written, IReadOnlyList<ArchiveEntry> Entries);

    // Výpis .tar.gz znamená prečítať celý súbor; pri prechádzaní stĺpcami sa pýta na každý priečinok zvlášť.
    private const int CacheSize = 8;
    private static readonly ConcurrentDictionary<string, Listing> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Zoznam položiek (bez rozbaľovania obsahu, pri TAR s kompresiou sa súbor prečíta raz).</summary>
    public static IReadOnlyList<ArchiveEntry> List(string path, CancellationToken token = default)
    {
        var info = new FileInfo(path);
        if (Cache.TryGetValue(path, out var cached) && cached.Length == info.Length && cached.Written == info.LastWriteTimeUtc) return cached.Entries;
        var entries = new List<ArchiveEntry>();
        Run(path, null, contents: false, (entry, _) =>
        {
            entries.Add(entry);
            return true;
        }, token);
        if (Cache.Count >= CacheSize) Cache.Clear();
        Cache[path] = new Listing(info.Length, info.LastWriteTimeUtc, entries);
        return entries;
    }

    /// <summary>
    /// Prejde archív postupne (súvislé 7z a RAR sa inak čítať nedajú). <paramref name="visit"/> dostane položku a jej obsah
    /// (null pri priečinku a odkaze; platí len počas volania); false = ďalej nečítať.
    /// </summary>
    public static void Read(string path, string? password, Func<ArchiveEntry, Stream?, bool> visit, CancellationToken token = default) =>
        Run(path, password, contents: true, visit, token);

    private static void Run(string path, string? password, bool contents, Func<ArchiveEntry, Stream?, bool> visit, CancellationToken token)
    {
        // Chyby pri zápise výsledku (plný disk…) nie sú chyby archívu: prejdú von nezmenené.
        Exception? visitError = null;
        bool Visit(ArchiveEntry entry, Stream? content)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Name.Length == 0) return true;
            if (content is null) return visit(entry, null);
            using var guarded = new SourceStream(content);
            try
            {
                return visit(entry, guarded);
            }
            catch (Exception ex) when (!ReferenceEquals(ex, guarded.Error))
            {
                visitError = ex;
                throw;
            }
        }

        try
        {
            switch (ArchiveFormats.ExtensionOf(path)?.ToLowerInvariant())
            {
                case ".zip": ReadZip(path, password, contents, Visit); break;
                case ".7z": ReadSevenZip(path, password, contents, Visit); break;
                case ".rar": ReadRar(path, password, contents, Visit); break;
                case { } extension: ReadTar(path, extension, contents, Visit); break;
                case null: throw new NotSupportedException(path);
            }
        }
        catch (Exception ex) when (!ReferenceEquals(ex, visitError)
                                   && ex is not (OperationCanceledException or ArchivePasswordException or FileNotFoundException
                                       or DirectoryNotFoundException or UnauthorizedAccessException or OutOfMemoryException))
        {
            if (password is not null) throw new ArchivePasswordException(wrongPassword: true);
            if (ex is SharpCompress.Common.CryptographicException) throw new ArchivePasswordException(wrongPassword: false);
            if (ex is MultiVolumeExtractionException or MultipartStreamRequiredException or IncompleteArchiveException)
                throw new IOException(T("Chýba ďalšia časť archívu."), ex);
            // Súbor drží iný program, sieť spadla…: text od Windows povie viac.
            if (ex is IOException and not EndOfStreamException && ex.GetType() == typeof(IOException)) throw;
            throw new IOException(T("Archív je poškodený alebo má nepodporovaný formát."), ex);
        }
    }

    /// <summary>Zjednotí názov: '/' namiesto '\', bez „./" a lomky na začiatku, priečinok s lomkou na konci.</summary>
    internal static string Normalize(string? name, bool isDirectory)
    {
        var parts = (name ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".");
        var joined = string.Join('/', parts);
        return isDirectory && joined.Length > 0 ? joined + "/" : joined;
    }

    private static void ReadZip(string path, string? password, bool contents, Func<ArchiveEntry, Stream?, bool> visit)
    {
        using var file = OpenFile(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        if (contents && zip.Entries.Any(e => e.IsEncrypted))
        {
            if (password is null) throw new ArchivePasswordException(wrongPassword: false);
            ReadEncryptedZip(path, password, visit);
            return;
        }
        foreach (var entry in zip.Entries)
        {
            var directory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            var info = new ArchiveEntry(Normalize(entry.FullName, directory), directory, entry.Length, entry.LastWriteTime);
            using var content = contents && !directory ? entry.Open() : null;
            if (!visit(info, content)) return;
        }
    }

    /// <summary>ZIP s heslom (staré ZipCrypto aj AES z 7-Zip a WinRAR) .NET rozbaliť nevie, číta ho SharpCompress.</summary>
    private static void ReadEncryptedZip(string path, string password, Func<ArchiveEntry, Stream?, bool> visit)
    {
        using var archive = SharpCompress.Archives.Zip.ZipArchive.OpenArchive(path, new ReaderOptions
        {
            Password = password,
            ArchiveEncoding = new ArchiveEncoding { Default = System.Text.Encoding.UTF8 },   // názvy rovnako ako pri prezeraní
        });
        foreach (var entry in archive.Entries)
        {
            var info = Info(entry);
            using var content = info.IsDirectory ? null : new CrcStream(entry.OpenEntryStream(), (uint)entry.Crc);
            if (!visit(info, content)) return;
        }
    }

    /// <summary>
    /// Kontrolný súčet obsahu: ZipCrypto overuje heslo len jedným bajtom, takže asi každé 256. zlé heslo „prejde" a bez tejto
    /// kontroly by vznikli súbory s nezmyselným obsahom. Nula = archív súčet neuvádza (AES má vlastné overenie).
    /// </summary>
    private sealed class CrcStream(Stream inner, uint expected) : Stream
    {
        private static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
        {
            var c = (uint)i;
            for (var bit = 0; bit < 8; bit++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            return c;
        }).ToArray();

        private uint _crc = uint.MaxValue;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            for (var i = offset; i < offset + read; i++) _crc = Table[(byte)(_crc ^ buffer[i])] ^ (_crc >> 8);
            if (read == 0 && count > 0 && expected != 0 && ~_crc != expected) throw new InvalidDataException("CRC");
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static void ReadSevenZip(string path, string? password, bool contents, Func<ArchiveEntry, Stream?, bool> visit)
    {
        using var archive = SevenZipArchive.OpenArchive(path, new ReaderOptions { Password = password });
        if (!contents)
        {
            foreach (var entry in archive.Entries)
                if (!visit(Info(entry), null)) return;
            return;
        }
        if (password is null && archive.Entries.Any(e => e.IsEncrypted)) throw new ArchivePasswordException(wrongPassword: false);
        using var reader = archive.ExtractAllEntries();
        while (reader.MoveToNextEntry())
        {
            var info = Info(reader.Entry);
            using var content = info.IsDirectory ? null : reader.OpenEntryStream();
            if (!visit(info, content)) return;
        }
    }

    private static void ReadRar(string path, string? password, bool contents, Func<ArchiveEntry, Stream?, bool> visit)
    {
        // Podľa cesty nájde aj ďalšie diely (.part2.rar, .r00).
        using var archive = RarArchive.OpenArchive(path, new ReaderOptions { Password = password });
        if (!contents)
        {
            foreach (var entry in archive.Entries)
                if (!visit(RarInfo(entry), null)) return;
            return;
        }
        if (password is null && archive.Entries.Any(e => e.IsEncrypted)) throw new ArchivePasswordException(wrongPassword: false);
        if (!archive.IsComplete) throw new IncompleteArchiveException(path);
        if (archive.IsSolid)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                var solid = RarInfo(reader.Entry);
                using var data = solid.IsDirectory || solid.LinkTarget is not null ? null : reader.OpenEntryStream();
                if (!visit(solid, data)) return;
            }
            return;
        }
        foreach (var entry in archive.Entries)
        {
            var info = RarInfo(entry);
            if (IsRar4Link(entry))
            {
                using var target = new StreamReader(entry.OpenEntryStream());
                info = info with { LinkTarget = target.ReadToEnd() };
            }
            using var content = info.IsDirectory || info.LinkTarget is not null ? null : entry.OpenEntryStream();
            if (!visit(info, content)) return;
        }
    }

    private static ArchiveEntry Info(IEntry entry) => new(Normalize(entry.Key, entry.IsDirectory), entry.IsDirectory, entry.IsDirectory ? 0 : entry.Size,
        Time(entry.LastModifiedTime), string.IsNullOrEmpty(entry.LinkTarget) ? null : entry.LinkTarget);

    /// <summary>
    /// RAR 5 má odkazy v hlavičke (Redir…), SharpCompress 0.50 ich však neukáže (LinkTarget je prázdny) a čítanie obsahu
    /// skončí chybou veľkosti. Preto sa hlavička číta reflexiou; strážia to testy Rar_links_…
    /// </summary>
    private static ArchiveEntry RarInfo(IEntry entry)
    {
        var info = Info(entry);
        if (info.LinkTarget is not null) return info;
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var header = entry.GetType().GetProperty("FileHeader", any)?.GetValue(entry);
        if (header?.GetType().GetProperty("IsRedir", any)?.GetValue(header) is not true) return info;
        var target = (header.GetType().GetProperty("RedirTargetName", any)?.GetValue(header) as string ?? "").Replace('\\', '/');
        // 4 = pevný odkaz, 5 = kópia súboru: cesta od koreňa archívu; ostatné sú symbolické.
        var fromRoot = Convert.ToInt32(header.GetType().GetProperty("RedirType", any)?.GetValue(header)) is 4 or 5;
        return info with { Name = Normalize(entry.Key, false), IsDirectory = false, LinkTarget = fromRoot ? "/" + target : target };
    }

    /// <summary>RAR 4 z Linuxu: symbolický odkaz má cieľ uložený ako krátky obsah súboru.</summary>
    private static bool IsRar4Link(IEntry entry) =>
        !entry.IsDirectory && entry.Attrib is { } mode && (mode & 0xF000) == 0xA000 && entry.Size is > 0 and < 1024 && entry.CompressedSize > 0;

    private static DateTimeOffset Time(DateTime? time) =>
        time is { Year: >= 1980 } t ? new DateTimeOffset(t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Local) : t) : default;

    private static void ReadTar(string path, string extension, bool contents, Func<ArchiveEntry, Stream?, bool> visit)
    {
        using var file = OpenFile(path);
        using var data = Decompress(file, extension);
        using var tar = new TarReader(data);
        while (tar.GetNextEntry() is { } entry)
        {
            var directory = entry.EntryType is TarEntryType.Directory or TarEntryType.DirectoryList;
            var link = entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink;
            var regular = entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile or TarEntryType.SparseFile;
            if (!directory && !link && !regular) continue;   // zariadenia, rúry a metadáta Linuxu
            // Pevný odkaz má cestu od koreňa archívu, symbolický od svojho priečinka: '/' na začiatku ich rozlíši.
            var target = !link ? null : entry.EntryType == TarEntryType.HardLink ? "/" + Normalize(entry.LinkName, false) : entry.LinkName;
            var info = new ArchiveEntry(Normalize(entry.Name, directory), directory, entry.Length, entry.ModificationTime, target);
            if (!visit(info, contents && regular ? entry.DataStream ?? Stream.Null : null)) return;
        }
    }

    private static Stream Decompress(Stream file, string extension) => extension switch
    {
        ".tar" => file,
        ".tar.gz" or ".tgz" => new GZipStream(file, CompressionMode.Decompress),
        ".tar.bz2" or ".tbz2" or ".tbz" => SharpCompress.Compressors.BZip2.BZip2Stream.Create(file, SharpCompress.Compressors.CompressionMode.Decompress, true, false, false),
        ".tar.xz" or ".txz" => new SharpCompress.Compressors.Xz.XZStream(file),
        ".tar.zst" or ".tzst" => new SharpCompress.Compressors.ZStandard.DecompressionStream(file, 0, true, false),
        _ => throw new NotSupportedException(extension),
    };

    private static FileStream OpenFile(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);

    /// <summary>Zapamätá si chybu čítania zdroja, aby sa dala odlíšiť od chyby zápisu na disk. Zdroj nezatvára.</summary>
    private sealed class SourceStream(Stream inner) : Stream
    {
        public Exception? Error { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            try
            {
                return inner.Read(buffer, offset, count);
            }
            catch (Exception ex)
            {
                Error = ex;
                throw;
            }
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
