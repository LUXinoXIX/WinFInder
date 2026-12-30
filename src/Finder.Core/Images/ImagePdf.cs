using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Finder.Core.Images;

/// <summary>Stránka PDF: buď pôvodný súbor JPEG (vloží sa bez straty kvality), alebo pixely RGB (bezstratovo).</summary>
public sealed record PdfPage(byte[] Data, int Width, int Height, bool IsJpeg, int Orientation = 1, bool Gray = false)
{
    /// <summary>JPEG na priame vloženie, alebo null (nie je JPEG, CMYK, poškodený): vtedy ho treba dekódovať na pixely.</summary>
    public static PdfPage? FromJpeg(byte[] jpeg)
    {
        if (!JpegOrientation.IsJpeg(jpeg)) return null;
        for (var position = 2; position + 10 <= jpeg.Length && jpeg[position] == 0xFF;)
        {
            var marker = jpeg[position + 1];
            if (marker == 0xDA) return null;
            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(position + 2));
            // SOF0 – SOF2 (základný a progresívny); ostatné druhy PDF nepozná.
            if (marker is 0xC0 or 0xC1 or 0xC2)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(position + 5));
                var width = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(position + 7));
                var components = jpeg[position + 9];
                if (jpeg[position + 4] != 8 || width == 0 || height == 0 || components is not (1 or 3)) return null;
                return new PdfPage(jpeg, width, height, true, JpegOrientation.Read(jpeg), components == 1);
            }
            if (length < 2) return null;
            position += 2 + length;
        }
        return null;
    }

    /// <summary>Pixely RGB, 3 bajty na bod, riadky zhora bez výplne.</summary>
    public static PdfPage FromRgb(byte[] rgb, int width, int height)
    {
        if (rgb.Length != (long)width * height * 3) throw new ArgumentException("rgb");
        return new PdfPage(rgb, width, height, false);
    }
}

/// <summary>
/// PDF z obrázkov, jeden na stranu A4 (na výšku alebo na šírku podľa obrázka), na stred, s malým okrajom.
/// Malý obrázok sa nezväčšuje nad 96 bodov na palec. Vlastný zápis: netreba knižnicu ani tlačiareň.
/// </summary>
public static class ImagePdf
{
    private const double Short = 595.28, Long = 841.89, Margin = 24;

    /// <summary>Zapíše PDF; strany sa berú postupne, takže v pamäti je vždy len jeden obrázok.</summary>
    public static void Write(Stream output, IEnumerable<PdfPage> pages, CancellationToken token = default)
    {
        var pdf = new Writer(output);
        pdf.Raw("%PDF-1.5\n%\u00e2\u00e3\u00cf\u00d3\n");
        var kids = new List<int>();
        // 1 = katalóg, 2 = zoznam strán (zapíšu sa nakoniec), ďalej po tri objekty na stranu.
        var next = 3;
        foreach (var page in pages)
        {
            token.ThrowIfCancellationRequested();
            var (pageWidth, pageHeight, matrix) = Layout(page);
            int image = next++, content = next++, id = next++;
            var color = page.Gray ? "/DeviceGray" : "/DeviceRGB";
            var common = $"/Type /XObject /Subtype /Image /Width {page.Width} /Height {page.Height} /ColorSpace {color} /BitsPerComponent 8";
            if (page.IsJpeg) pdf.StreamObject(image, common + " /Filter /DCTDecode", page.Data);
            else pdf.StreamObject(image, common + $" /Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns {page.Width} >>",
                Deflate(page, token));
            pdf.StreamObject(content, "", Encoding.ASCII.GetBytes($"q {string.Join(' ', matrix.Select(Number))} cm /I Do Q"));
            pdf.Object(id, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Number(pageWidth)} {Number(pageHeight)}] " +
                           $"/Resources << /XObject << /I {image} 0 R >> >> /Contents {content} 0 R >>");
            kids.Add(id);
        }
        if (kids.Count == 0) throw new ArgumentException("pages");
        pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Object(2, $"<< /Type /Pages /Count {kids.Count} /Kids [{string.Join(' ', kids.Select(k => k + " 0 R"))}] >>");
        pdf.Finish(next);
    }

    /// <summary>Veľkosť strany a matica, ktorá obrázok (jednotkový štvorec) umiestni a otočí podľa EXIF.</summary>
    public static (double Width, double Height, double[] Matrix) Layout(PdfPage page)
    {
        var swap = JpegOrientation.SwapsSides(page.Orientation);
        double w = swap ? page.Height : page.Width, h = swap ? page.Width : page.Height;
        var (pageWidth, pageHeight) = w > h ? (Long, Short) : (Short, Long);
        var scale = Math.Min(72.0 / 96, Math.Min((pageWidth - 2 * Margin) / w, (pageHeight - 2 * Margin) / h));
        w *= scale;
        h *= scale;
        double x = (pageWidth - w) / 2, y = (pageHeight - h) / 2;
        // Zobrazená poloha (X, Y) z polohy v súbore (u, v): X = a·u + c·v + e, Y = b·u + d·v + f
        double[] m = page.Orientation switch
        {
            2 => [-1, 0, 0, 1, 1, 0],
            3 => [-1, 0, 0, -1, 1, 1],
            4 => [1, 0, 0, -1, 0, 1],
            5 => [0, -1, -1, 0, 1, 1],
            6 => [0, -1, 1, 0, 0, 1],
            7 => [0, 1, 1, 0, 0, 0],
            8 => [0, 1, -1, 0, 1, 0],
            _ => [1, 0, 0, 1, 0, 0],
        };
        return (pageWidth, pageHeight, [m[0] * w, m[1] * h, m[2] * w, m[3] * h, m[4] * w + x, m[5] * h + y]);
    }

    private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>zlib s predikciou „Up" (rozdiel oproti riadku vyššie): snímky obrazovky sú tak niekoľkonásobne menšie.</summary>
    private static byte[] Deflate(PdfPage page, CancellationToken token)
    {
        var stride = page.Width * 3;
        var line = new byte[stride + 1];
        line[0] = 2;
        using var result = new MemoryStream();
        using (var zlib = new ZLibStream(result, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < page.Height; y++)
            {
                token.ThrowIfCancellationRequested();
                var row = page.Data.AsSpan(y * stride, stride);
                if (y == 0) row.CopyTo(line.AsSpan(1));
                else
                {
                    var above = page.Data.AsSpan((y - 1) * stride, stride);
                    for (var i = 0; i < stride; i++) line[i + 1] = (byte)(row[i] - above[i]);
                }
                zlib.Write(line);
            }
        }
        return result.ToArray();
    }

    private sealed class Writer(Stream output)
    {
        private readonly SortedDictionary<int, long> _offsets = new();
        private long _position;

        public void Raw(string text) => Raw(Encoding.Latin1.GetBytes(text));

        private void Raw(byte[] data)
        {
            output.Write(data);
            _position += data.Length;
        }

        public void Object(int id, string body)
        {
            _offsets[id] = _position;
            Raw($"{id} 0 obj\n{body}\nendobj\n");
        }

        public void StreamObject(int id, string dictionary, byte[] data)
        {
            _offsets[id] = _position;
            Raw($"{id} 0 obj\n<< {dictionary} /Length {data.Length} >>\nstream\n");
            Raw(data);
            Raw("\nendstream\nendobj\n");
        }

        public void Finish(int size)
        {
            var start = _position;
            Raw($"xref\n0 {size}\n0000000000 65535 f \n");
            foreach (var offset in _offsets.Values) Raw($"{offset:D10} 00000 n \n");
            Raw($"trailer\n<< /Size {size} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        }
    }
}
