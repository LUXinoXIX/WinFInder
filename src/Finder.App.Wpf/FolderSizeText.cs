using System.Collections.Concurrent;
using System.IO;
using System.Windows.Controls;
using Finder.Core.Models;

namespace FinderApp;

/// <summary>
/// Stĺpec Veľkosť v Zozname: veľkosť súboru, pri priečinku (ak je zapnuté „Počítať veľkosti priečinkov") súčet obsahu,
/// počítaný na pozadí a uložený v pamäti. Prechádza len metadáta (OneDrive nič nesťahuje), odkazy (reparse points) preskočí.
/// </summary>
public sealed class FolderSizeText : TextBlock
{
    private static readonly ConcurrentDictionary<string, long> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Limit = new(2);
    private static event EventHandler? Changed;

    private CancellationTokenSource? _cts;

    public FolderSizeText()
    {
        DataContextChanged += (_, _) => Update();
        Loaded += (_, _) =>
        {
            Changed += OnChanged;
            Update();
        };
        Unloaded += (_, _) =>
        {
            Changed -= OnChanged;
            _cts?.Cancel();
        };
    }

    /// <summary>Nastavenie sa zmenilo: všetky bunky sa prekreslia.</summary>
    public static void Refresh() => Changed?.Invoke(null, EventArgs.Empty);

    private void OnChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        _cts?.Cancel();
        if (DataContext is not FileSystemItem item)
        {
            Text = "";
            return;
        }
        if (!item.IsDirectory)
        {
            Text = MainWindow.FormatSize(item.Size);
            return;
        }
        if (!App.Settings.CalculateFolderSizes || item.FullPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(item.FullPath))
        {
            Text = "–";
            return;
        }
        if (Cache.TryGetValue(item.FullPath, out var known))
        {
            Text = MainWindow.FormatSize(known);
            return;
        }
        Text = "…";
        _cts = new CancellationTokenSource();
        _ = ComputeAsync(item.FullPath, _cts.Token);
    }

    private async Task ComputeAsync(string path, CancellationToken token)
    {
        try
        {
            await Limit.WaitAsync(token);
            long size;
            try
            {
                size = await Task.Run(() => Measure(path, token), token);
            }
            finally
            {
                Limit.Release();
            }
            Cache[path] = size;
            if (!token.IsCancellationRequested && DataContext is FileSystemItem current && current.FullPath == path)
                Text = MainWindow.FormatSize(size);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static long Measure(string root, CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false,
        };
        long total = 0;
        try
        {
            foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", options))
            {
                token.ThrowIfCancellationRequested();
                total += file.Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return total;
    }
}
