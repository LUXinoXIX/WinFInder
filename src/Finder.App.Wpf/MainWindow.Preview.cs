using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Finder.Core.Models;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>Náhľadový panel: skutočný náhľad súboru (obrázok, text, miniatúra zo Shellu), názov, typ a údaje.</summary>
public partial class MainWindow
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".jfif",
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".csv", ".json", ".xml", ".xaml", ".yml", ".yaml", ".ini", ".config", ".cs", ".csproj",
        ".js", ".ts", ".py", ".ps1", ".cmd", ".bat", ".sh", ".html", ".htm", ".css", ".sql", ".c", ".cpp", ".h", ".java",
    };

    private const long MaxImageBytes = 64L * 1024 * 1024;
    private const int MaxTextChars = 1500;

    private CancellationTokenSource? _previewCts;

    private void UpdatePreview()
    {
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        var item = _nav.PreviewItem;
        if (item is null)
        {
            PreviewContent.Visibility = Visibility.Collapsed;
            return;
        }

        PreviewContent.Visibility = Visibility.Visible;
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        PreviewText.Visibility = Visibility.Collapsed;
        PreviewFolderIcon.Visibility = item.IsDirectory ? Visibility.Visible : Visibility.Collapsed;
        PreviewFileIcon.Visibility = Visibility.Collapsed;

        PreviewName.Text = item.Name;
        PreviewRows.Children.Clear();

        if (item.IsDirectory)
        {
            var column = _nav.Columns.FirstOrDefault(c => SamePath(c.Path, item.FullPath));
            PreviewKind.Text = column is null ? "Priečinok" : $"Priečinok · {ItemCount(column.Items.Count)}";
        }
        else
        {
            var type = ShellInfo.GetTypeName(item.FullPath, isDirectory: false) ?? FallbackTypeName(item.Name);
            PreviewKind.Text = $"{type} · {FormatSize(item.Size)}";
        }

        if (item.Created is { } created) AddPreviewRow("Vytvorené", FormatDate(created));
        AddPreviewRow("Zmenené", FormatDate(item.Modified));
        if (CloudText(item.Cloud) is { } cloud) AddPreviewRow("OneDrive", cloud.Text, cloud.Glyph, cloud.BrushKey);

        OpenButton.Content = "Otvoriť";
        if (!item.IsDirectory) _ = LoadPreviewAsync(item, token);
    }

    private async Task LoadPreviewAsync(FileSystemItem item, CancellationToken token)
    {
        // Súbor „iba online" sa nikdy nečíta (stiahol by sa z OneDrive): len miniatúra z cache alebo ikona.
        var online = item.Cloud == CloudState.OnlineOnly;
        var ext = Path.GetExtension(item.Name);

        try
        {
            if (!online && ImageExtensions.Contains(ext) && item.Size <= MaxImageBytes)
            {
                var image = await Task.Run(() => DecodeImage(item.FullPath), token);
                if (token.IsCancellationRequested) return;
                if (image is not null)
                {
                    ShowImage(image.Value.Bitmap);
                    AddPreviewRow("Rozmery", $"{image.Value.Width} × {image.Value.Height}", insertAt: item.Created is null ? 1 : 2);
                    return;
                }
            }

            if (!online && TextExtensions.Contains(ext))
            {
                var text = await Task.Run(() => ReadTextStart(item.FullPath), token);
                if (token.IsCancellationRequested) return;
                if (text is not null)
                {
                    PreviewText.Text = text;
                    PreviewText.Visibility = Visibility.Visible;
                    return;
                }
            }

            var thumbnail = await ShellThumbnails.GetThumbnailAsync(item.FullPath, 256, cacheOnly: online, token);
            if (token.IsCancellationRequested) return;
            if (thumbnail is not null)
            {
                ShowImage(ToBitmapSource(thumbnail));
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or FileFormatException or OperationCanceledException or System.Runtime.InteropServices.COMException)
        {
            if (token.IsCancellationRequested) return;
        }

        PreviewFileIcon.Visibility = Visibility.Visible;
    }

    private void ShowImage(BitmapSource bitmap)
    {
        PreviewImage.Source = bitmap;
        PreviewImage.Visibility = Visibility.Visible;
    }

    private static (BitmapSource Bitmap, int Width, int Height)? DecodeImage(string path)
    {
        var bytes = File.ReadAllBytes(path);

        int width, height;
        using (var header = new MemoryStream(bytes, writable: false))
        {
            var decoder = BitmapDecoder.Create(header, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count == 0) return null;
            width = decoder.Frames[0].PixelWidth;
            height = decoder.Frames[0].PixelHeight;
        }

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = new MemoryStream(bytes, writable: false);
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height) image.DecodePixelWidth = Math.Min(width, 480);
        else image.DecodePixelHeight = Math.Min(height, 400);
        image.EndInit();
        image.Freeze();
        return (image, width, height);
    }

    private static string? ReadTextStart(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var buffer = new char[MaxTextChars];
        var read = reader.ReadBlock(buffer, 0, buffer.Length);
        var text = new string(buffer, 0, read);
        return text.Contains('\0') ? null : text;   // binárny obsah nezobrazovať
    }

    private static BitmapSource ToBitmapSource(ShellBitmap bitmap)
    {
        var format = bitmap.Premultiplied ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
        var source = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, format, null, bitmap.Pixels, bitmap.Stride);
        source.Freeze();
        return source;
    }

    private void AddPreviewRow(string label, string value, string? glyph = null, string? glyphBrushKey = null, int insertAt = -1)
    {
        var row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 7, 0, 7) };
        row.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        if (PreviewRows.Children.Count == 0 || insertAt == 0) row.BorderThickness = new Thickness(0, 1, 0, 1);

        var grid = new DockPanel();
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        DockPanel.SetDock(name, Dock.Left);
        grid.Children.Add(name);

        var valuePanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (glyph is not null)
        {
            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily(GlyphFont),
                FontSize = 13,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (glyphBrushKey is not null) icon.SetResourceReference(TextBlock.ForegroundProperty, glyphBrushKey);
            valuePanel.Children.Add(icon);
        }
        valuePanel.Children.Add(new TextBlock { Text = value, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(valuePanel);
        row.Child = grid;

        if (insertAt >= 0 && insertAt <= PreviewRows.Children.Count) PreviewRows.Children.Insert(insertAt, row);
        else PreviewRows.Children.Add(row);
    }

    private static (string Text, string Glyph, string BrushKey)? CloudText(CloudState state) => state switch
    {
        CloudState.OnlineOnly => ("Iba online", "", "FinderCloudBlueBrush"),
        CloudState.AvailableLocally => ("Dostupné v zariadení", "", "FinderCloudGreenBrush"),
        CloudState.AlwaysKeep => ("Vždy v tomto zariadení", "", "FinderCloudGreenBrush"),
        CloudState.Syncing => ("Synchronizuje sa", "", "FinderCloudBlueBrush"),
        _ => null,
    };

    private static string FormatDate(DateTimeOffset value)
    {
        var local = value.ToLocalTime().DateTime;
        if (local.Date == DateTime.Today) return $"Dnes {local:H:mm}";
        if (local.Date == DateTime.Today.AddDays(-1)) return $"Včera {local:H:mm}";
        return local.ToString("d. MMMM yyyy", Sk);
    }

    private static string FallbackTypeName(string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        return ext.Length > 0 ? $"Súbor {ext}" : "Súbor";
    }
}
