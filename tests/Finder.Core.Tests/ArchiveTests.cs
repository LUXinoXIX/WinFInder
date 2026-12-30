using Finder.Core.Archives;

namespace Finder.Core.Tests;

/// <summary>7z, RAR a TAR na skutočných archívoch (Archives/): vytvorili ich 7-Zip, GNU tar a RAR (vzorky projektu rarfile, licencia ISC).</summary>
public sealed class ArchiveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "finder-archive-" + Guid.NewGuid().ToString("N"));

    public ArchiveTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Sample(string name, string? copyAs = null)
    {
        var path = Path.Combine(_dir, copyAs ?? name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Archives", name), path);
        return path;
    }

    private static List<string> Tree(string folder) => Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
        .Select(p => Path.GetRelativePath(folder, p).Replace('\\', '/') + (Directory.Exists(p) ? "/" : "")).Order(StringComparer.Ordinal).ToList();

    [Theory]
    [InlineData("a.ZIP", ".zip", "a")]
    [InlineData("záloha.tar.gz", ".tar.gz", "záloha")]
    [InlineData("verzia 1.2.7z", ".7z", "verzia 1.2")]
    [InlineData("film.part1.rar", ".rar", "film")]
    [InlineData("foto.jpg", null, "foto")]
    [InlineData("log.gz", null, "log")]
    [InlineData(".zip", null, "")]
    public void Recognizes_archives_by_name(string name, string? extension, string stem)
    {
        Assert.Equal(extension, ArchiveFormats.ExtensionOf(name));
        Assert.Equal(stem, ArchiveFormats.Stem(name));
    }

    [Theory]
    [InlineData("plain.7z")]
    [InlineData("plain.tar")]
    [InlineData("plain.tar.gz")]
    [InlineData("plain.tar.bz2")]
    [InlineData("plain.tar.xz")]
    [InlineData("plain.tar.zst")]
    public async Task Lists_folders_of_an_archive(string sample)
    {
        var path = Sample(sample);
        var provider = new ZipFolderProvider(new FakeFolderProvider(), File.Exists);
        var root = new List<string>();
        await foreach (var item in provider.EnumerateAsync(path, false)) root.Add((item.IsDirectory ? "d:" : "f:") + item.Name);
        Assert.Equal(new[] { "d:Fotky" }, root);

        var inside = new List<(string Name, long Size)>();
        await foreach (var item in provider.EnumerateAsync(path + @"\Fotky", false)) inside.Add((item.Name, item.Size));
        Assert.Contains(("čítaj.txt", 4), inside);
        Assert.Contains(inside, i => i.Name == "leto");
        Assert.Contains(inside, i => i.Name == "prázdny");
    }

    [Fact]
    public void Extracts_seven_zip_with_times_and_empty_folders()
    {
        var folder = ZipExtractor.Extract(Sample("plain.7z", "Moje.7z"));
        Assert.Equal(Path.Combine(_dir, "Moje"), folder);
        Assert.Equal(new[] { "Fotky/", "Fotky/leto/", "Fotky/leto/more.txt", "Fotky/prázdny/", "Fotky/čítaj.txt" }, Tree(folder));
        Assert.Equal("ahoj", File.ReadAllText(Path.Combine(folder, "Fotky", "čítaj.txt")));
        Assert.Equal(new DateTime(2024, 5, 6, 7, 8, 10, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(folder, "Fotky", "čítaj.txt")));
    }

    [Theory]
    [InlineData(".tar")]
    [InlineData(".tar.gz")]
    [InlineData(".tar.bz2")]
    [InlineData(".tar.xz")]
    [InlineData(".tar.zst")]
    public void Extracts_tar_and_replaces_inner_links_with_copies(string extension)
    {
        var skipped = 0;
        var folder = ZipExtractor.Extract(Sample("plain" + extension, "Fotky" + extension), skippedLinks: n => skipped = n);
        // Koreňový priečinok sa volá rovnako ako archív: nevnára sa. „von.txt" vedie na /etc/passwd: vynechá sa.
        Assert.Equal(new[] { "leto/", "leto/more.txt", "odkaz.txt", "pevny.txt", "prázdny/", "čítaj.txt" }, Tree(folder));
        Assert.Equal("ahoj", File.ReadAllText(Path.Combine(folder, "odkaz.txt")));
        Assert.Equal("more", File.ReadAllText(Path.Combine(folder, "pevny.txt")));
        Assert.Equal(1, skipped);
        Assert.Equal(2, Directory.GetFileSystemEntries(_dir).Length);   // archív a priečinok, žiadny dočasný
    }

    [Theory]
    [InlineData("rar3-subdirs.rar")]
    [InlineData("rar5-subdirs.rar")]
    [InlineData("rar3-solid.rar")]
    [InlineData("rar5-solid.rar")]
    [InlineData("unicode.rar")]
    public void Extracts_every_file_of_a_rar(string sample)
    {
        var path = Sample(sample);
        var files = ArchiveReader.List(path).Where(e => !e.IsDirectory).ToList();
        Assert.NotEmpty(files);
        var folder = ZipExtractor.Extract(path);
        foreach (var file in files) Assert.Equal(file.Size, new FileInfo(Path.Combine(folder, file.Name)).Length);
    }

    [Theory]
    [InlineData("password.7z", "tajne")]
    [InlineData("password-aes.zip", "tajne")]
    [InlineData("password-zipcrypto.zip", "tajne")]
    [InlineData("password-header.7z", "tajne")]
    [InlineData("rar5-psw.rar", "password")]
    [InlineData("rar5-hpsw.rar", "password")]
    public void Asks_for_a_password_and_uses_it(string sample, string password)
    {
        var path = Sample(sample);
        Assert.False(Assert.Throws<ArchivePasswordException>(() => ZipExtractor.Extract(path)).WrongPassword);
        Assert.True(Assert.Throws<ArchivePasswordException>(() => ZipExtractor.Extract(path, "zle")).WrongPassword);
        Assert.Single(Directory.GetFileSystemEntries(_dir));
        Assert.Contains(Tree(ZipExtractor.Extract(path, password)), p => !p.EndsWith('/'));
    }

    [Theory]
    [InlineData("rar5-hlink.rar", "stest1.txt|stest2.txt|stest3.txt")]
    [InlineData("rar5-symlink-unix.rar", "data.txt|data_link")]
    [InlineData("rar3-symlink-unix.rar", "data.txt|data_link")]
    public void Rar_links_become_copies(string sample, string expected) =>
        Assert.Equal(expected.Split('|'), Tree(ZipExtractor.Extract(Sample(sample))));

    [Fact]
    public void Wrong_zip_password_never_produces_garbage()
    {
        var path = Sample("password-stored.zip");   // uložené bez kompresie: chybu neodhalí ani rozbalenie
        for (var i = 0; i < 1500; i++)
            Assert.Throws<ArchivePasswordException>(() => ArchiveReader.Read(path, "x" + i, (_, content) =>
            {
                content?.CopyTo(Stream.Null);
                return true;
            }));
        Assert.Equal(new[] { "s.txt" }, Tree(ZipExtractor.Extract(path, "tajne")));
    }

    [Fact]
    public async Task Protected_zip_can_be_browsed_and_keeps_names()
    {
        var path = Sample("password-aes.zip");
        Assert.Contains(ArchiveReader.List(path), e => e.Name == "Fotky/čítaj.txt" && e.Size == 4);
        Assert.Contains("Fotky/čítaj.txt", Tree(ZipExtractor.Extract(path, "tajne")));
        var file = await ZipFolderProvider.ExtractAsync(path + @"\Fotky\leto\more.txt", Path.Combine(_dir, "tmp"), null, "tajne");
        Assert.Equal("more", File.ReadAllText(file));
    }

    [Fact]
    public void Rar_link_out_of_the_archive_is_not_followed()
    {
        var folder = ZipExtractor.Extract(Sample("rar5-evil-symlink-traversal.rar"), skippedLinks: _ => { });
        Assert.All(Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories), p => Assert.Null(new FileInfo(p).LinkTarget));
    }

    [Theory]
    [InlineData(".7z")]
    [InlineData(".rar")]
    [InlineData(".tar.gz")]
    [InlineData(".tar.xz")]
    [InlineData(".tar")]
    public void Damaged_archive_is_a_readable_error_and_leaves_nothing(string extension)
    {
        var path = Path.Combine(_dir, "zlý" + extension);
        File.WriteAllBytes(path, Enumerable.Range(0, 3000).Select(i => (byte)(i * 7 + 1)).ToArray());
        Assert.Contains("poškodený", Assert.ThrowsAny<IOException>(() => ZipExtractor.Extract(path)).Message);
        Assert.Single(Directory.GetFileSystemEntries(_dir));
    }

    [Fact]
    public async Task Opens_one_file_from_a_seven_zip()
    {
        var file = await ZipFolderProvider.ExtractAsync(Sample("plain.7z") + @"\Fotky\leto\more.txt", Path.Combine(_dir, "tmp"));
        Assert.Equal("more", File.ReadAllText(file));
    }

    [Theory]
    [InlineData("a/b.txt", "a", "b.txt")]
    [InlineData("čas 10:30?.txt", "čas 10_30_.txt")]
    [InlineData("koniec. ", "koniec__")]
    [InlineData("../von.txt")]
    [InlineData("a/../../von.txt")]
    public void Entry_names_stay_inside_and_are_valid_on_windows(string name, params string[] expected) =>
        Assert.Equal(expected.Length == 0 ? null : Path.Combine([_dir, .. expected]), ZipExtractor.SafePath(_dir, name));

    [Theory]
    [InlineData(PackFormat.SevenZip, ".7z")]
    [InlineData(PackFormat.TarGz, ".tar.gz")]
    [InlineData(PackFormat.Tar, ".tar")]
    public void Packed_folder_comes_back_the_same(PackFormat format, string extension)
    {
        var source = Path.Combine(_dir, "Práca");
        Directory.CreateDirectory(Path.Combine(source, "prázdny"));
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        var data = new byte[300_000];
        new Random(1).NextBytes(data);
        File.WriteAllBytes(Path.Combine(source, "sub", "dáta.bin"), data);
        File.WriteAllText(Path.Combine(source, "nula.txt"), "");
        File.WriteAllText(Path.Combine(source, "text.txt"), new string('a', 100_000));
        File.SetLastWriteTimeUtc(Path.Combine(source, "text.txt"), new DateTime(2023, 1, 2, 3, 4, 6, DateTimeKind.Utc));
        var single = Path.Combine(_dir, "sám.txt");
        File.WriteAllText(single, "sám");

        var archive = ArchivePacker.Pack([source, single], format);
        Assert.Equal(Path.Combine(_dir, "Práca" + extension), archive);
        Assert.Equal(Path.Combine(_dir, "Práca 2" + extension), ArchivePacker.Pack([source], format));

        var folder = ZipExtractor.Extract(archive);
        Assert.Equal(Path.Combine(_dir, "Práca 2"), folder);
        Assert.Equal(Tree(source), Tree(Path.Combine(folder, "Práca")));
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(folder, "Práca", "sub", "dáta.bin")));
        Assert.Equal(new DateTime(2023, 1, 2, 3, 4, 6, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(folder, "Práca", "text.txt")));
        Assert.Equal("sám", File.ReadAllText(Path.Combine(folder, "sám.txt")));
    }
}
