using Finder.Core.Storage;

namespace Finder.Core.Tests;

public sealed class DiskUsageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("finder-usage").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string relative, int size)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    [Fact]
    public void Sums_folders_and_sorts_from_the_largest()
    {
        Write("a.bin", 100);
        Write("Video/film.mp4", 5000);
        Write("Video/Stare/x.mp4", 700);
        Write("Fotky/1.jpg", 300);

        var result = DiskUsage.Scan(_root);

        Assert.Equal(6100, result.Root.Size);
        Assert.Equal(4, result.Root.Files);
        Assert.Equal(new[] { "Video", "Fotky", "a.bin" }, result.Root.Children.Select(c => c.Name));
        Assert.Equal(5700, result.Root.Children[0].Size);
        Assert.Same(result.Root, result.Root.Children[0].Parent);
        Assert.Equal(new[] { "film.mp4", "x.mp4", "1.jpg", "a.bin" }, result.LargestFiles.Select(f => f.Name));
        Assert.Equal(0, result.Skipped);
    }

    [Fact]
    public void Small_files_over_the_limit_are_counted_together()
    {
        for (var i = 1; i <= DiskUsage.FilesPerFolder + 5; i++) Write($"f{i}.bin", i);

        var root = DiskUsage.Scan(_root).Root;

        Assert.Equal(DiskUsage.FilesPerFolder, root.Children.Count);
        Assert.Equal(5, root.OtherFiles);
        Assert.Equal(1 + 2 + 3 + 4 + 5, root.OtherSize);
        Assert.Equal(root.Size, root.Children.Sum(c => c.Size) + root.OtherSize);
        Assert.Equal(DiskUsage.FilesPerFolder + 5, root.Children[0].Size);
    }

    [Fact]
    public void Links_to_other_folders_are_not_followed()
    {
        Write("Skutocny/a.bin", 1000);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_root, "Odkaz"), Path.Combine(_root, "Skutocny"));
        }
        catch (IOException)
        {
            return;   // Windows bez práva vytvárať odkazy
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
        Assert.Equal(1000, DiskUsage.Scan(_root).Root.Size);
    }

    [Fact]
    public async Task Scan_can_be_cancelled()
    {
        Write("a.bin", 1);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DiskUsage.ScanAsync(_root, null, cts.Token));
    }
}
