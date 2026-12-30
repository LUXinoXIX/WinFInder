using System.Buffers.Binary;

namespace Finder.Core.Images;

/// <summary>
/// Orientácia JPEG (EXIF 0x0112). Otočenie fotky zmení len túto hodnotu: obrazové dáta sa nedotknú, takže sa nestratí
/// kvalita ani údaje o fotení. Rešpektujú ju Fotky, Prieskumník, prehliadače aj Office.
/// </summary>
public static class JpegOrientation
{
    private const ushort Tag = 0x0112;
    private static ReadOnlySpan<byte> ExifHeader => "Exif\0\0"u8;

    /// <summary>1–8 podľa EXIF; 1 (normálne), ak údaj chýba alebo súbor nie je JPEG.</summary>
    public static int Read(ReadOnlySpan<byte> jpeg)
    {
        if (FindExif(jpeg) is not { } exif || FindTag(jpeg, exif) is not { } value) return 1;
        var orientation = ReadUInt16(jpeg[value..], IsLittle(jpeg, exif));
        return orientation is >= 1 and <= 8 ? orientation : 1;
    }

    /// <summary>Orientácia po otočení o 90° (aj pre zrkadlené fotky).</summary>
    public static int Rotated(int orientation, bool clockwise)
    {
        ReadOnlySpan<int> right = [0, 6, 7, 8, 5, 2, 3, 4, 1];
        if (clockwise) return right[orientation];
        for (var o = 1; o <= 8; o++)
            if (right[o] == orientation) return o;
        return 1;
    }

    /// <summary>Má obrázok po použití orientácie vymenenú šírku a výšku?</summary>
    public static bool SwapsSides(int orientation) => orientation >= 5;

    public static bool IsJpeg(ReadOnlySpan<byte> data) => data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;

    /// <summary>Kópia súboru s inou orientáciou. Ostatné bajty (obraz, ostatné EXIF, GPS) ostanú rovnaké.</summary>
    public static byte[] With(byte[] jpeg, int orientation)
    {
        if (!IsJpeg(jpeg)) throw new InvalidDataException("JPEG");
        if (FindExif(jpeg) is not { } exif) return Insert(jpeg, orientation);
        var little = IsLittle(jpeg, exif);
        if (FindTag(jpeg, exif) is { } value)
        {
            var copy = (byte[])jpeg.Clone();
            WriteUInt16(copy.AsSpan(value), (ushort)orientation, little);
            return copy;
        }
        return AddTag(jpeg, exif, orientation, little) ?? throw new InvalidDataException("EXIF");
    }

