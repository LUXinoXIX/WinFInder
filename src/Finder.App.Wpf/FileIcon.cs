using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Finder.Core.Models;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Systémová ikona súboru v riadku stĺpca (ako v Prieskumníkovi: .docx, .pdf, .lnk, .exe…).
/// Načíta sa asynchrónne na vlákne Shellu a uloží do cache podľa prípony (pri .exe/.lnk podľa cesty).
/// </summary>
public sealed class FileIcon : Image
{
    private static readonly ConcurrentDictionary<string, Task<ImageSource?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static readonly DependencyProperty ThumbnailProperty = DependencyProperty.Register(
        nameof(Thumbnail), typeof(bool), typeof(FileIcon), new PropertyMetadata(false));

    private static readonly ConcurrentDictionary<string, Task<ImageSource?>> Thumbnails = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Veľká miniatúra (zobrazenia Ikony a Galéria): obrázky, PDF, video… zo Shellu; inak ikona.</summary>
    public bool Thumbnail
    {
        get => (bool)GetValue(ThumbnailProperty);
        set => SetValue(ThumbnailProperty, value);
    }

    public FileIcon()
    {
        Width = 16;
        Height = 16;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        DataContextChanged += (_, _) => _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        Source = null;
        if (DataContext is not FileSystemItem { IsDirectory: false } item) return;

        var online = item.Cloud == CloudState.OnlineOnly;
        if (Thumbnail)
        {
            if (Thumbnails.Count > 2000) Thumbnails.Clear();
            var thumbTask = Thumbnails.GetOrAdd($"{item.FullPath}|{item.Modified.Ticks}", _ => LoadThumbnailAsync(item.FullPath, online));
            var thumb = thumbTask.IsCompleted ? thumbTask.Result : await thumbTask;
            if (ReferenceEquals(DataContext, item)) Source = thumb;
            return;
        }
        var key = ShellIcons.CacheKey(item.FullPath, online);
        var task = Cache.GetOrAdd(key, _ => LoadIconAsync(item.FullPath, online));
        var source = task.IsCompleted ? task.Result : await task;
        if (ReferenceEquals(DataContext, item)) Source = source;
    }

    private static async Task<ImageSource?> LoadThumbnailAsync(string path, bool online)
    {
        try
        {
            var bitmap = await ShellThumbnails.GetThumbnailAsync(path, 128, cacheOnly: online);
            return bitmap is null ? null : PreviewLoader.ToBitmapSource(bitmap);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException)
        {
            return null;
        }
    }

    private static Task<ImageSource?> LoadIconAsync(string path, bool online) =>
        ShellThread.Icons.RunAsync<ImageSource?>(() =>
        {
            var handle = ShellIcons.GetFileIcon(path, online);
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
        });
}
