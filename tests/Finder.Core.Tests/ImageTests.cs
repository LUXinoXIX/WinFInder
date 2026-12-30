using System.Text;
using Finder.Core.Images;

namespace Finder.Core.Tests;

public sealed class ImageTests
{
    // JPEG 40 × 20 bez EXIF (vľavo červená, vpravo modrá).
    private static readonly byte[] Jpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAA0JCgsKCA0LCgsODg0PEyAVExISEyccHhcgLikxMC4pLSwzOko+MzZGNywtQFdBRkxOUlNSMj5aYVpQYEpRUk//2wBDAQ4ODhMREyYVFSZPNS01T09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT0//wAARCAAUACgDAREAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDn68Y/SQoAo6n/AMsvx/pX2PCf/L7/ALd/9uPlOJv+XX/b36FCvsT5UKAN2vx0/VQoAo6n/wAsvx/pX2PCf/L7/t3/ANuPlOJv+XX/AG9+hQr7E+VCgDdr8dP1UKAKOp/8svx/pX2PCf8Ay+/7d/8Abj5Tib/l1/29+hQr7E+VCgD/2Q==");

    [Fact]
    public void Orientation_is_added_changed_and_read_back()
    {
        Assert.Equal(1, JpegOrientation.Read(Jpeg));
        var turned = JpegOrientation.With(Jpeg, 6);
        Assert.Equal(6, JpegOrientation.Read(turned));
        var again = JpegOrientation.With(turned, 3);
        Assert.Equal(3, JpegOrientation.Read(again));
        Assert.Equal(turned.Length, again.Length);
        // Obrazové dáta sa nezmenili (bez straty kvality).
        Assert.True(turned.AsSpan().EndsWith(Jpeg.AsSpan(20)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Orientation_is_added_to_existing_exif_without_touching_other_data(bool little)
    {
        byte[] U16(int v) => little ? [(byte)v, (byte)(v >> 8)] : [(byte)(v >> 8), (byte)v];
        byte[] U32(int v) => little ? [(byte)v, (byte)(v >> 8), 0, 0] : [0, 0, (byte)(v >> 8), (byte)v];
        // IFD s výrobcom fotoaparátu (0x010F) a dátumom (0x0132): orientácia patrí medzi ne.
        byte[] tiff = [.. little ? "II"u8 : "MM"u8, .. U16(42), .. U32(8), .. U16(2),
            .. U16(0x010F), .. U16(2), .. U32(5), .. U32(38), .. U16(0x0132), .. U16(2), .. U32(6), .. U32(43), .. U32(0),
            .. "Foto\0"u8, .. "2024!\0"u8];
        var length = tiff.Length + 8;
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. tiff, .. Jpeg.AsSpan(20)];

        var turned = JpegOrientation.With(jpeg, 8);
        Assert.Equal(8, JpegOrientation.Read(turned));
        Assert.Equal(1, JpegOrientation.Read(jpeg));
        Assert.True(turned.AsSpan().IndexOf("Foto\0"u8) == jpeg.AsSpan().IndexOf("Foto\0"u8));
        Assert.True(turned.AsSpan().EndsWith(Jpeg.AsSpan(20)));
        Assert.Equal(5, JpegOrientation.Read(JpegOrientation.With(turned, 5)));
    }

    [Fact]
    public void Four_turns_return_to_the_start_and_directions_are_opposite()
    {
        for (var start = 1; start <= 8; start++)
        {
            var o = start;
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(o, JpegOrientation.Rotated(JpegOrientation.Rotated(o, true), false));
                o = JpegOrientation.Rotated(o, true);
            }
            Assert.Equal(start, o);
        }
        Assert.Equal(6, JpegOrientation.Rotated(1, clockwise: true));
        Assert.Equal(8, JpegOrientation.Rotated(1, clockwise: false));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0xFF, 0xFF, 1, 2 })]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6 })]
    public void Damaged_data_is_not_a_photo(byte[] data)
    {
        Assert.Equal(1, JpegOrientation.Read(data));
        Assert.Null(PdfPage.FromJpeg(data));
    }

    [Fact]
    public void Pdf_embeds_the_original_jpeg_and_has_valid_offsets()
    {
        using var output = new MemoryStream();
        ImagePdf.Write(output, [PdfPage.FromJpeg(Jpeg)!, PdfPage.FromRgb(new byte[10 * 20 * 3], 10, 20)]);
        var bytes = output.ToArray();
        Assert.True(bytes.AsSpan().IndexOf(Jpeg) > 0);
        var text = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-", text);
        Assert.Contains("/Count 2", text);
        var start = int.Parse(text[(text.LastIndexOf("startxref") + 10)..].Split('\n')[0]);
        var lines = text[start..].Split('\n');
        Assert.Equal("xref", lines[0]);
        for (var id = 1; id <= 8; id++)
            Assert.StartsWith($"{id} 0 obj", text[int.Parse(lines[id + 2][..10])..]);
    }

    [Fact]
    public void Pdf_page_follows_the_photo_and_small_images_are_not_enlarged()
    {
        var wide = ImagePdf.Layout(new PdfPage(Jpeg, 4000, 3000, true));
        Assert.True(wide.Width > wide.Height);
        var turned = ImagePdf.Layout(new PdfPage(Jpeg, 4000, 3000, true, Orientation: 6));
        Assert.True(turned.Width < turned.Height);
        Assert.Equal(30, ImagePdf.Layout(new PdfPage(Jpeg, 40, 20, true)).Matrix[0], 3);
    }
}
