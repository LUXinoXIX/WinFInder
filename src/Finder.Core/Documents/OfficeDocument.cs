using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Finder.Core.Documents;

/// <summary>Údaje dokumentu Office (Word, Excel, PowerPoint vo formáte Office Open XML) z docProps/core.xml a app.xml.</summary>
public sealed record OfficeDocumentInfo
{
    public string? Title { get; init; }
    public string? Subject { get; init; }
    public string? Author { get; init; }
    public string? LastModifiedBy { get; init; }
    public string? Company { get; init; }
    public string? Keywords { get; init; }
    public string? Comments { get; init; }
    public string? Category { get; init; }
    public string? Application { get; init; }
    public string? Template { get; init; }
    /// <summary>Kedy bol obsah vytvorený (uložené v dokumente, nie dátum súboru na disku).</summary>
    public DateTimeOffset? ContentCreated { get; init; }
    /// <summary>Kedy bol dokument naposledy uložený (v aplikácii Office).</summary>
    public DateTimeOffset? LastSaved { get; init; }
    public DateTimeOffset? LastPrinted { get; init; }
    public int? Revision { get; init; }
    /// <summary>Celkový čas úprav v minútach.</summary>
    public int? EditingMinutes { get; init; }
    public int? Pages { get; init; }
    public int? Words { get; init; }
    public int? Characters { get; init; }
    public int? Lines { get; init; }
    public int? Paragraphs { get; init; }
    public int? Slides { get; init; }
    public int? Notes { get; init; }
    public int? HiddenSlides { get; init; }
    /// <summary>Názvy hárkov zošita Excelu v poradí.</summary>
    public IReadOnlyList<string> Sheets { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Číta vlastnosti dokumentu Office priamo zo súboru (ZIP s XML), bez Office a bez Windows. Číta len malé časti
/// (docProps, zoznam hárkov), nie obsah dokumentu. Volajúci musí zaručiť, že súbor je v zariadení (nie „iba online"),
/// inak by otvorenie stiahlo súbor z OneDrive.
/// </summary>
public static class OfficeDocument
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".docm", ".dotx", ".dotm",
        ".xlsx", ".xlsm", ".xltx", ".xltm",
        ".pptx", ".pptm", ".potx", ".potm", ".ppsx", ".ppsm",
        ".vsdx", ".vsdm",
    };

    private const long MaxPartBytes = 4 * 1024 * 1024;

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path));

    public static OfficeDocumentInfo? Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Read(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    public static OfficeDocumentInfo? Read(Stream stream)
    {
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var core = Load(zip, "docProps/core.xml");
            var app = Load(zip, "docProps/app.xml");
            var sheets = SheetNames(zip);
            if (core is null && app is null && sheets.Count == 0) return null;

            string? C(string name) => Text(core?.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == name));
            string? A(string name) => Text(app?.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == name));
            int? AN(string name) => int.TryParse(A(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : null;

            var isPresentation = app?.Root?.Elements().Any(e => e.Name.LocalName == "Slides") == true;
            return new OfficeDocumentInfo
            {
                Title = C("title"),
                Subject = C("subject"),
                Author = C("creator"),
                LastModifiedBy = C("lastModifiedBy"),
                Keywords = C("keywords"),
                Comments = C("description"),
                Category = C("category"),
                ContentCreated = Date(C("created")),
                LastSaved = Date(C("modified")),
                LastPrinted = Date(C("lastPrinted")),
                Revision = int.TryParse(C("revision"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : null,
                Company = A("Company"),
                Application = A("Application"),
                Template = A("Template") is { } t && !t.Equals("Normal.dotm", StringComparison.OrdinalIgnoreCase) ? t : null,
                EditingMinutes = AN("TotalTime") is > 0 and var m ? m : null,
                // PowerPoint ukladá do Pages/Words aj nuly a nemá zmysel ich ukazovať pri prezentácii.
                Pages = isPresentation ? null : AN("Pages") is > 0 and var p ? p : null,
                Words = AN("Words") is > 0 and var w ? w : null,
                Characters = AN("CharactersWithSpaces") is > 0 and var cs ? cs : AN("Characters") is > 0 and var ch ? ch : null,
                Lines = AN("Lines") is > 0 and var l ? l : null,
                Paragraphs = AN("Paragraphs") is > 0 and var pa ? pa : null,
                Slides = AN("Slides") is > 0 and var s ? s : null,
                Notes = isPresentation && AN("Notes") is > 0 and var n ? n : null,
                HiddenSlides = AN("HiddenSlides") is > 0 and var h ? h : null,
                Sheets = sheets,
            };
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static XDocument? Load(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name);
        if (entry is null || entry.Length > MaxPartBytes) return null;
        using var s = entry.Open();
        return XDocument.Load(s, LoadOptions.None);
    }

    private static IReadOnlyList<string> SheetNames(ZipArchive zip)
    {
        var workbook = Load(zip, "xl/workbook.xml");
        if (workbook?.Root is null) return Array.Empty<string>();
        return workbook.Root.Descendants().Where(e => e.Name.LocalName == "sheet")
            .Select(e => (string?)e.Attribute("name")).OfType<string>().ToList();
    }

    private static string? Text(XElement? element) =>
        element is null || string.IsNullOrWhiteSpace(element.Value) ? null : element.Value.Trim();

    private static DateTimeOffset? Date(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) && d.Year >= 1980 ? d : null;
}
