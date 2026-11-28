using System.IO.Compression;
using Finder.Core.Archives;
using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public sealed class ZipFolderProviderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "finder-zip-" + Guid.NewGuid().ToString("N"));
    private readonly string _zip;

    public ZipFolderProviderTests()
    {
        Directory.CreateDirectory(_dir);
        _zip = Path.Combine(_dir, "archív.zip");
        using var archive = ZipFile.Open(_zip, ZipArchiveMode.Create);
        void Add(string name, string text)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
        Add("readme.txt", "ahoj");
        Add("docs/plán.md", "# plán");
        Add("docs/obrázky/a.png", "x");
        archive.CreateEntry("prázdny/");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // Testy bežia aj na Linuxe: cesty vnútri archívu používajú '\' ako vo Windows.
    private static bool Exists(string path) => File.Exists(path);

    [Fact]
    public void Split_finds_the_archive_and_the_inner_path()
    {
        Assert.Equal((_zip, "docs/obrázky"), ZipFolderProvider.Split(_zip + @"\docs\obrázky", Exists));
        Assert.Equal((_zip, ""), ZipFolderProvider.Split(_zip, Exists));
        Assert.Null(ZipFolderProvider.Split(_dir, Exists));
    }

    [Fact]
    public async Task Lists_the_root_and_subfolders_of_the_archive()
    {
        var provider = new ZipFolderProvider(new FakeFolderProvider(), Exists);
        var root = new List<string>();
        await foreach (var item in provider.EnumerateAsync(_zip, false)) root.Add((item.IsDirectory ? "d:" : "f:") + item.Name);
        Assert.Equal(new[] { "d:docs", "d:prázdny", "f:readme.txt" }, root.OrderBy(x => x));

        var docs = new List<string>();
        await foreach (var item in provider.EnumerateAsync(_zip + @"\docs", false)) docs.Add(item.FullPath);
        Assert.Equal(new[] { _zip + @"\docs\obrázky", _zip + @"\docs\plán.md" }, docs.OrderBy(x => x));
    }

    [Fact]
    public async Task Navigator_opens_a_zip_like_a_folder()
    {
        if (!OperatingSystem.IsWindows()) return;   // navigátor pracuje s cestami Windowsu (CI beží na Windows)
        var nav = new ColumnNavigator(new ZipFolderProvider(new FakeFolderProvider(), Exists));
        await nav.OpenAsync(_zip);
        Assert.Equal(new[] { "docs", "prázdny", "readme.txt" }, nav.Columns[0].Items.Select(i => i.Name));
        await nav.SelectAsync(0, nav.Columns[0].Items[0]);
        Assert.Equal(2, nav.Columns.Count);
        Assert.Contains(nav.Columns[1].Items, i => i.Name == "plán.md");
    }

    [Fact]
    public async Task Extract_writes_one_file_to_temp()
    {
        var path = await ZipFolderProvider.ExtractAsync(_zip + @"\docs\plán.md", Path.Combine(_dir, "tmp"), Exists);
        Assert.Equal("# plán", File.ReadAllText(path));
    }

    [Fact]
    public async Task Missing_folder_inside_archive_throws_not_found()
    {
        var provider = new ZipFolderProvider(new FakeFolderProvider(), Exists);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
        {
            await foreach (var _ in provider.EnumerateAsync(_zip + @"\nie", false)) { }
        });
    }
}
