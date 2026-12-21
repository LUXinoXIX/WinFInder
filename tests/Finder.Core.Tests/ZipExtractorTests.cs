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
    public void Extracted_files_and_archive_are_not_held_open()
    {
        // Rozbalený inštalátor sa musí dať hneď spustiť, prepísať aj zmazať (žiadny otvorený súbor po rozbalení).
        var zip = MakeZip("Setup.zip", "Setup.exe");
        var folder = ZipExtractor.Extract(zip);
        var exe = Path.Combine(folder, "Setup.exe");
        using (new FileStream(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        using (new FileStream(zip, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        File.Delete(exe);
        Directory.Delete(folder);
        File.Delete(zip);
    }

    [Fact]
    public void Extracted_folder_can_be_moved_away_while_watched_and_after_watchers_are_released()
    {
        // Zmazanie do Koša = presun priečinka. Finder sleduje priečinky zobrazených stĺpcov (FileSystemWatcher),
        // aj rozbalený priečinok a jeho podpriečinok. Pred operáciou so súbormi sa sledovanie uvoľní.
        var zip = MakeZip("Projekt.zip", "Projekt/", "Projekt/sub/", "Projekt/sub/a.txt", "Projekt/b.txt");
        var folder = ZipExtractor.Extract(zip);
        var sub = Path.Combine(folder, "sub");
        var moved = Path.Combine(_dir, "presunuty");

        var watchers = new[] { new FileSystemWatcher(folder), new FileSystemWatcher(sub) };
        foreach (var w in watchers) w.EnableRaisingEvents = true;
        Exception? whileWatched = null;
        try
        {
            Directory.Move(folder, moved);
            Directory.Move(moved, folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            whileWatched = ex;
        }
        foreach (var w in watchers) w.Dispose();
        // Na Windows sledovaný podpriečinok bráni presunu (preto ho Finder pred operáciou uvoľní).
        if (OperatingSystem.IsWindows()) Assert.NotNull(whileWatched);

        Directory.Move(folder, moved);
        Directory.Delete(moved, recursive: true);
        File.Delete(zip);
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
