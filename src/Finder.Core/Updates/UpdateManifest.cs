using System.Globalization;
using System.Text.Json;

namespace Finder.Core.Updates;

/// <summary>
/// Opis najnovšieho vydania: súbor <c>latest.json</c> v GitHub Release <c>latest-build</c>
/// (vytvára ho CI, <c>.github/workflows/build.yml</c>). Príklad:
/// <code>{"version":"1.0.57","file":"FinderForWindows-Setup-1.0.57.exe","sha256":"ab12…","size":41234567}</code>
/// </summary>
public sealed record UpdateManifest(string Version, string File, string Sha256, long? Size = null)
{
    /// <summary>Prečíta <c>latest.json</c>. Neplatný alebo podozrivý obsah (cesta v názve súboru, zlý hash) = null.</summary>
    public static UpdateManifest? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var version = Get(root, "version");
            var file = Get(root, "file");
            var sha = Get(root, "sha256")?.ToLowerInvariant();
            long? size = root.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out var n) ? n : null;
            if (version is null || UpdateVersion.TryParse(version) is null) return null;
            if (file is null || !IsSafeFileName(file)) return null;
            if (sha is null || sha.Length != 64 || !sha.All(Uri.IsHexDigit)) return null;
            return new UpdateManifest(version, file, sha, size);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Len holý názov inštalátora (.exe), nikdy cesta – súbor sa ukladá do priečinka aktualizácií.</summary>
    public static bool IsSafeFileName(string file) =>
        file.Length is > 4 and < 120
        && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && file.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
        && !file.StartsWith('.')
        && !file.Contains("..", StringComparison.Ordinal);

    private static string? Get(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Version} ({File})");
}
