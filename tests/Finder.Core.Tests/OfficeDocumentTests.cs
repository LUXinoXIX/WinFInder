using System.IO;
using System.IO.Compression;
using System.Text;
using Finder.Core.Documents;
using Xunit;

namespace Finder.Core.Tests;

public class OfficeDocumentTests
{
    private const string Core = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <dc:title>Špecifikácia</dc:title>
          <dc:creator>Jana Nováková</dc:creator>
          <cp:lastModifiedBy>Peter Horváth</cp:lastModifiedBy>
          <cp:revision>12</cp:revision>
          <cp:keywords>finder, návrh</cp:keywords>
          <dcterms:created xsi:type="dcterms:W3CDTF">2026-11-03T08:15:00Z</dcterms:created>
          <dcterms:modified xsi:type="dcterms:W3CDTF">2026-11-24T14:32:10Z</dcterms:modified>
        </cp:coreProperties>
        """;

    private const string WordApp = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties">
          <Template>Normal.dotm</Template><TotalTime>95</TotalTime><Pages>7</Pages><Words>1834</Words>
          <Characters>10456</Characters><Application>Microsoft Office Word</Application><Lines>87</Lines>
          <Paragraphs>24</Paragraphs><Company>Finder s.r.o.</Company><CharactersWithSpaces>12267</CharactersWithSpaces>
        </Properties>
        """;

    private static MemoryStream Package(params (string Name, string Text)[] parts)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in parts)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(text);
            }
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void ReadsWordProperties()
    {
        var info = OfficeDocument.Read(Package(("docProps/core.xml", Core), ("docProps/app.xml", WordApp)))!;
        Assert.Equal("Špecifikácia", info.Title);
        Assert.Equal("Jana Nováková", info.Author);
        Assert.Equal("Peter Horváth", info.LastModifiedBy);
        Assert.Equal(12, info.Revision);
        Assert.Equal(new DateTimeOffset(2026, 11, 24, 14, 32, 10, TimeSpan.Zero), info.LastSaved);
        Assert.Equal(new DateTimeOffset(2026, 11, 3, 8, 15, 0, TimeSpan.Zero), info.ContentCreated);
        Assert.Equal(7, info.Pages);
        Assert.Equal(1834, info.Words);
        Assert.Equal(12267, info.Characters);
        Assert.Equal(95, info.EditingMinutes);
        Assert.Equal("Finder s.r.o.", info.Company);
        Assert.Null(info.Template);   // Normal.dotm je predvolená šablóna, nezaujímavá
        Assert.Null(info.Slides);
    }

    [Fact]
    public void ReadsPresentationWithoutPages()
    {
        var app = """
            <Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties">
              <Words>310</Words><Pages>0</Pages><Slides>18</Slides><Notes>5</Notes><HiddenSlides>2</HiddenSlides>
            </Properties>
            """;
        var info = OfficeDocument.Read(Package(("docProps/app.xml", app)))!;
        Assert.Equal(18, info.Slides);
        Assert.Equal(5, info.Notes);
        Assert.Equal(2, info.HiddenSlides);
        Assert.Null(info.Pages);
    }

    [Fact]
    public void ReadsSheetNames()
    {
        var workbook = """
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <sheets><sheet name="Príjmy" sheetId="1" r:id="rId1"/><sheet name="Výdavky" sheetId="2" r:id="rId2"/></sheets>
            </workbook>
            """;
        var info = OfficeDocument.Read(Package(("xl/workbook.xml", workbook)))!;
        Assert.Equal(new[] { "Príjmy", "Výdavky" }, info.Sheets);
    }

    [Fact]
    public void InvalidFilesReturnNull()
    {
        Assert.Null(OfficeDocument.Read(new MemoryStream(Encoding.UTF8.GetBytes("nie je zip"))));
        Assert.Null(OfficeDocument.Read(Package(("word/document.xml", "<x/>"))));
        Assert.Null(OfficeDocument.Read(Package(("docProps/core.xml", "<rozbité"))));
    }

    [Theory]
    [InlineData("a.docx", true)]
    [InlineData("b.XLSX", true)]
    [InlineData("c.pptx", true)]
    [InlineData("d.doc", false)]
    [InlineData("e.pdf", false)]
    public void SupportedExtensions(string name, bool expected) => Assert.Equal(expected, OfficeDocument.IsSupported(name));
}
