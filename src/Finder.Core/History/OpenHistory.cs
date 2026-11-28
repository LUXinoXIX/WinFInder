using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Finder.Core.History;

/// <summary>Druh záznamu v histórii otvárania.</summary>
public enum HistoryKind
{
    Folder,
    File,
}

/// <summary>
/// Jeden záznam histórie (riadok v history.jsonl, formát verzia 1, popis v docs/history-format.md).
/// <see cref="Opened"/>: čo sa skutočne otvorilo, ak sa líši od <see cref="Path"/> (súbor zo ZIP → dočasná kópia).
/// </summary>
public sealed record HistoryEntry(DateTimeOffset Time, HistoryKind Kind, string Path, string Name, string? Opened = null)
{
    public const string AppName = "FinderForWindows";

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // diakritika čitateľne, nie \u00e1
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed record Line(
        [property: JsonPropertyName("time")] string Time,
        [property: JsonPropertyName("kind")] string Kind,
        [property: JsonPropertyName("path")] string Path,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("app")] string App,
        [property: JsonPropertyName("opened")] string? Opened);

    /// <summary>Jeden riadok JSON bez koncového \n.</summary>
    public string ToJsonLine() =>
        JsonSerializer.Serialize(new Line(Time.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz"), Kind == HistoryKind.Folder ? "folder" : "file",
            Path, Name, AppName, Opened), Json);

    /// <summary>Rozparsuje riadok; poškodený alebo neznámy vráti null (čitateľ ho má preskočiť).</summary>
    public static HistoryEntry? Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (!root.TryGetProperty("time", out var t) || !DateTimeOffset.TryParse(t.GetString(), out var time)) return null;
            if (!root.TryGetProperty("path", out var p) || p.GetString() is not { Length: > 0 } path) return null;
            var kind = root.TryGetProperty("kind", out var k) && k.GetString() == "folder" ? HistoryKind.Folder : HistoryKind.File;
            var name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var opened = root.TryGetProperty("opened", out var o) ? o.GetString() : null;
            return new HistoryEntry(time, kind, path, name, opened);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Zapisuje históriu do history.jsonl (UTF-8 bez BOM, \n, len pridávanie). Pri 5 MB presunie súbor na history.1.jsonl.
/// Opakovaný rovnaký priečinok za sebou nezapíše. Bezpečné z viacerých vlákien; chyby I/O ticho ignoruje.
/// </summary>
public sealed class HistoryLog
{
    public const long MaxBytes = 5 * 1024 * 1024;

    private readonly object _gate = new();
    private readonly string _folder;
    private readonly long _maxBytes;
    private string? _lastFolder;

    public HistoryLog(string folder, long maxBytes = MaxBytes)
    {
        _folder = folder;
        _maxBytes = maxBytes;
    }

    public string FilePath => System.IO.Path.Combine(_folder, "history.jsonl");
    public string RotatedPath => System.IO.Path.Combine(_folder, "history.1.jsonl");

    /// <summary>Zapíše záznam. Vráti false, ak sa preskočil (opakovaný priečinok) alebo zápis zlyhal.</summary>
    public bool Append(HistoryEntry entry)
    {
        lock (_gate)
        {
            if (entry.Kind == HistoryKind.Folder)
            {
                if (string.Equals(_lastFolder, entry.Path, StringComparison.OrdinalIgnoreCase)) return false;
                _lastFolder = entry.Path;
            }
            else
            {
                _lastFolder = null;   // priečinok → súbor → ten istý priečinok sa zapíše znova
            }
            try
            {
                Directory.CreateDirectory(_folder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length >= _maxBytes)
                {
                    File.Delete(RotatedPath);
                    File.Move(FilePath, RotatedPath);
                }
                var bytes = new UTF8Encoding(false).GetBytes(entry.ToJsonLine() + "\n");
                using var fs = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                fs.Write(bytes);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>Prečíta celú históriu (najprv history.1.jsonl, potom history.jsonl); poškodené riadky preskočí.</summary>
    public IReadOnlyList<HistoryEntry> ReadAll()
    {
        var result = new List<HistoryEntry>();
        foreach (var file in new[] { RotatedPath, FilePath })
        {
            if (!File.Exists(file)) continue;
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
                if (HistoryEntry.Parse(line) is { } entry) result.Add(entry);
        }
        return result;
    }
}
