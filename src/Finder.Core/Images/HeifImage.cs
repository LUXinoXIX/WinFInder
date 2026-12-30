using System.Runtime.InteropServices;

namespace Finder.Core.Images;

/// <summary>
/// Fotky HEIC / HEIF z iPhonu a obrázky AVIF. Dekóduje priložená knižnica libheif, takže netreba platené rozšírenie HEVC
/// z Microsoft Store. Výsledok je už otočený a vo farbách sRGB. Súbor sa nečíta zo siete ani nemení.
/// </summary>
public sealed class HeifImage
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".heic", ".heif", ".hif", ".avif" };

    public static bool IsHeifName(string path) => Extensions.Contains(Path.GetExtension(path));

    private HeifImage(byte[] bgra, int width, int height, int originalWidth, int originalHeight, byte[]? exif)
    {
        Bgra = bgra;
        Width = width;
        Height = height;
        OriginalWidth = originalWidth;
        OriginalHeight = originalHeight;
        Exif = exif;
    }

    /// <summary>Pixely BGRA (nepremultiplikované), riadky bez výplne.</summary>
    public byte[] Bgra { get; }
    public int Width { get; }
    public int Height { get; }

    /// <summary>Rozmery celej fotky (keď sa čítala len miniatúra alebo zmenšenina).</summary>
    public int OriginalWidth { get; }
    public int OriginalHeight { get; }

    /// <summary>Údaje o fotení ako hlavička TIFF (dátum, fotoaparát, GPS), alebo null.</summary>
    public byte[]? Exif { get; }

    /// <summary>Dekóduje hlavný obrázok.</summary>
    /// <param name="maxPixels">
    /// Na náhľad: zmenší na celočíselný zlomok, kým je dlhšia strana aspoň taká veľká; ak je v súbore dosť veľká
    /// miniatúra, prečíta sa len tá (rýchle ikonky). Null = plné rozlíšenie.
    /// </param>
    public static HeifImage Decode(byte[] file, int? maxPixels = null)
    {
        var pinned = GCHandle.Alloc(file, GCHandleType.Pinned);
        nint context = 0, handle = 0, small = 0;
        try
        {
            context = heif_context_alloc();
            if (context == 0) throw new InvalidDataException("libheif");
            Check(heif_context_read_from_memory_without_copy(context, pinned.AddrOfPinnedObject(), (nuint)file.Length, 0));
            Check(heif_context_get_primary_image_handle(context, out handle));
            int width = heif_image_handle_get_width(handle), height = heif_image_handle_get_height(handle);
            if (maxPixels is { } limit && Math.Max(width, height) > limit) small = Thumbnail(handle, limit, width, height);
            var (bgra, w, h) = Pixels(small != 0 ? small : handle, maxPixels);
            if (IsDisplayP3(handle)) DisplayP3ToSrgb(bgra);
            return new HeifImage(bgra, w, h, width, height, maxPixels is null ? ReadExif(handle) : null);
        }
        finally
        {
            if (small != 0) heif_image_handle_release(small);
            if (handle != 0) heif_image_handle_release(handle);
            if (context != 0) heif_context_free(context);
            pinned.Free();
        }
    }

    /// <summary>Najmenšia vložená miniatúra, ktorá stačí a má rovnaký pomer strán ako fotka; inak 0.</summary>
    private static nint Thumbnail(nint handle, int wanted, int width, int height)
    {
        var count = heif_image_handle_get_number_of_thumbnails(handle);
        if (count is <= 0 or > 64) return 0;
        var ids = new uint[count];
        count = heif_image_handle_get_list_of_thumbnail_IDs(handle, ids, count);
        nint best = 0;
        var bestSide = int.MaxValue;
        for (var i = 0; i < count; i++)
        {
            if (heif_image_handle_get_thumbnail(handle, ids[i], out var candidate).Code != 0 || candidate == 0) continue;
            int w = heif_image_handle_get_width(candidate), h = heif_image_handle_get_height(candidate);
            var side = Math.Max(w, h);
            var sameShape = h > 0 && Math.Abs((double)w / h - (double)width / height) < 0.05;
            if (side >= wanted && side < bestSide && sameShape)
            {
                if (best != 0) heif_image_handle_release(best);
                (best, bestSide) = (candidate, side);
            }
            else heif_image_handle_release(candidate);
        }
        return best;
    }

    private static (byte[] Bgra, int Width, int Height) Pixels(nint handle, int? maxPixels)
    {
        const int rgb = 1, interleavedRgba = 11, channelInterleaved = 10;
        nint image = 0;
        try
        {
            Check(heif_decode_image(handle, out image, rgb, interleavedRgba, 0));
            int width = heif_image_get_width(image, channelInterleaved), height = heif_image_get_height(image, channelInterleaved);
            var plane = heif_image_get_plane_readonly(image, channelInterleaved, out var stride);
            if (plane == 0 || width <= 0 || height <= 0) throw new InvalidDataException("libheif");
            var factor = maxPixels is { } limit ? Math.Max(1, Math.Max(width, height) / Math.Max(1, limit)) : 1;
            int w = Math.Max(1, width / factor), h = Math.Max(1, height / factor);
            var result = new byte[checked(w * h * 4)];
            var line = new byte[width * 4];
            var sums = new int[w * 4];
            int rows = Math.Min(factor, height), columns = Math.Min(factor, width), area = rows * columns;
            for (var y = 0; y < h; y++)
            {
                Array.Clear(sums);
                for (var sy = 0; sy < rows; sy++)
                {
                    Marshal.Copy(plane + (nint)(y * factor + sy) * stride, line, 0, line.Length);
                    for (var x = 0; x < w; x++)
                        for (var sx = 0; sx < columns; sx++)
                            for (var c = 0; c < 4; c++) sums[x * 4 + c] += line[(x * factor + sx) * 4 + c];
                }
                for (var x = 0; x < w; x++)
                {
                    var at = (y * w + x) * 4;
                    result[at] = (byte)(sums[x * 4 + 2] / area);
                    result[at + 1] = (byte)(sums[x * 4 + 1] / area);
                    result[at + 2] = (byte)(sums[x * 4] / area);
                    result[at + 3] = (byte)(sums[x * 4 + 3] / area);
                }
            }
            return (result, w, h);
        }
        finally
        {
            if (image != 0) heif_image_release(image);
        }
    }

    private static byte[]? ReadExif(nint handle)
    {
        var ids = new uint[1];
        if (heif_image_handle_get_list_of_metadata_block_IDs(handle, "Exif", ids, 1) < 1) return null;
        var size = (long)heif_image_handle_get_metadata_size(handle, ids[0]);
        if (size is < 12 or > 1 << 20) return null;
        var data = new byte[size];
        if (heif_image_handle_get_metadata(handle, ids[0], data).Code != 0) return null;
        // Prvé 4 bajty: kde za nimi začína hlavička TIFF (iPhone má pred ňou ešte „Exif\0\0").
        var start = 4 + (long)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data);
        if (start + 8 > size) return null;
        var tiff = data[(int)start..];
        return tiff.AsSpan(0, 2).SequenceEqual("II"u8) || tiff.AsSpan(0, 2).SequenceEqual("MM"u8) ? tiff : null;
    }

    // ---------------------------------------------------------------- farby

    private static bool IsDisplayP3(nint handle)
    {
        var size = (long)heif_image_handle_get_raw_color_profile_size(handle);
        if (size is < 128 or > 1 << 20) return false;
        var profile = new byte[size];
        if (heif_image_handle_get_raw_color_profile(handle, profile).Code != 0) return false;
        return profile.AsSpan().IndexOf("D\0i\0s\0p\0l\0a\0y\0 \0P\03"u8) >= 0;   // názov v ICC je UTF-16
    }

    /// <summary>iPhone fotí v Display P3; bez prevodu by boli farby mdlé. Rovnaká krivka ako sRGB, iné základné farby.</summary>
    internal static void DisplayP3ToSrgb(byte[] bgra)
    {
        var linear = new float[256];
        for (var i = 0; i < 256; i++)
        {
            var v = i / 255.0;
            linear[i] = (float)(v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4));
        }
        var encoded = new byte[4097];
        for (var i = 0; i < encoded.Length; i++)
        {
            var v = i / 4096.0;
            encoded[i] = (byte)Math.Round(255 * (v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055));
        }
        byte Encode(float v) => encoded[(int)(Math.Clamp(v, 0f, 1f) * 4096f + 0.5f)];
        Parallel.For(0, (bgra.Length / 4 + 65535) / 65536, block =>
        {
            var end = Math.Min(bgra.Length, (block + 1) * 65536 * 4);
            for (var i = block * 65536 * 4; i < end; i += 4)
            {
                float b = linear[bgra[i]], g = linear[bgra[i + 1]], r = linear[bgra[i + 2]];
                bgra[i + 2] = Encode(1.2249402f * r - 0.2249402f * g);
                bgra[i + 1] = Encode(-0.0420570f * r + 1.0420570f * g);
                bgra[i] = Encode(-0.0196376f * r - 0.0786361f * g + 1.0982736f * b);
            }
        });
    }

    // ---------------------------------------------------------------- libheif (C API)

    private static void Check(HeifError error)
    {
        if (error.Code != 0) throw new InvalidDataException(Marshal.PtrToStringUTF8(error.Message) ?? "libheif");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HeifError
    {
        public int Code;
        public int Subcode;
        public nint Message;
    }

    private const string Library = "heif";   // heif.dll, na Linuxe (testy) libheif.so

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint heif_context_alloc();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void heif_context_free(nint context);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern HeifError heif_context_read_from_memory_without_copy(nint context, nint data, nuint size, nint options);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern HeifError heif_context_get_primary_image_handle(nint context, out nint handle);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void heif_image_handle_release(nint handle);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_handle_get_width(nint handle);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_handle_get_height(nint handle);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_handle_get_number_of_thumbnails(nint handle);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_handle_get_list_of_thumbnail_IDs(nint handle, [Out] uint[] ids, int count);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern HeifError heif_image_handle_get_thumbnail(nint handle, uint id, out nint thumbnail);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern HeifError heif_decode_image(nint handle, out nint image, int colorspace, int chroma, nint options);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void heif_image_release(nint image);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_get_width(nint image, int channel);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_get_height(nint image, int channel);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint heif_image_get_plane_readonly(nint image, int channel, out int stride);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int heif_image_handle_get_list_of_metadata_block_IDs(nint handle, [MarshalAs(UnmanagedType.LPStr)] string type, [Out] uint[] ids, int count);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nuint heif_image_handle_get_metadata_size(nint handle, uint id);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern HeifError heif_image_handle_get_metadata(nint handle, uint id, [Out] byte[] data);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nuint heif_image_handle_get_raw_color_profile_size(nint handle);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern HeifError heif_image_handle_get_raw_color_profile(nint handle, [Out] byte[] data);
}
