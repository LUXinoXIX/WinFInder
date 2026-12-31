using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Finder.Core.Remote;

/// <summary>Odpovede WebDAV (207 Multi-Status). Bez siete, aby sa dali testovať na skutočných odpovediach serverov.</summary>
public static class WebDavXml
{
    private static readonly XNamespace Dav = "DAV:";

    public const string PropFind = """<?xml version="1.0" encoding="utf-8"?><d:propfind xmlns:d="DAV:"><d:prop><d:resourcetype/><d:getcontentlength/><d:getlastmodified/></d:prop></d:propfind>""";

    /// <summary>Nastavenie dátumu zmeny. Štandard ho nepozná; Nextcloud a ownCloud berú DAV:lastmodified v sekundách.</summary>
    public static string SetModified(DateTimeOffset modified) =>
        $"""<?xml version="1.0" encoding="utf-8"?><d:propertyupdate xmlns:d="DAV:"><d:set><d:prop><d:lastmodified>{modified.ToUnixTimeSeconds()}</d:lastmodified></d:prop></d:set></d:propertyupdate>""";

    /// <summary>Položky priečinka <paramref name="folder"/> (cesta na serveri) bez neho samého.</summary>
    public static async Task<IReadOnlyList<StoreEntry>> ParseListAsync(Stream xml, string folder, CancellationToken token)
    {
        var parent = folder.TrimEnd('/');
        var result = new List<StoreEntry>();
        foreach (var entry in await ParseAsync(xml, token).ConfigureAwait(false))
        {
            var path = entry.Path.TrimEnd('/');
            // Server za proxy môže v odpovedi písať inú cestu, preto sa berie len názov a cesta sa zloží z priečinka.
            if (path == parent || entry.Name.Length == 0) continue;
            result.Add(entry with { Path = parent + "/" + entry.Name });
        }
        return result;
    }

    /// <summary>Všetky položky odpovede s cestami tak, ako ich poslal server. Chybný dokument = <see cref="IOException"/>.</summary>
    public static async Task<IReadOnlyList<StoreEntry>> ParseAsync(Stream xml, CancellationToken token)
    {
        var root = await LoadAsync(xml, token).ConfigureAwait(false);
        var result = new List<StoreEntry>();
        foreach (var response in root.Elements(Dav + "response"))
        {
            var href = response.Element(Dav + "href")?.Value.Trim();
            if (string.IsNullOrEmpty(href)) continue;
            // Vlastnosti, ktoré server pozná, sú v bloku so stavom 200.
            var properties = response.Elements(Dav + "propstat").Where(p => StatusOf(p) is 0 or 200).Elements(Dav + "prop").Elements().ToList();
            if (properties.Count == 0 && StatusOf(response) >= 400) continue;
            if (PathOf(href) is not var (path, name)) continue;
            var directory = properties.Any(p => p.Name == Dav + "resourcetype" && p.Element(Dav + "collection") is not null);
            var size = long.TryParse(Value("getcontentlength"), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) ? bytes : -1;
            var modified = DateTimeOffset.TryParse(Value("getlastmodified"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : DateTimeOffset.MinValue;
            result.Add(new StoreEntry(name, path, directory, directory ? 0 : size, modified));

            string? Value(string property) => properties.FirstOrDefault(p => p.Name == Dav + property)?.Value.Trim();
        }
        return result;
    }

    /// <summary>Prvý chybový stav v odpovedi na zmenu (presun, mazanie, vlastnosti); 0 = všetko prešlo.</summary>
    public static async Task<int> FirstErrorAsync(Stream xml, CancellationToken token) =>
        (await LoadAsync(xml, token).ConfigureAwait(false)).Descendants(Dav + "status").Select(s => Code(s.Value)).FirstOrDefault(c => c >= 400);

    private static async Task<XElement> LoadAsync(Stream xml, CancellationToken token)
    {
        try
        {
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var root = (await XDocument.LoadAsync(reader, LoadOptions.None, token).ConfigureAwait(false)).Root;
            if (root?.Name == Dav + "multistatus") return root;
        }
        catch (XmlException ex)
        {
            throw new IOException(T("Server neodpovedal ako WebDAV."), ex);
        }
        throw new IOException(T("Server neodpovedal ako WebDAV."));
    }

    private static int StatusOf(XElement element) => element.Element(Dav + "status") is { } status ? Code(status.Value) : 0;

    private static int Code(string status) =>
        status.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var code, ..] && int.TryParse(code, out var value) ? value : 0;

    /// <summary>Adresa položky (celá alebo len cesta) → cesta a názov. Null = názov, ktorý by viedol inam.</summary>
    private static (string Path, string Name)? PathOf(string href)
    {
        var scheme = href.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0 && !href.StartsWith('/'))
        {
            var slash = href.IndexOf('/', scheme + 3);
            href = slash < 0 ? "/" : href[slash..];
        }
        var parts = href.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        if (parts.Any(p => p is "." or ".." || p.Contains('/') || p.Contains('\0'))) return null;
        return ("/" + string.Join('/', parts), parts.Length == 0 ? "" : parts[^1]);
    }
}