    /// <summary>
    /// Vloží do JPEG údaje o fotení (hlavička TIFF z inej fotky, napr. HEIC) s normálnou orientáciou. Ak sú priveľké alebo
    /// poškodené, vráti JPEG bez nich.
    /// </summary>
    public static byte[] WithExif(byte[] jpeg, byte[] tiff)
    {
        var length = 2 + 6 + tiff.Length;
        if (!IsJpeg(jpeg) || FindExif(jpeg) is not null || length > ushort.MaxValue - 64) return jpeg;
        var position = jpeg[3] == 0xE0 ? 4 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(4)) : 2;
        byte[] result = [.. jpeg.AsSpan(0, position), 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. ExifHeader, .. tiff, .. jpeg.AsSpan(position)];
        if (FindExif(result) is null) return jpeg;
        try
        {
            return With(result, 1);
        }
        catch (InvalidDataException)
        {
            return jpeg;
        }
    }

    /// <summary>Segment EXIF: <c>Marker</c> = 0xFF, <c>Tiff</c> = začiatok hlavičky TIFF, <c>End</c> = koniec segmentu.</summary>
    private readonly record struct Exif(int Marker, int Tiff, int End);

    private static Exif? FindExif(ReadOnlySpan<byte> jpeg)
    {
        if (!IsJpeg(jpeg)) return null;
        var position = 2;
        while (position + 4 <= jpeg.Length && jpeg[position] == 0xFF)
        {
            var marker = jpeg[position + 1];
            if (marker is 0xDA or 0xD9) return null;   // začínajú obrazové dáta
            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(position + 2)..]);
            var end = position + 2 + length;
            if (length < 2 || end > jpeg.Length) return null;
            if (marker == 0xE1 && length >= 16 && jpeg.Slice(position + 4, 6).SequenceEqual(ExifHeader))
            {
                var tiff = position + 10;
                var order = jpeg.Slice(tiff, 2);
                return order.SequenceEqual("II"u8) || order.SequenceEqual("MM"u8) ? new Exif(position, tiff, end) : null;
            }
            position = end;
        }
        return null;
    }

    private static bool IsLittle(ReadOnlySpan<byte> jpeg, Exif exif) => jpeg[exif.Tiff] == (byte)'I';

    /// <summary>Poloha prvého IFD a počet jeho položiek.</summary>
    private static (int Position, int Count)? FirstDirectory(ReadOnlySpan<byte> jpeg, Exif exif)
    {
        var offset = ReadUInt32(jpeg[(exif.Tiff + 4)..], IsLittle(jpeg, exif));
        if (offset < 8 || exif.Tiff + (long)offset + 2 > exif.End) return null;
        var position = exif.Tiff + (int)offset;
        var count = ReadUInt16(jpeg[position..], IsLittle(jpeg, exif));
        return position + 2 + count * 12 + 4 <= exif.End ? (position, count) : null;
    }

    private static int? FindTag(ReadOnlySpan<byte> jpeg, Exif exif)
    {
        if (FirstDirectory(jpeg, exif) is not { } ifd) return null;
        var little = IsLittle(jpeg, exif);
        for (var i = 0; i < ifd.Count; i++)
        {
            var entry = ifd.Position + 2 + i * 12;
            if (ReadUInt16(jpeg[entry..], little) == Tag) return ReadUInt16(jpeg[(entry + 2)..], little) == 3 ? entry + 8 : null;
        }
        return null;
    }

    /// <summary>EXIF bez orientácie: na koniec segmentu sa pridá kópia IFD s novou položkou (ostatné odkazy ostanú platné).</summary>
    private static byte[]? AddTag(byte[] jpeg, Exif exif, int orientation, bool little)
    {
        if (FirstDirectory(jpeg, exif) is not { } ifd) return null;
        var pad = (exif.End - exif.Tiff) % 2;
        var added = pad + 2 + (ifd.Count + 1) * 12 + 4;
        var length = exif.End - exif.Marker - 2 + added;
        if (length > ushort.MaxValue) return null;

        var table = new byte[added];
        var at = table.AsSpan(pad);
        WriteUInt16(at, (ushort)(ifd.Count + 1), little);
        at = at[2..];
        var written = false;
        for (var i = 0; i < ifd.Count; i++)
        {
            var entry = jpeg.AsSpan(ifd.Position + 2 + i * 12, 12);
            if (!written && ReadUInt16(entry, little) > Tag)   // položky musia byť zoradené podľa čísla
            {
                WriteEntry(at, orientation, little);
                at = at[12..];
                written = true;
            }
            entry.CopyTo(at);
            at = at[12..];
        }
        if (!written)
        {
            WriteEntry(at, orientation, little);
            at = at[12..];
        }
        jpeg.AsSpan(ifd.Position + 2 + ifd.Count * 12, 4).CopyTo(at);   // odkaz na ďalší IFD (miniatúra)

        var result = new byte[jpeg.Length + added];
        jpeg.AsSpan(0, exif.End).CopyTo(result);
        table.CopyTo(result, exif.End);
        jpeg.AsSpan(exif.End).CopyTo(result.AsSpan(exif.End + added));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(exif.Marker + 2), (ushort)length);
        WriteUInt32(result.AsSpan(exif.Tiff + 4), (uint)(exif.End - exif.Tiff + pad), little);
        return result;
    }

    /// <summary>JPEG bez EXIF: vloží najmenší segment EXIF len s orientáciou (za prípadnú hlavičku JFIF).</summary>
    private static byte[] Insert(byte[] jpeg, int orientation)
    {
        var position = 2;
        if (jpeg[3] == 0xE0) position = 4 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(4));
        if (position > jpeg.Length) throw new InvalidDataException("JPEG");
        var segment = new byte[4 + 6 + 8 + 2 + 12 + 4];
        segment[0] = 0xFF;
        segment[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(segment.Length - 2));
        ExifHeader.CopyTo(segment.AsSpan(4));
        var tiff = segment.AsSpan(10);
        "MM\0*"u8.CopyTo(tiff);
        WriteUInt32(tiff[4..], 8, little: false);
        WriteUInt16(tiff[8..], 1, little: false);
        WriteEntry(tiff[10..], orientation, little: false);
        return [.. jpeg.AsSpan(0, position), .. segment, .. jpeg.AsSpan(position)];
    }

    private static void WriteEntry(Span<byte> at, int orientation, bool little)
    {
        at[..12].Clear();
        WriteUInt16(at, Tag, little);
        WriteUInt16(at[2..], 3, little);   // SHORT
        WriteUInt32(at[4..], 1, little);
        WriteUInt16(at[8..], (ushort)orientation, little);
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> at, bool little) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(at) : BinaryPrimitives.ReadUInt16BigEndian(at);

    private static uint ReadUInt32(ReadOnlySpan<byte> at, bool little) =>
        little ? BinaryPrimitives.ReadUInt32LittleEndian(at) : BinaryPrimitives.ReadUInt32BigEndian(at);

    private static void WriteUInt16(Span<byte> at, ushort value, bool little)
    {
        if (little) BinaryPrimitives.WriteUInt16LittleEndian(at, value);
        else BinaryPrimitives.WriteUInt16BigEndian(at, value);
    }

    private static void WriteUInt32(Span<byte> at, uint value, bool little)
    {
        if (little) BinaryPrimitives.WriteUInt32LittleEndian(at, value);
        else BinaryPrimitives.WriteUInt32BigEndian(at, value);
    }
}
