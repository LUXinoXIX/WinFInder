using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Finder.Core.Models;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Systémová ikona súboru (ako v Prieskumníkovi, podľa programu priradeného k prípone) alebo miniatúra.
/// Všetko sa načíta asynchrónne mimo UI vlákna; nepotrebné požiadavky (riadok zmizol z obrazovky) sa zrušia.
/// </summary>
public sealed class FileIcon : Image
{
    /// <summary>Hotové ikony podľa prípony (pri .exe/.lnk podľa cesty) a veľkosti.</summary>
    private static readonly ConcurrentDictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Hotové miniatúry (cesta + čas zmeny). Ukladajú sa len dokončené, nie zrušené.</summary>
    private static readonly ConcurrentDictionary<string, ImageSource?> Thumbnails = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Najviac 2 obrázky sa naraz dekódujú priamo (keď Shell miniatúru nedá).</summary>
    private static readonly SemaphoreSlim DecodeGate = new(2);

    public static readonly DependencyProperty ThumbnailProperty = DependencyProperty.Register(
        nameof(Thumbnail), typeof(bool), typeof(FileIcon), new PropertyMetadata(false, (d, e) => { _ = ((FileIcon)d).LoadAsync(); }));

    private CancellationTokenSource? _cts;

    /// <summary>Veľká miniatúra (zobrazenia Ikony a Galéria): obrázky, PDF, video… zo Shellu; inak ikona.</summary>
    public bool Thumbnail
    {
        get => (bool)GetValue(ThumbnailProperty);
        set => SetValue(ThumbnailProperty, value);
    }

    public FileIcon()
    {
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        DataContextChanged += (_, _) => _ = LoadAsync();
        Unloaded += (_, _) => _cts?.Cancel();
        Loaded += (_, _) =>
        {
            if (Source is null) _ = LoadAsync();
        };
    }

    /// <summary>Veľkosť v pixeloch podľa rozmeru prvku a DPI (ostrá ikona aj pri 150 %).</summary>
    private int PixelSize()
    {
        var dip = double.IsNaN(Width) ? 16 : Width;
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.5;
        var pixels = (int)Math.Ceiling(dip * scale);
        return pixels <= 16 ? 16 : pixels <= 24 ? 24 : pixels <= 32 ? 32 : pixels <= 48 ? 48 : pixels <= 64 ? 64 : pixels <= 96 ? 96 : 256;
    }

    private async Task LoadAsync()
    {
        _cts?.Cancel();
        Source = null;
        if (DataContext is not FileSystemItem { IsDirectory: false } item) return;
        var cts = _cts = new CancellationTokenSource();
        var token = cts.Token;
        var size = PixelSize();

        try
        {
            if (Thumbnail)
            {
                var key = $"{item.FullPath}|{item.Modified.Ticks}|{size}";
                if (!Thumbnails.TryGetValue(key, out var thumb))
                {
                    thumb = await LoadThumbnailAsync(item, size, token);
                    if (token.IsCancellationRequested) return;
                    if (Thumbnails.Count > 3000) Thumbnails.Clear();
                    Thumbnails[key] = thumb;
                }
                if (!ReferenceEquals(DataContext, item)) return;
                if (thumb is not null)
                {
                    Source = thumb;
                    return;
                }
                // Typ bez miniatúry: ikona v rovnakej veľkosti.
            }

            var iconKey = ShellIcons.CacheKey(item.FullPath, item.Cloud == CloudState.OnlineOnly) + "|" + size;
            if (!Icons.TryGetValue(iconKey, out var icon))
            {
                icon = await LoadIconAsync(item, size, token);
                if (token.IsCancellationRequested) return;
                Icons[iconKey] = icon;
            }
            if (ReferenceEquals(DataContext, item)) Source = icon;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task<ImageSource?> LoadThumbnailAsync(FileSystemItem item, int size, CancellationToken token)
    {
        var online = item.Cloud == CloudState.OnlineOnly;
        try
        {
            // Najprv miniatúra Shellu (cache Windowsu, rýchle, malé) – aj pre fotky; celý súbor sa nečíta.
            var bitmap = await ShellThumbnails.GetThumbnailOnlyAsync(item.FullPath, Math.Max(size, 96), cacheOnly: online, token);
            if (bitmap is not null) return PreviewLoader.ToBitmapSource(bitmap);

            if (online || !PreviewLoader.ImageExtensions.Contains(Path.GetExtension(item.Name))) return null;
            await DecodeGate.WaitAsync(token);
            try
            {
                return await Task.Run(() => PreviewLoader.DecodeThumbnail(item.FullPath, Math.Max(size, 96)), token);
            }
            finally
            {
                DecodeGate.Release();
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or IOException
                                       or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            return null;
        }
    }

    /// <summary>Ikona ako v Prieskumníkovi (IShellItemImageFactory); ak zlyhá, ikona podľa prípony (SHGetFileInfo).</summary>
    private static async Task<ImageSource?> LoadIconAsync(FileSystemItem item, int size, CancellationToken token)
    {
        try
        {
            if (Path.Exists(item.FullPath))
            {
                var bitmap = await ShellThumbnails.GetFileIconAsync(item.FullPath, size, token);
                if (bitmap is not null) return PreviewLoader.ToBitmapSource(bitmap);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException)
        {
        }

        var online = item.Cloud == CloudState.OnlineOnly;
        return await ShellThread.Icons.RunAsync<ImageSource?>(() =>
        {
            var handle = ShellIcons.GetFileIcon(item.FullPath, online);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                ShellIcons.DestroyIcon(handle);
            }
        }, token);
    }
}
