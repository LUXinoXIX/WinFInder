using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Finder.Core.Images;
using Finder.Core.Models;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>Výsledok načítania náhľadu: obrázok (s rozmermi), text, alebo nič (zobrazí sa ikona).</summary>
public sealed record PreviewResult(BitmapSource? Image, string? Text, int PixelWidth = 0, int PixelHeight = 0)
{
    public bool IsPhoto => Image is not null && PixelWidth > 0;
}

/// <summary>
/// Spoločné načítanie náhľadu pre náhľadový panel aj Quick Look. Nikdy na UI vlákne.
/// Súbory „iba online" (OneDrive) sa nečítajú: len miniatúra z cache Shellu alebo ikona.
/// </summary>
public static class PreviewLoader
{
    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".jfif",
        ".heic", ".heif", ".hif", ".avif",   // Finder.Core.Images.HeifImage
    };

    public static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".csv", ".json", ".xml", ".xaml", ".yml", ".yaml", ".ini", ".config", ".cs", ".csproj",
        ".js", ".ts", ".py", ".ps1", ".cmd", ".bat", ".sh", ".html", ".htm", ".css", ".sql", ".c", ".cpp", ".h", ".java",
        ".reg", ".inf", ".toml", ".gitignore", ".props", ".targets", ".sln",
    };

    /// <summary>Video a zvuk: Quick Look ich prehrá (Media Foundation cez MediaElement, kodeky zo systému).</summary>
    public static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".3gp", ".mpg", ".mpeg", ".ts", ".m2ts",
        ".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".ogg", ".opus",
    };

    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".ogg", ".opus",
    };

    /// <summary>Webové stránky: Quick Look ich vykreslí (preview handler), panel náhľadu ukáže začiatok kódu.</summary>
    public static readonly HashSet<string> WebExtensions = new(StringComparer.OrdinalIgnoreCase) { ".html", ".htm", ".mht", ".mhtml", ".xhtml", ".svg" };

    private const long MaxImageBytes = 64L * 1024 * 1024;

    /// <param name="maxPixels">Najväčší rozmer dekódovaného obrázka (panel ~480, Quick Look ~1600).</param>
    /// <param name="maxTextChars">Koľko znakov textu načítať.</param>
    public static async Task<PreviewResult?> LoadAsync(FileSystemItem item, int maxPixels, int maxTextChars, CancellationToken token)
    {
        if (item.IsDirectory || Finder.Core.Remote.RemotePath.IsRemote(item.FullPath)) return null;   // zo servera sa kvôli náhľadu nesťahuje
        var online = item.Cloud == CloudState.OnlineOnly;
        var ext = Path.GetExtension(item.Name);

        try
        {
            if (!online && ImageExtensions.Contains(ext) && item.Size <= MaxImageBytes)
            {
                var image = await Task.Run(() => DecodeImage(item.FullPath, maxPixels), token);
                if (image is not null) return image;
            }

            if (!online && TextExtensions.Contains(ext))
            {
                var text = await Task.Run(() => ReadTextStart(item.FullPath, maxTextChars), token);
                if (text is not null) return new PreviewResult(null, text);
            }

            var thumbnail = await ShellThumbnails.GetThumbnailAsync(item.FullPath, Math.Min(maxPixels, 1024), cacheOnly: online, token);
            if (thumbnail is not null) return new PreviewResult(ToBitmapSource(thumbnail), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
        }
        return null;
    }

    private static PreviewResult? DecodeImage(string path, int maxPixels)
    {
        var bytes = File.ReadAllBytes(path);
        if (HeifImage.IsHeifName(path)) return DecodeHeif(bytes, maxPixels) is { } heif ? new PreviewResult(heif.Image, null, heif.Width, heif.Height) : null;

        int width, height;
        using (var header = new MemoryStream(bytes, writable: false))
        {
            var decoder = BitmapDecoder.Create(header, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count == 0) return null;
            width = decoder.Frames[0].PixelWidth;
            height = decoder.Frames[0].PixelHeight;
        }
        var orientation = JpegOrientation.Read(bytes);

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = new MemoryStream(bytes, writable: false);
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height) image.DecodePixelWidth = Math.Min(width, maxPixels);
        else image.DecodePixelHeight = Math.Min(height, maxPixels);
        image.EndInit();
        image.Freeze();
        if (JpegOrientation.SwapsSides(orientation)) (width, height) = (height, width);
        return new PreviewResult(Oriented(image, orientation), null, width, height);
    }

    /// <summary>HEIC a AVIF: priložený dekodér, nie kodek Windows. Null = nezvládol to (skúsi sa miniatúra Shellu).</summary>
    private static (BitmapSource Image, int Width, int Height)? DecodeHeif(byte[] bytes, int maxPixels)
    {
        try
        {
            var photo = HeifImage.Decode(bytes, maxPixels);
            var image = BitmapSource.Create(photo.Width, photo.Height, 96, 96, PixelFormats.Bgra32, null, photo.Bgra, photo.Width * 4);
            image.Freeze();
            return (image, photo.OriginalWidth, photo.OriginalHeight);
        }
        catch (Exception ex) when (ex is InvalidDataException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Fotka na výšku je v súbore často uložená na šírku a otočí ju až údaj EXIF (WPF ho sám nepoužije).</summary>
    internal static BitmapSource Oriented(BitmapSource image, int orientation)
    {
        var matrix = orientation switch
        {
            2 => new Matrix(-1, 0, 0, 1, 0, 0),
            3 => new Matrix(-1, 0, 0, -1, 0, 0),
            4 => new Matrix(1, 0, 0, -1, 0, 0),
            5 => new Matrix(0, 1, 1, 0, 0, 0),
            6 => new Matrix(0, 1, -1, 0, 0, 0),
            7 => new Matrix(0, -1, -1, 0, 0, 0),
            8 => new Matrix(0, -1, 1, 0, 0, 0),
            _ => Matrix.Identity,
        };
        if (matrix.IsIdentity) return image;
        var result = new TransformedBitmap(image, new MatrixTransform(matrix));
        result.Freeze();
        return result;
    }

    /// <summary>Malá miniatúra obrázka (dekóduje sa rovno do malej veľkosti, súbor sa nenačíta celý do pamäte).</summary>
    public static ImageSource? DecodeThumbnail(string path, int maxPixels)
    {
        if (HeifImage.IsHeifName(path)) return DecodeHeif(File.ReadAllBytes(path), maxPixels)?.Image;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = maxPixels;
        image.EndInit();
        image.Freeze();
        stream.Position = 0;
        var header = new byte[(int)Math.Min(stream.Length, 1 << 17)];   // EXIF je na začiatku súboru, najviac 64 kB
        stream.ReadExactly(header);
        return Oriented(image, JpegOrientation.Read(header));
    }

    private static string? ReadTextStart(string path, int maxChars)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var buffer = new char[maxChars];
        var read = reader.ReadBlock(buffer, 0, buffer.Length);
        var text = new string(buffer, 0, read);
        return text.Contains('\0') ? null : text;   // binárny obsah nezobrazovať
    }

    public static BitmapSource ToBitmapSource(ShellBitmap bitmap)
    {
        var format = bitmap.Premultiplied ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
        var source = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, format, null, bitmap.Pixels, bitmap.Stride);
        source.Freeze();
        return source;
    }
}
