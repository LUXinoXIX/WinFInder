using System.IO;
using System.Text;
using Finder.Core.History;
using Xunit;

namespace Finder.Core.Tests;

public sealed class HistoryLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "finder-history-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static readonly DateTimeOffset T = new(2026, 11, 28, 17, 5, 9, 123, TimeSpan.FromHours(1));

    [Fact]
    public void JsonLine_HasDocumentedFields_AndReadableDiacritics()
    {
        var line = new HistoryEntry(T, HistoryKind.File, @"C:\Users\Ján\Dokumenty\Zmluva.pdf", "Zmluva.pdf").ToJsonLine();
        Assert.Equal("{\"time\":\"2026-11-28T17:05:09.123+01:00\",\"kind\":\"file\",\"path\":\"C:\\\\Users\\\\Ján\\\\Dokumenty\\\\Zmluva.pdf\","
                     + "\"name\":\"Zmluva.pdf\",\"app\":\"FinderForWindows\"}", line);
    }

    [Fact]
    public void JsonLine_IncludesOpened_OnlyWhenSet()
    {
        var line = new HistoryEntry(T, HistoryKind.File, @"C:\a.zip\b.txt", "b.txt", @"C:\Temp\b.txt").ToJsonLine();
        Assert.Contains("\"opened\":\"C:\\\\Temp\\\\b.txt\"", line);
        Assert.DoesNotContain("opened", new HistoryEntry(T, HistoryKind.Folder, @"C:\a", "a").ToJsonLine());
    }

    [Fact]
    public void Parse_RoundTrips_AndSkipsGarbage()
    {
        var entry = new HistoryEntry(T, HistoryKind.Folder, @"D:\Projekty", "Projekty");
        Assert.Equal(entry, HistoryEntry.Parse(entry.ToJsonLine()));
        Assert.Null(HistoryEntry.Parse("{\"time\":\"2026-11-28T17:05"));
        Assert.Null(HistoryEntry.Parse("{}"));
    }

    [Fact]
    public void Append_WritesUtf8WithoutBom_OneLinePerEntry()
    {
        var log = new HistoryLog(_dir);
        log.Append(new HistoryEntry(T, HistoryKind.Folder, @"C:\Á", "Á"));
        log.Append(new HistoryEntry(T, HistoryKind.File, @"C:\Á\b.txt", "b.txt"));
        var bytes = File.ReadAllBytes(log.FilePath);
        Assert.NotEqual(0xEF, bytes[0]);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Equal(2, text.Count(c => c == '\n'));
        Assert.DoesNotContain("\r", text);
        Assert.Equal(2, log.ReadAll().Count);
    }

    [Fact]
    public void Append_SkipsSameFolderTwiceInARow_ButNotAfterFile()
    {
        var log = new HistoryLog(_dir);
        Assert.True(log.Append(new HistoryEntry(T, HistoryKind.Folder, @"C:\A", "A")));
        Assert.False(log.Append(new HistoryEntry(T, HistoryKind.Folder, @"c:\a", "a")));
        Assert.True(log.Append(new HistoryEntry(T, HistoryKind.File, @"C:\A\x.txt", "x.txt")));
        Assert.True(log.Append(new HistoryEntry(T, HistoryKind.Folder, @"C:\A", "A")));
        Assert.Equal(3, log.ReadAll().Count);
    }

    [Fact]
    public void Append_RotatesWhenTooBig_AndReadAllKeepsOrder()
    {
        var log = new HistoryLog(_dir, maxBytes: 200);
        for (var i = 0; i < 6; i++) log.Append(new HistoryEntry(T.AddSeconds(i), HistoryKind.File, $@"C:\f{i}.txt", $"f{i}.txt"));
        Assert.True(File.Exists(log.RotatedPath));
        Assert.True(new FileInfo(log.FilePath).Length < 400);
        var all = log.ReadAll();
        Assert.Equal(all.OrderBy(e => e.Time).ToList(), all);
        Assert.Equal(@"C:\f5.txt", all[^1].Path);
    }

    [Fact]
    public void ReadAll_SkipsPartialLastLine()
    {
        var log = new HistoryLog(_dir);
        log.Append(new HistoryEntry(T, HistoryKind.File, @"C:\a.txt", "a.txt"));
        File.AppendAllText(log.FilePath, "{\"time\":\"20");
        Assert.Single(log.ReadAll());
    }
}
