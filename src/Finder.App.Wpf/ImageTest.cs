using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Finder.Shell;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace FinderApp;

/// <summary>
/// Test rýchlych akcií v CI (--image-test priečinok): kodeky Windows sa v testoch jadra spustiť nedajú. Vytvorí obrázky
/// (vľavo červené, vpravo modré), spraví s nimi všetky akcie a skontroluje rozmery aj farby výsledku.
/// Výsledok: &lt;screenshot&gt;.images.txt a riadky „images: OK/CHYBA" v logu.
/// </summary>
internal static class ImageTest
{
    public static async Task RunAsync(string folder, string screenshot)
    {
        var log = new List<string>();
        void Check(string what, bool ok, string detail = "") => log.Add($"{(ok ? "OK" : "CHYBA")} {what} {detail}".TrimEnd());
        async Task Step(string what, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Check(what, false, $"{ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}");
            }
        }

        Directory.CreateDirectory(folder);
        var jpg = Path.Combine(folder, "Pláž.jpg");
        var png = Path.Combine(folder, "Diagram.png");
        var clear = Path.Combine(folder, "Priehľadný.png");
        Save(jpg, new JpegBitmapEncoder { QualityLevel = 95 }, 3000, 1500, 255);
        Save(png, new PngBitmapEncoder(), 800, 400, 255);
        Save(clear, new PngBitmapEncoder(), 100, 50, 0);

        await Step("otočenie JPG", async () =>
        {
            var before = new FileInfo(jpg).Length;
            File.WriteAllText(jpg + ":finder.test", "stitok");
            await ImageActions.RotateAsync(jpg, clockwise: true);
            Check("otočenie JPG doprava: červená hore", Look(jpg) is (1500, 3000, 'R', 'B'), $"{Look(jpg)}");
            Check("otočenie JPG bez prekódovania", Math.Abs(new FileInfo(jpg).Length - before) < 100);
            Check("prúd NTFS (štítky) ostal", File.ReadAllText(jpg + ":finder.test") == "stitok");
        });
        await Step("otočenie PNG", async () =>
        {
            await ImageActions.RotateAsync(png, clockwise: false);
            Check("otočenie PNG doľava: modrá hore", Look(png) is (400, 800, 'B', 'R'), $"{Look(png)}");
            await ImageActions.RotateAsync(png, clockwise: true);
            Check("otočenie PNG späť", Look(png) is (800, 400, 'R', 'B'), $"{Look(png)}");
        });
        await Step("prevod JPG na PNG", async () =>
        {
            var copy = await ImageActions.ConvertAsync(jpg, jpeg: false);
            Check("prevod otočeného JPG na PNG", copy is not null && Look(copy) is (1500, 3000, 'R', 'B'), $"{Path.GetFileName(copy)} {Look(copy!)}");
        });
        await Step("zmenšenie", async () =>
        {
            var copy = await ImageActions.ConvertAsync(jpg, jpeg: true, maxSide: 640);
            Check("zmenšenie na 640 px", copy is not null && Look(copy) is (320, 640, 'R', 'B'), $"{Path.GetFileName(copy)} {Look(copy!)}");
            Check("menší obrázok sa nezväčší", await ImageActions.ConvertAsync(clear, jpeg: true, maxSide: 640) is null);
        });
        await Step("priehľadnosť", async () =>
        {
            var copy = await ImageActions.ConvertAsync(clear, jpeg: true);
            Check("priehľadný PNG na JPG je biely", copy is not null && Look(copy) is (100, 50, 'W', 'W'), $"{Look(copy!)}");
        });
        // Fotka z iPhonu (vzorka z testov, screenshots.ps1 ju skopíruje do priečinka). CI nemá kodek HEVC, takže ju číta priložená knižnica.
        var heic = Path.Combine(folder, "iPhone.heic");
        await Step("HEIC", async () =>
        {
            var copy = await ImageActions.ConvertAsync(heic, jpeg: true);
            Check("HEIC na JPG", copy is not null && Look(copy) is (200, 400, 'R', 'B'), $"{Path.GetFileName(copy)} {Look(copy!)}");
            Check("HEIC na JPG: dátum fotenia", File.ReadAllBytes(copy!).AsSpan().IndexOf("2024:01:02 03:04:05"u8) > 0);
            var small = await ImageActions.ConvertAsync(heic, jpeg: true, maxSide: 100);
            Check("HEIC zmenšenie", small is not null && Look(small) is (50, 100, 'R', 'B'), $"{Look(small!)}");
            File.Delete(small!);
            var pdf = await ImageActions.CreatePdfAsync([heic]);
            Check("HEIC do PDF", new FileInfo(pdf).Length > 500, Path.GetFileName(pdf));
            File.Delete(pdf);
            var item = new Finder.Core.Models.FileSystemItem("iPhone.heic", heic, false, new FileInfo(heic).Length, DateTimeOffset.Now);
            var preview = await PreviewLoader.LoadAsync(item, 480, 100, CancellationToken.None);
            Check("HEIC náhľad", preview is { IsPhoto: true, PixelWidth: 200, PixelHeight: 400 });
        });
        await Step("PDF", async () =>
        {
            var pdf = await ImageActions.CreatePdfAsync([jpg, png]);
            using var stream = new MemoryStream(await File.ReadAllBytesAsync(pdf)).AsRandomAccessStream();
            var document = await PdfDocument.LoadFromStreamAsync(stream);
            Check("PDF má dve strany", document.PageCount == 2, Path.GetFileName(pdf));
            for (uint i = 0; i < document.PageCount; i++)
            {
                using var page = document.GetPage(i);
                using var rendered = new InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(rendered);
                rendered.Seek(0);
                var file = Path.Combine(Path.GetTempPath(), $"finder-pdf-{i}.png");
                await using (var output = File.Create(file)) await rendered.AsStreamForRead().CopyToAsync(output);
                var look = Look(file, inset: 0.25);
                Check($"PDF strana {i + 1}", look is (_, _, 'R', 'B') && (look.Width < look.Height) == (i == 0), $"{look}");
                File.Delete(file);
            }
        });
        await Step("poškodený súbor", async () =>
        {
            var bad = Path.Combine(Path.GetTempPath(), "zlý.webp");
            await File.WriteAllTextAsync(bad, "toto nie je obrázok");
            try
            {
                await ImageActions.ConvertAsync(bad, jpeg: true);
                Check("poškodený obrázok", false);
            }
            catch (IOException ex)
            {
                Check("poškodený obrázok má zrozumiteľnú chybu", ex.Message.Contains("zlý.webp"), ex.Message);
            }
        });

