using System.Runtime.InteropServices;
using Finder.Core.Archives;
using Finder.Core.Images;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Finder.Shell;

/// <summary>
/// Rýchle akcie s obrázkami (ako vo Finderi): otočiť, previesť, zmenšiť, spojiť do PDF. Dekóduje Windows (WIC), takže
/// HEIC, WebP a AVIF fungujú, ak má systém ich kodek. Všetko beží mimo UI vlákna; pôvodný súbor mení len otočenie.
/// </summary>
public static class ImageActions
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".hif", ".avif",
    };

    /// <summary>Formáty, ktoré vie Windows aj zapísať, takže sa dajú otočiť na mieste.</summary>
    public static readonly HashSet<string> Rotatable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".tif", ".tiff",
    };

    public static bool IsJpegName(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jfif";

    // ---------------------------------------------------------------- otočenie

    /// <summary>Otočí súbor o 90°. JPEG bez straty kvality (orientácia EXIF), PNG, BMP a TIFF prepísaním pixelov.</summary>
    public static Task RotateAsync(string path, bool clockwise) => Task.Run(() => Guard(path, async () =>
    {
        var original = await File.ReadAllBytesAsync(path);
        var rotated = JpegOrientation.IsJpeg(original)
            ? JpegOrientation.With(original, JpegOrientation.Rotated(JpegOrientation.Read(original), clockwise))
            : await RotatePixelsAsync(original, clockwise);
        ReplaceContent(path, rotated);
        return true;
    }));

    private static async Task<byte[]> RotatePixelsAsync(byte[] original, bool clockwise)
    {
        if (original.AsSpan(0, Math.Min(original.Length, 4096)).IndexOf("acTL"u8) >= 0)
            throw new IOException(T("Animovaný obrázok sa otočiť nedá."));
        using var source = new MemoryStream(original, writable: false).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(source);
        if (decoder.FrameCount > 1) throw new IOException(T("Obrázok s viacerými stranami sa otočiť nedá."));
        using var result = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateForTranscodingAsync(result, decoder);   // zachová údaje aj hĺbku farieb
        encoder.BitmapTransform.Rotation = clockwise ? BitmapRotation.Clockwise90Degrees : BitmapRotation.Clockwise270Degrees;
        await encoder.FlushAsync();
        return await ToBytesAsync(result);
    }

    /// <summary>Nový obsah cez dočasný súbor: pri chybe ostane pôvodný. Práva, štítky (prúdy NTFS) a dátum vytvorenia ostanú.</summary>
    private static void ReplaceContent(string path, byte[] content)
    {
        var temp = Path.Combine(Path.GetDirectoryName(path)!, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            File.WriteAllBytes(temp, content);
            File.Replace(temp, path, null, ignoreMetadataErrors: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    // ---------------------------------------------------------------- prevod a zmenšenie

    /// <summary>
    /// Uloží kópiu vedľa originálu ako JPG alebo PNG, prípadne zmenšenú na <paramref name="maxSide"/> bodov. Vráti cestu
    /// ku kópii, alebo null, ak je obrázok už menší.
    /// </summary>
    public static Task<string?> ConvertAsync(string path, bool jpeg, int? maxSide = null, CancellationToken token = default) => Task.Run(() => Guard(path, async () =>
    {
        if (HeifImage.IsHeifName(path) && await DecodeHeifAsync(path) is { } photo)
        {
            if (maxSide is { } side && Math.Max(photo.Width, photo.Height) <= side) return null;
            token.ThrowIfCancellationRequested();
            var data = await EncodeAsync((photo.Bgra, photo.Width, photo.Height), jpeg, null, maxSide);
            return Save(path, jpeg && photo.Exif is { } exif ? JpegOrientation.WithExif(data, exif) : data, jpeg, maxSide, token);
        }
        using var file = OpenRead(path);
        using var source = file.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(source);
        if (maxSide is { } limit && Math.Max(decoder.PixelWidth, decoder.PixelHeight) <= limit) return null;
        var pixels = await DecodeAsync(decoder, maxSide);
        token.ThrowIfCancellationRequested();
        return Save(path, await EncodeAsync(pixels, jpeg, decoder), jpeg, maxSide, token);
    }), token);

    /// <summary>HEIC a AVIF cez libheif; ak ho nezvládne (neobvyklý formát), null = skúsi to kodek Windows.</summary>
    private static async Task<HeifImage?> DecodeHeifAsync(string path)
    {
        var data = await File.ReadAllBytesAsync(path);
        try
        {
            return HeifImage.Decode(data);
        }
        catch (Exception ex) when (ex is InvalidDataException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private static async Task<byte[]> EncodeAsync((byte[] Bgra, int Width, int Height) pixels, bool jpeg, BitmapDecoder? properties, int? maxSide = null)
    {
        if (jpeg) OnWhite(pixels.Bgra);
        using var result = new InMemoryRandomAccessStream();
        var options = new BitmapPropertySet();
        if (jpeg) options.Add("ImageQuality", new BitmapTypedValue(0.92f, PropertyType.Single));
        var encoder = await BitmapEncoder.CreateAsync(jpeg ? BitmapEncoder.JpegEncoderId : BitmapEncoder.PngEncoderId, result, options);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, jpeg ? BitmapAlphaMode.Ignore : BitmapAlphaMode.Straight,
            (uint)pixels.Width, (uint)pixels.Height, 96, 96, pixels.Bgra);
        if (maxSide is { } limit)
        {
            var scale = Math.Min(1, (double)limit / Math.Max(pixels.Width, pixels.Height));
            encoder.BitmapTransform.ScaledWidth = Math.Max(1, (uint)Math.Round(pixels.Width * scale));
            encoder.BitmapTransform.ScaledHeight = Math.Max(1, (uint)Math.Round(pixels.Height * scale));
            encoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Fant;
        }
        if (jpeg && properties is not null) await CopyPhotoPropertiesAsync(properties, encoder);
        await encoder.FlushAsync();
        return await ToBytesAsync(result);
    }

    /// <summary>Uloží kópiu vedľa originálu; existujúci súbor neprepíše.</summary>
    private static string Save(string path, byte[] content, bool jpeg, int? maxSide, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var name = Path.GetFileNameWithoutExtension(path) + (maxSide is null ? "" : $" {maxSide} px");
        var target = ArchivePacker.UniqueFile(Path.GetDirectoryName(path)!, name, jpeg ? ".jpg" : ".png");
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        output.Write(content);
        return target;
    }

    /// <summary>Dátum fotenia a fotoaparát prenesie do kópie; ak sa to nedá, kópia vznikne bez nich.</summary>
    private static async Task CopyPhotoPropertiesAsync(BitmapDecoder decoder, BitmapEncoder encoder)
    {
        foreach (var name in new[] { "System.Photo.DateTaken", "System.Photo.CameraManufacturer", "System.Photo.CameraModel" })
        {
            try
            {
                var values = await decoder.BitmapProperties.GetPropertiesAsync([name]);
                if (values.TryGetValue(name, out var value) && value.Value is not null)
                    await encoder.BitmapProperties.SetPropertiesAsync(new Dictionary<string, BitmapTypedValue> { [name] = value });
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
            }
        }
    }

    // ---------------------------------------------------------------- PDF

    /// <summary>Jeden PDF zo všetkých obrázkov v danom poradí, vedľa prvého z nich a s jeho názvom. Vráti cestu.</summary>
    public static Task<string> CreatePdfAsync(IReadOnlyList<string> paths, IProgress<double>? progress = null, CancellationToken token = default) => Task.Run(() =>
    {
        var target = ArchivePacker.UniqueFile(Path.GetDirectoryName(paths[0])!, Path.GetFileNameWithoutExtension(paths[0]), ".pdf");
        var temp = target + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                File.SetAttributes(temp, FileAttributes.Hidden);
                ImagePdf.Write(output, paths.Select((path, index) =>
                {
                    progress?.Report((double)index / paths.Count);
                    return Guard(path, () => PageAsync(path)).GetAwaiter().GetResult();
                }), token);
            }
            File.SetAttributes(temp, FileAttributes.Normal);
            File.Move(temp, target);
            return target;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }, token);

    private static async Task<PdfPage> PageAsync(string path)
    {
        if (IsJpegName(path) && PdfPage.FromJpeg(await File.ReadAllBytesAsync(path)) is { } page) return page;
        // Fotka z iPhonu ako JPEG: bezstratovo by mala v PDF desiatky MB.
        if (HeifImage.IsHeifName(path) && await DecodeHeifAsync(path) is { } photo
            && PdfPage.FromJpeg(await EncodeAsync((photo.Bgra, photo.Width, photo.Height), jpeg: true, null)) is { } photoPage) return photoPage;
        using var file = OpenRead(path);
        using var source = file.AsRandomAccessStream();
        var pixels = await DecodeAsync(await BitmapDecoder.CreateAsync(source), null);
        OnWhite(pixels.Bgra);
        var rgb = new byte[pixels.Width * pixels.Height * 3];
        for (int from = 0, to = 0; to < rgb.Length; from += 4, to += 3)
        {
            rgb[to] = pixels.Bgra[from + 2];
            rgb[to + 1] = pixels.Bgra[from + 1];
            rgb[to + 2] = pixels.Bgra[from];
        }
        return PdfPage.FromRgb(rgb, pixels.Width, pixels.Height);
    }

    // ---------------------------------------------------------------- spoločné

    /// <summary>Pixely BGRA v sRGB, otočené podľa údajov o fotení (EXIF aj HEIF), prípadne zmenšené.</summary>
    private static async Task<(byte[] Bgra, int Width, int Height)> DecodeAsync(BitmapDecoder decoder, int? maxSide)
    {
        uint width = decoder.PixelWidth, height = decoder.PixelHeight;
        var transform = new BitmapTransform();
        if (maxSide is { } limit && Math.Max(width, height) > limit)
        {
            var scale = (double)limit / Math.Max(width, height);
            width = Math.Max(1, (uint)Math.Round(width * scale));
            height = Math.Max(1, (uint)Math.Round(height * scale));
            transform.ScaledWidth = width;
            transform.ScaledHeight = height;
            transform.InterpolationMode = BitmapInterpolationMode.Fant;
        }
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        var swapped = decoder.OrientedPixelWidth != decoder.PixelWidth;
        return swapped ? (data.DetachPixelData(), (int)height, (int)width) : (data.DetachPixelData(), (int)width, (int)height);
    }

    /// <summary>Priehľadné miesta na biele pozadie (JPG a PDF priehľadnosť nemajú).</summary>
    private static void OnWhite(byte[] bgra)
    {
        for (var i = 0; i < bgra.Length; i += 4)
        {
            int alpha = bgra[i + 3];
            if (alpha == 255) continue;
            for (var c = i; c < i + 3; c++) bgra[c] = (byte)((bgra[c] * alpha + 255 * (255 - alpha) + 127) / 255);
            bgra[i + 3] = 255;
        }
    }

    private static FileStream OpenRead(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static async Task<byte[]> ToBytesAsync(InMemoryRandomAccessStream stream)
    {
        stream.Seek(0);
        using var copy = new MemoryStream();
        await stream.AsStreamForRead().CopyToAsync(copy);
        return copy.ToArray();
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Chyby kodekov (HRESULT) ako IOException s názvom súboru a zrozumiteľným dôvodom.</summary>
    private static async Task<TResult> Guard<TResult>(string path, Func<Task<TResult>> action)
    {
        const int componentNotFound = unchecked((int)0x88982F50);
        const int unknownFormat = unchecked((int)0x88982F07);
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex.HResult is componentNotFound or unknownFormat)
        {
            throw new IOException(F("„{0}“: Windows nemá kodek na tento formát obrázka, alebo je súbor poškodený.", Path.GetFileName(path)), ex);
        }
        catch (Exception ex) when (ex is COMException or InvalidDataException or ArgumentException)
        {
            throw new IOException(F("„{0}“ sa nepodarilo spracovať: {1}", Path.GetFileName(path), ex.Message), ex);
        }
    }
}
