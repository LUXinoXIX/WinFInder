using System.IO.Compression;
using Finder.Core.Archives;

namespace Finder.Core.Tests;

public class ZipExtractorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zipx-" + Guid.NewGuid().ToString("N"));

    public ZipExtractorTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string MakeZip(string name, params string[] entries)
    {
        var path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            var e = zip.CreateEntry(entry);
            if (!entry.EndsWith('/'))
            {
                using var writer = new StreamWriter(e.Open());
                writer.Write("obsah " + entry);
            }
        }
        return path;
    }

    [Fact]
    public void Loose_files_go_to_folder_named_after_archive()
    {
        var zip = MakeZip("Fotky.zip", "a.txt", "sub/b.txt");
        var folder = ZipExtractor.Extract(zip);
        Assert.Equal(Path.Combine(_dir, "Fotky"), folder);
        Assert.True(File.Exists(Path.Combine(folder, "a.txt")));
        Assert.True(File.Exists(Path.Combine(folder, "sub", "b.txt")));
    }

    [Fact]
    public void Single_root_folder_with_archive_name_is_not_nested()
    {
        var zip = MakeZip("ADV.zip", "ADV/", "ADV/a.txt", "__MACOSX/ADV/._a.txt");
        var folder = ZipExtractor.Extract(zip);
        Assert.Equal(Path.Combine(_dir, "ADV"), folder);
        Assert.True(File.Exists(Path.Combine(folder, "a.txt")));
        Assert.False(Directory.Exists(Path.Combine(_dir, "__MACOSX")));
    }

    [Fact]
    public void Folder_is_always_named_after_archive()
    {
        var zip = MakeZip("ADV.zip", "Projekt/", "Projekt/a.txt");
        var folder = ZipExtractor.Extract(zip);
        Assert.Equal(Path.Combine(_dir, "ADV"), folder);
        Assert.True(File.Exists(Path.Combine(folder, "Projekt", "a.txt")));
        Assert.Equal(new[] { "ADV", "ADV.zip" }, Directory.GetFileSystemEntries(_dir).Select(Path.GetFileName).Order().ToArray());
    }

    [Fact]
    public void Existing_folder_gets_number()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Fotky"));
        var zip = MakeZip("Fotky.zip", "a.txt");
        Assert.Equal(Path.Combine(_dir, "Fotky 2"), ZipExtractor.Extract(zip));
        Assert.Equal(Path.Combine(_dir, "Fotky 3"), ZipExtractor.Extract(zip));
    }

    [Fact]
    public void Zip_slip_entries_are_skipped()
    {
        var zip = MakeZip("Zlý.zip", "../mimo.txt", "ok.txt");
        var folder = ZipExtractor.Extract(zip);
        Assert.True(File.Exists(Path.Combine(folder, "ok.txt")));
        Assert.False(File.Exists(Path.Combine(_dir, "mimo.txt")));
        Assert.Empty(Directory.GetDirectories(_dir, ".*"));   // dočasný priečinok zmizol
    }

    [Theory]
    [InlineData(new[] { "A/x", "A/y/z" }, "A")]
    [InlineData(new[] { "A/x", "B/y" }, null)]
    [InlineData(new[] { "x.txt" }, null)]
    [InlineData(new string[0], null)]
    public void Single_root_detection(string[] names, string? expected) =>
        Assert.Equal(expected, ZipExtractor.SingleRootFolder(names));
}