        try
        {
            File.WriteAllLines(Path.ChangeExtension(screenshot, ".images.txt"), log);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        foreach (var line in log) Console.Error.WriteLine("images: " + line);
    }

    private static void Save(string path, BitmapEncoder encoder, int width, int height, byte alpha)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            pixels[i * 4 + (i % width < width / 2 ? 2 : 0)] = 255;
            pixels[i * 4 + 3] = alpha;
        }
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Rozmery po použití orientácie a farba na začiatku a na konci dlhšej strany (R, B, W, ?).</summary>
    private static (int Width, int Height, char First, char Last) Look(string path, double inset = 0.1)
    {
        var bytes = File.ReadAllBytes(path);
        var image = PreviewLoader.Oriented(BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), Finder.Core.Images.JpegOrientation.Read(bytes));
        var pixels = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int w = pixels.PixelWidth, h = pixels.PixelHeight;
        char At(double x, double y)
        {
            var p = new byte[4];
            pixels.CopyPixels(new System.Windows.Int32Rect((int)(w * x), (int)(h * y), 1, 1), p, 4, 0);
            return p switch
            {
                [> 230, > 230, > 230, _] => 'W',
                [< 40, < 40, > 200, _] => 'R',
                [> 200, < 40, < 40, _] => 'B',
                _ => '?',
            };
        }
        return w >= h ? (w, h, At(inset, 0.5), At(1 - inset, 0.5)) : (w, h, At(0.5, inset), At(0.5, 1 - inset));
    }
}
